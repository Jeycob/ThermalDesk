namespace ThermalDesk.Core;

/// <summary>A ready-made look. Empty colour means the shared colour; an empty palette keeps the saved one.</summary>
public sealed record LightingScene(string Id, string Name, RgbEffect Effect, string Color, IReadOnlyList<string> Palette, double PeriodSeconds);

public static class LightingScenes
{
    public static IReadOnlyList<LightingScene> All { get; } = Array.AsReadOnly(new LightingScene[]
    {
        new("aurora", "Aurora", RgbEffect.PaletteWave, "", ["00FF9C", "00B3FF", "7A3CFF", "00FFD0"], 12),
        new("ocean", "Ocean", RgbEffect.PaletteWave, "", ["001CFF", "00A2FF", "00FFE0"], 10),
        new("sunset", "Sunset", RgbEffect.PaletteWave, "", ["FF2A00", "FF7A00", "FF0066", "7A00FF"], 12),
        new("fire-ice", "Fire and ice", RgbEffect.Gradient, "", ["FF2400", "FF7A00", "0060FF", "00D5FF"], 8),
        new("neon", "Neon", RgbEffect.PaletteWave, "", ["FF00A8", "00F0FF"], 6),
        new("comet", "Comet", RgbEffect.Comet, "00C8FF", [], 2),
        new("rainbow", "Rainbow", RgbEffect.RainbowWave, "", [], 8),
        new("heat", "Temperature ring", RgbEffect.HeatRing, "", [], 4),
        new("calm", "Calm white", RgbEffect.Static, "FFB46B", [], 4),
        new("shared", "Shared color", RgbEffect.Static, "", [], 4)
    });
    // LED count, brightness, direction, name, wiring and cooling stay untouched.
    public static void Apply(PortSettings port, LightingScene scene)
    {
        port.Rgb = true; port.RgbOffRequested = false; port.RgbEffect = scene.Effect;
        if (Lighting.UsesColor(scene.Effect)) port.RgbColor = scene.Color;
        if (Lighting.UsesPalette(scene.Effect)) port.RgbPalette = scene.Palette.ToList();
        if (Lighting.UsesPeriod(scene.Effect)) port.RgbPeriodSeconds = scene.PeriodSeconds;
    }
    public static LightingScene? Identify(PortSettings port) => !port.Rgb ? null : All.FirstOrDefault(s => s.Effect == port.RgbEffect &&
        (!Lighting.UsesColor(s.Effect) || string.Equals(s.Color, port.RgbColor.TrimStart('#'), StringComparison.OrdinalIgnoreCase)) &&
        (!Lighting.UsesPalette(s.Effect) || s.Palette.SequenceEqual(port.RgbPalette.Select(c => c.TrimStart('#').ToUpperInvariant()))) &&
        (!Lighting.UsesPeriod(s.Effect) || s.PeriodSeconds == port.RgbPeriodSeconds));
}
