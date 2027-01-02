namespace ThermalDesk.Core;

public readonly record struct LedColor(byte Red, byte Green, byte Blue)
{
    public static LedColor Parse(string hex)
    {
        if (!WidgetLayout.IsColor(hex)) throw new ArgumentException("Six-digit RGB hex required.");
        hex = hex.TrimStart('#'); return new(Convert.ToByte(hex[..2], 16), Convert.ToByte(hex[2..4], 16), Convert.ToByte(hex[4..6], 16));
    }
    public LedColor Scale(double level) => new((byte)Math.Clamp(Math.Round(Red * level), 0, 255), (byte)Math.Clamp(Math.Round(Green * level), 0, 255), (byte)Math.Clamp(Math.Round(Blue * level), 0, 255));
}

public static class Lighting
{
    public static bool IsManaged(PortSettings port) => port.Rgb || port.RgbOffRequested;
    public static string StateLabel(PortSettings port) => port.Rgb ? "ON" : port.RgbOffRequested ? "OFF" : "Unchanged";
    public static LedColor[] OutputFrame(PortSettings port, string fallback, double elapsedSeconds, Telemetry telemetry, ScheduledLighting? schedule = null)
    {
        if (!IsManaged(port)) throw new InvalidOperationException("This port's lighting is not selected for control.");
        if (port.LedCount is < 1 or > 62) throw new ArgumentException("LED count must be 1–62.");
        if (schedule is not null && (schedule.BrightnessPercent is < 0 or > 100 || !WidgetLayout.IsColor(schedule.Color, true)))
            throw new ArgumentException("Invalid scheduled lighting parameters.");
        if (!port.Rgb || schedule?.BrightnessPercent == 0) return new LedColor[port.LedCount];
        var colors = schedule is { Color.Length: > 0 }
            ? Enumerable.Repeat(LedColor.Parse(schedule.Color).Scale(port.RgbBrightness / 100d), port.LedCount).ToArray()
            : Frame(port, fallback, elapsedSeconds, telemetry);
        if (schedule is { BrightnessPercent: < 100 })
            for (int i = 0; i < colors.Length; i++) colors[i] = colors[i].Scale(schedule.BrightnessPercent / 100d);
        return colors;
    }
    // Which settings change the picture of an effect; editors enable only those.
    public static bool UsesColor(RgbEffect effect) => effect is RgbEffect.Static or RgbEffect.Breathing or RgbEffect.Blink or RgbEffect.Comet;
    public static bool UsesPalette(RgbEffect effect) => effect is RgbEffect.PaletteWave or RgbEffect.Gradient;
    public static bool UsesPeriod(RgbEffect effect) => effect is not (RgbEffect.Static or RgbEffect.Gradient) && !UsesTemperature(effect);
    public static bool UsesDirection(RgbEffect effect) => effect is RgbEffect.RainbowWave or RgbEffect.PaletteWave or RgbEffect.Comet;
    public static bool UsesTemperature(RgbEffect effect) => effect is RgbEffect.Temperature or RgbEffect.HeatRing;
    // Copies everything that belongs to lighting and nothing that belongs to cooling or wiring.
    public static void CopyLighting(PortSettings from, PortSettings to)
    {
        to.Rgb = from.Rgb; to.RgbOffRequested = from.RgbOffRequested; to.LedCount = from.LedCount;
        to.RgbEffect = from.RgbEffect; to.RgbColor = from.RgbColor; to.RgbBrightness = from.RgbBrightness;
        to.RgbPeriodSeconds = from.RgbPeriodSeconds; to.RgbDirection = from.RgbDirection; to.RgbPalette = from.RgbPalette.ToList();
    }
    public static void ValidatePalette(PortSettings port)
    {
        if (!Enum.IsDefined(port.RgbDirection) || port.RgbPalette is null || port.RgbPalette.Count > 8 ||
            port.RgbPalette.Any(c => c is null || !WidgetLayout.IsColor(c)) ||
            (port.RgbPalette.Count == 1) || (UsesPalette(port.RgbEffect) && port.RgbPalette.Count < 2))
            throw new ArgumentException($"Port {port.Port}: RGB palette needs 2–8 six-digit hex colors; select a valid direction.");
    }
    public static LedColor[] Frame(PortSettings port, string fallback, double elapsedSeconds, Telemetry telemetry)
    {
        if (port.LedCount is < 1 or > 62 || !double.IsFinite(elapsedSeconds) || !double.IsFinite(port.RgbPeriodSeconds) || port.RgbPeriodSeconds is < 1 or > 60 || port.RgbBrightness is < 0 or > 100 || !Enum.IsDefined(port.RgbEffect)) throw new ArgumentException("Invalid lighting frame parameters.");
        ValidatePalette(port);
        double phase = ((elapsedSeconds / port.RgbPeriodSeconds) % 1 + 1) % 1;
        if (port.RgbDirection == RgbDirection.Reverse) phase = (1 - phase) % 1;
        double brightness = port.RgbBrightness / 100d;
        var color = LedColor.Parse(port.RgbColor.Length == 0 ? fallback : port.RgbColor);
        if (port.RgbEffect == RgbEffect.Breathing) brightness *= .08 + .92 * (.5 - .5 * Math.Cos(phase * Math.Tau));
        if (port.RgbEffect == RgbEffect.Blink && phase >= .5) brightness = 0;
        if (port.RgbEffect == RgbEffect.ColorCycle) color = Hsv(phase);
        double? heat = null;
        if (UsesTemperature(port.RgbEffect))
        {
            double? temperature = port.Source switch { TemperatureSource.Cpu => telemetry.CpuTemperature, TemperatureSource.Gpu => telemetry.GpuTemperature, _ => telemetry.CpuTemperature.HasValue && telemetry.GpuTemperature.HasValue ? Math.Max(telemetry.CpuTemperature.Value, telemetry.GpuTemperature.Value) : null };
            color = temperature.HasValue && double.IsFinite(temperature.Value) ? Hsv((1 - Math.Clamp((temperature.Value - 30) / 55, 0, 1)) * .5) : new(255, 160, 0);
            heat = temperature.HasValue && double.IsFinite(temperature.Value) ? Math.Clamp((temperature.Value - 30) / 55, 0, 1) : null;
        }
        var colors = new LedColor[port.LedCount];
        var palette = UsesPalette(port.RgbEffect) ? port.RgbPalette.Select(LedColor.Parse).ToArray() : [];
        for (int i = 0; i < colors.Length; i++)
        {
            double position = (phase + (double)i / colors.Length) % 1;
            colors[i] = (port.RgbEffect switch
            {
                RgbEffect.RainbowWave => Hsv(position),
                RgbEffect.PaletteWave => InterpolatePalette(palette, position),
                RgbEffect.Gradient => InterpolatePalette(palette, (double)i / colors.Length),
                RgbEffect.Comet => color.Scale(CometLevel(phase * colors.Length - i, colors.Length)),
                // Without a reading the whole ring is amber, like the temperature colour.
                RgbEffect.HeatRing => color.Scale(heat is { } filled ? Math.Clamp(filled * colors.Length - i, .05, 1) : 1),
                _ => color
            }).Scale(brightness);
        }
        return colors;
    }
    // Head at full level, a tail fading over half the ring, and a soft front edge.
    private static double CometLevel(double behind, int count)
    {
        behind = (behind % count + count) % count; double tail = Math.Max(1, count * .5);
        if (behind > count - 1) return Math.Max(behind - (count - 1), behind < tail ? Math.Pow(1 - behind / tail, 2) : 0);
        return behind < tail ? Math.Pow(1 - behind / tail, 2) : 0;
    }
    private static LedColor InterpolatePalette(LedColor[] colors, double position)
    {
        double index = position * colors.Length; int start = (int)index; double amount = index - start;
        var a = colors[start % colors.Length]; var b = colors[(start + 1) % colors.Length];
        return new((byte)Math.Round(a.Red + (b.Red - a.Red) * amount),
            (byte)Math.Round(a.Green + (b.Green - a.Green) * amount),
            (byte)Math.Round(a.Blue + (b.Blue - a.Blue) * amount));
    }
    private static LedColor Hsv(double hue)
    {
        double h = hue * 6; int sector = (int)h; byte down = (byte)Math.Round(255 * (1 - (h - sector))), up = (byte)Math.Round(255 * (h - sector));
        return (sector % 6) switch { 0 => new(255, up, 0), 1 => new(down, 255, 0), 2 => new(0, 255, up), 3 => new(0, down, 255), 4 => new(up, 0, 255), _ => new(255, 0, down) };
    }
}
