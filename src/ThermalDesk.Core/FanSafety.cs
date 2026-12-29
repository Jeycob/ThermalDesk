namespace ThermalDesk.Core;

public sealed record FanDecision(int? Duty, string Reason)
{
    // Unslewed curve/fixed target, separate from the command actually sent now.
    public int? TargetDuty { get; init; }
}
public sealed record FanControlState(int Port, int RequestedDuty, int TargetDuty, string Reason, DateTimeOffset Time);
public sealed class FanSafety
{
    private double? previous;
    private double? heldTemperature;
    private DateTimeOffset? riseSince;
    // Bounded climb of the commanded temperature for fan curves. A boost spike
    // that jumps 25 °C in one sample must not walk the commanded duty up in
    // that same sample; the commanded value may only climb this fast while
    // downward hysteresis releases stay immediate and the unslewn target stays
    // visible. The climb rate times the steepest curve slope matches the
    // acoustic ramp below, so sustained heat is unaffected and only brief
    // spikes are attenuated.
    private double? heldClimb;
    private DateTimeOffset? heldAt;
    private const double HeldRiseDegreesPerSecond = 2;
    public FanDecision Evaluate(PortSettings p, Telemetry t, DateTimeOffset now, double seconds)
    {
        if (p.Mode == ControlMode.Preserve) { Reset(); return new(null, "Unmanaged"); }
        if (p.Role == PortRole.Unknown) throw new InvalidOperationException("Unknown wiring cannot be controlled.");
        // Zero/sentinel readings from an inaccessible sensor must not look like an idle CPU.
        bool Valid(double? v) => v.HasValue && double.IsFinite(v.Value) && v.Value is >= 5 and <= 115;
        if (!IsFresh(t, now)) return Release("Stale telemetry");
        if (IsCritical(t, now)) return Full("Critical temperature");
        if (!Valid(t.CpuTemperature)) return Release("CPU sensor unavailable");
        double? temperature = p.Source switch
        {
            TemperatureSource.Cpu => t.CpuTemperature,
            TemperatureSource.Gpu => t.GpuTemperature,
            _ => Valid(t.GpuTemperature) ? Math.Max(t.CpuTemperature!.Value, t.GpuTemperature!.Value) : null
        };
        if (p.Mode == ControlMode.Curve && !Valid(temperature)) return Release("Selected sensor unavailable");
        double target;
        if (p.Mode == ControlMode.Fixed) target = p.FixedDuty;
        else
        {
            // Keep the existing downward temperature hysteresis. Fan duty rises
            // are filtered separately, after converting the selected source. The
            // commanded value may only climb at a bounded rate for fan curves,
            // so a brief spike cannot walk the commanded duty up in a single
            // sample while the unslewn target stays visible above.
            double raw = temperature!.Value;
            if (heldTemperature is null || raw > heldTemperature || heldTemperature - raw >= 2) heldTemperature = raw;
            double elapsed = heldAt is null ? 0 : Math.Clamp((now - heldAt.Value).TotalSeconds, 0, 10);
            heldAt = now;
            heldClimb = heldClimb is null || heldTemperature.Value < heldClimb.Value || p.Role != PortRole.Fan
                ? heldTemperature.Value
                : Math.Min(heldTemperature.Value, heldClimb.Value + HeldRiseDegreesPerSecond * elapsed);
            target = Interpolate(p.Curve, heldClimb.Value);
        }
        int floor = p.Role == PortRole.Pump ? Math.Max(60, p.MinimumDuty) : Math.Max(30, p.MinimumDuty);
        target = Math.Clamp(target, floor, 100);
        // TargetDuty stays the unslewn curve/fixed request so the UI can show
        // what the raw temperature asks for while the command ramps bounded.
        double visibleTarget = p.Mode == ControlMode.Fixed ? p.FixedDuty : Interpolate(p.Curve, heldTemperature!.Value);
        int finalTarget = (int)Math.Ceiling(Math.Clamp(visibleTarget, floor, 100));
        string response = "";
        // Only automatic fan curves get the acoustic filter. Explicit Fixed / Full
        // requests, pump increases and the critical override above stay immediate.
        if (previous.HasValue && target > previous && p.Mode == ControlMode.Curve && p.Role == PortRole.Fan)
        {
            riseSince ??= now;
            double sustained = Math.Max(0, (now - riseSince.Value).TotalSeconds);
            double rampSeconds = Math.Min(Math.Clamp(seconds, 0, 2), Math.Max(0, sustained - 4));
            target = Math.Max(floor, Math.Min(target, previous.Value + 3 * rampSeconds));
            response = sustained <= 4 ? " · filtering short peak" : " · gradual rise";
        }
        else riseSince = null;
        // Normal reductions remain slow; real critical heat bypasses both ramps.
        if (previous.HasValue && target < previous) target = Math.Max(target, previous.Value - 3 * Math.Clamp(seconds, 0, 10));
        previous = target;
        return new((int)Math.Ceiling(target), p.Mode == ControlMode.Fixed ? "Fixed" : $"Curve · {heldTemperature:0.0} °C" + response) { TargetDuty = finalTarget };
    }
    private FanDecision Full(string reason) { previous = 100; heldTemperature = null; heldClimb = null; heldAt = null; riseSince = null; return new(100, reason) { TargetDuty = 100 }; }
    private FanDecision Release(string reason) => new(null, reason + " · release software control; do not force full speed");
    public static bool IsFresh(Telemetry t, DateTimeOffset now) =>
        now - t.Time <= TimeSpan.FromSeconds(5) && t.Time - now <= TimeSpan.FromSeconds(1);
    public static bool IsCritical(Telemetry t, DateTimeOffset now)
    {
        bool ValidHot(double? value) => value.HasValue && double.IsFinite(value.Value) && value.Value is >= 85 and <= 115;
        return IsFresh(t, now) &&
            (ValidHot(t.CpuTemperature) || ValidHot(t.CpuMaximumTemperature) || ValidHot(t.GpuTemperature));
    }
    public void Reset() { previous = heldTemperature = null; heldClimb = null; heldAt = null; riseSince = null; }
    public static double Interpolate(IReadOnlyList<CurvePoint> points, double value)
    {
        if (!double.IsFinite(value) || points.Count < 2) throw new ArgumentException("Invalid curve input.");
        if (value <= points[0].Temperature) return points[0].Duty;
        for (int i = 1; i < points.Count; i++)
            if (value <= points[i].Temperature)
                return points[i - 1].Duty + (points[i].Duty - points[i - 1].Duty) * (value - points[i - 1].Temperature) / (points[i].Temperature - points[i - 1].Temperature);
        return points[^1].Duty;
    }
}
