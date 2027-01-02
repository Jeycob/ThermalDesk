using ThermalDesk.Core;

// Replays of the reported problem: short CPU/GPU heat peaks used to force every
// fan to 100 % because one sample at 85 °C counted as an emergency.
internal static class HeatProtectionTests
{
    public static void Run(Action<bool, string> check, Action<Action, string> throws)
    {
        var start = DateTimeOffset.UtcNow;
        // The user's real profile: the curve itself can never ask for more than 70 %.
        PortSettings Port(PortRole role = PortRole.Fan) => new()
        { Port = 1, Role = role, Mode = ControlMode.Curve, Source = TemperatureSource.Cpu, MinimumDuty = 35, Curve = [new(30, 30), new(50, 40), new(70, 50), new(88, 60), new(100, 70)] };
        Telemetry At(double second, double? cpu, double? gpu = 60, double? core = null) =>
            new(start.AddSeconds(second), cpu, gpu, 20, 90, 30) { CpuMaximumTemperature = core };

        // A 3 s boost to the 7900X3D limit, once every 15 s for two minutes.
        foreach (string sensor in new[] { "CPU", "hottest core", "GPU" })
        {
            var policy = new FanSafety(); var port = Port(); int loudest = 0;
            for (int second = 0; second < 120; second++)
            {
                bool peak = second % 15 is >= 5 and < 8;
                var sample = sensor switch { "CPU" => At(second, peak ? 89 : 60), "GPU" => At(second, 60, peak ? 89 : 60), _ => At(second, 60, 60, peak ? 89 : 62) };
                loudest = Math.Max(loudest, policy.Evaluate(port, sample, sample.Time, 1).Duty!.Value);
            }
            check(loudest <= 50, $"{sensor}: repeated three-second heat peaks stay quiet (loudest {loudest}%)");
            check(!policy.EmergencyActive, sensor + ": short peaks never arm the emergency");
        }

        // Sustained heat still reaches full speed, gradually and after the hold.
        var sustained = new FanSafety(); var fan = Port(); var duties = new List<int>();
        for (int second = 0; second <= 60; second++) duties.Add(sustained.Evaluate(fan, At(second, 89), start.AddSeconds(second), 1).Duty!.Value);
        check(duties[9] <= 70, "sustained heat follows the curve during the hold");
        check(duties.Zip(duties.Skip(1)).All(p => p.Second - p.First <= 6), "emergency cooling ramps instead of jumping");
        check(duties[25] == 100 && duties[^1] == 100, "sustained heat reaches and keeps full speed");
        check(sustained.EmergencyActive && sustained.IsEmergency(At(60, 89), start.AddSeconds(60)), "sustained heat is reported as an emergency for a safe close");
        check(!sustained.IsEmergency(At(60, 50), start.AddSeconds(60)), "a cooled-down sample does not leave fans at full speed on close");
        check(sustained.Evaluate(fan, At(61, 89), start.AddSeconds(61), 1).Reason.Contains("Emergency"), "the reason names emergency cooling");
        int afterwards = 100;
        for (int second = 62; second <= 110; second++) afterwards = sustained.Evaluate(fan, At(second, 60), start.AddSeconds(second), 1).Duty!.Value;
        check(!sustained.EmergencyActive && afterwards == 45, "fans settle back to the curve after the emergency");

        // One noisy sample just under the limit must not restart the whole hold.
        var noisy = new FanSafety();
        for (int second = 0; second <= 20; second++) noisy.Evaluate(fan, At(second, second % 6 == 5 ? 87.5 : 89), start.AddSeconds(second), 1);
        check(noisy.EmergencyActive, "sensor noise around the limit cannot hide sustained heat");

        // Extreme heat, pumps and missing sensors stay immediate.
        var extreme = new FanSafety(); extreme.Evaluate(fan, At(0, 50), start, 1);
        check(extreme.Evaluate(fan, At(1, 95), start.AddSeconds(1), 1).Duty == 100, "95 °C is always immediate");
        var pump = new FanSafety(); pump.Evaluate(Port(PortRole.Pump), At(0, 50), start, 1);
        check(pump.Evaluate(Port(PortRole.Pump), At(1, 89), start.AddSeconds(1), 1).Duty == 100, "pumps respond to the limit without a delay");
        check(new FanSafety().Evaluate(fan, At(0, null, 90), start, 1).Duty == 100, "a hot GPU without a CPU reading still gets full cooling");
        check(new FanSafety().Evaluate(fan, At(0, null, 60), start, 1).Duty is null, "a missing CPU reading alone releases control");
        var fixedFan = Port(); fixedFan.Mode = ControlMode.Fixed; fixedFan.FixedDuty = 40; var fixedPolicy = new FanSafety(); int fixedDuty = 0;
        for (int second = 0; second <= 40; second++) fixedDuty = fixedPolicy.Evaluate(fixedFan, At(second, 89), start.AddSeconds(second), 1).Duty!.Value;
        check(fixedDuty == 100, "sustained heat also overrides a fixed speed");

        // User-adjustable response.
        var calm = new CoolingResponse { RiseDelaySeconds = 10, RisePercentPerSecond = 1, FallPercentPerSecond = 1 };
        var slow = new FanSafety(); var steep = Port(); steep.Curve = [new(40, 40), new(80, 80)];
        slow.Evaluate(steep, At(0, 40), start, 1, calm);
        for (int second = 1; second <= 10; second++) slow.Evaluate(steep, At(second, 75), start.AddSeconds(second), 1, calm);
        check(slow.Evaluate(steep, At(11, 75), start.AddSeconds(11), 1, calm).Duty == 40, "a longer delay ignores longer peaks");
        check(slow.Evaluate(steep, At(12, 75), start.AddSeconds(12), 1, calm).Duty == 41, "the configured rise rate is used");
        slow.Evaluate(steep, At(13, 75), start.AddSeconds(13), 1, calm);
        check(slow.Evaluate(steep, At(14, 40), start.AddSeconds(14), 1, calm).Duty == 41, "the configured fall rate is used");
        var strict = new FanSafety(); var tight = new CoolingResponse { CpuLimit = 80, LimitHoldSeconds = 3 };
        for (int second = 0; second <= 3; second++) strict.Evaluate(fan, At(second, 82), start.AddSeconds(second), 1, tight);
        check(strict.EmergencyActive, "custom limit and hold are respected");

        // Profiles.
        var settings = new Settings(); settings.Validate();
        check(settings.Response is { RiseDelaySeconds: 4, RisePercentPerSecond: 3, FallPercentPerSecond: 3, CpuLimit: 88, GpuLimit: 87, LimitHoldSeconds: 10 }, "documented defaults");
        var legacy = System.Text.Json.JsonSerializer.Deserialize<Settings>("{\"SchemaVersion\":1}", Settings.JsonOptions)!; legacy.Validate();
        check(legacy.Response.CpuLimit == 88, "older profiles load with default protection");
        settings.Response.LimitHoldSeconds = 7; check(settings.Copy().Response.LimitHoldSeconds == 7, "response settings survive a profile copy");
        foreach (var broken in new Action<CoolingResponse>[] { r => r.CpuLimit = 96, r => r.GpuLimit = 60, r => r.LimitHoldSeconds = 31, r => r.RiseDelaySeconds = -1, r => r.RisePercentPerSecond = 0, r => r.FallPercentPerSecond = double.NaN })
        { var invalid = new Settings(); broken(invalid.Response); throws(invalid.Validate, "unsafe response setting rejected"); }
        var missing = new Settings { Response = null! }; throws(missing.Validate, "null response rejected");
    }
}
