using System.Text.Json;
using ThermalDesk.Core;

internal static class StudioTests
{
    private static bool Rejects(Action action) { try { action(); return false; } catch (ArgumentException) { return true; } }
    private static Telemetry Sample(double? cpu, double? gpu = 50) => new(DateTimeOffset.UnixEpoch, cpu, gpu, 20, 30, 40);
    public static void Run(Action<bool, string> check)
    {
        // Profiles written by older versions have none of the new fields.
        var old = JsonSerializer.Deserialize<Settings>("{\"SchemaVersion\":1,\"Panel\":{\"UseCustomLayout\":true,\"Widgets\":[{\"Id\":\"a\",\"Name\":\"CPU\"}]},\"Ports\":[{\"Port\":1},{\"Port\":2},{\"Port\":3},{\"Port\":4},{\"Port\":5}]}", Settings.JsonOptions)!;
        old.Validate();
        check(old.Appearance == AppAppearance.Dark && old.SavedLayouts.Count == 0, "old profile stays dark and has no saved layouts");
        check(old.Panel.Widgets[0] is { Caption: "", SecondColor: "", Kind: WidgetKind.Text }, "old widget keeps its style");
        check((int)RgbEffect.PaletteWave == 6 && (int)RgbEffect.Gradient == 7 && (int)WidgetKind.OnlineImage == 10 && (int)WidgetKind.ArcGauge == 11, "new enum values follow the old ones");
        check(!new Settings().Panel.UseCustomLayout && !new Settings().Aio.UseCustomLayout, "a profile without layouts keeps the built-in picture");
        var fresh = SettingsStore.Load(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "missing.json")); fresh.Validate();
        check(fresh.Panel is { UseCustomLayout: true, Enabled: false, Widgets.Count: > 3 } && fresh.Aio is { UseCustomLayout: true, Enabled: false, Widgets.Count: > 3 } && !fresh.HasUsbSelection, "a new installation starts with the new layouts and no device on");
        var invalid = new Settings { Appearance = (AppAppearance)9 }; check(Rejects(invalid.Validate), "unknown appearance is rejected");

        var port = new PortSettings { Port = 1, Rgb = true, LedCount = 12, RgbBrightness = 100, RgbColor = "FF0000", RgbPeriodSeconds = 4, RgbPalette = ["FF0000", "0000FF"], RgbEffect = RgbEffect.Gradient };
        LedColor[] At(double time, double? cpu = 50) => Lighting.Frame(port, "00FF00", time, Sample(cpu));
        check(At(0).SequenceEqual(At(1.3)) && At(0).Distinct().Count() > 4, "gradient stands still and uses the palette");
        port.RgbEffect = RgbEffect.Comet;
        int Head(double time) { var f = At(time); return Array.IndexOf(f, f.MaxBy(c => c.Red)); }
        check(Head(0) == 0 && Head(1) == 3 && Head(2) == 6 && At(1).Count(c => c.Red == 0) >= 5, "comet runs around the ring with a dark gap");
        port.RgbDirection = RgbDirection.Reverse; check(Head(1) == 9, "comet follows the direction"); port.RgbDirection = RgbDirection.Forward;
        port.RgbEffect = RgbEffect.HeatRing; port.Source = TemperatureSource.Cpu;
        int Lit(double? cpu) => At(0, cpu).Count(c => Math.Max(c.Red, Math.Max(c.Green, c.Blue)) > 100);
        check(Lit(30) == 0 && Lit(57.5) == 6 && Lit(85) == 12 && Lit(44) < Lit(70), "heat ring fills with temperature");
        check(At(0, null).All(c => c == new LedColor(255, 160, 0)) && At(0, double.NaN).All(c => c == new LedColor(255, 160, 0)), "heat ring without a reading is amber");
        foreach (var effect in new[] { RgbEffect.Gradient, RgbEffect.Comet, RgbEffect.HeatRing }) foreach (int leds in new[] { 1, 2, 62 })
        { port.RgbEffect = effect; port.LedCount = leds; for (int i = -20; i < 60; i++) check(At(i * .17).Length == leds, $"{effect} is stable with {leds} LEDs"); }
        port.RgbEffect = RgbEffect.Gradient; port.RgbPalette = []; check(Rejects(() => At(0)), "gradient needs colors");

        foreach (var scene in LightingScenes.All)
        {
            var target = new PortSettings { Port = 3, Name = "Top", Role = PortRole.Fan, Mode = ControlMode.Curve, LedCount = 18, RgbBrightness = 35, RgbOffRequested = true, RgbDirection = RgbDirection.Reverse };
            LightingScenes.Apply(target, scene); Lighting.ValidatePalette(target);
            check(target is { Rgb: true, RgbOffRequested: false, Name: "Top", LedCount: 18, RgbBrightness: 35, Mode: ControlMode.Curve, Role: PortRole.Fan } && target.RgbEffect == scene.Effect, scene.Id + " changes only the look");
            check(LightingScenes.Identify(target) == scene, scene.Id + " is recognised again");
            target.RgbEffect = RgbEffect.Blink; target.RgbColor = "123456"; check(LightingScenes.Identify(target) is null, scene.Id + " is not claimed for other looks");
        }
        var lit = new PortSettings { Port = 2, Rgb = true, RgbEffect = RgbEffect.PaletteWave, RgbPalette = ["111111", "222222"], LedCount = 30, FixedDuty = 44 }; var fan = new PortSettings { Port = 2, Name = "Front", FixedDuty = 61, Source = TemperatureSource.Gpu };
        Lighting.CopyLighting(lit, fan); fan.RgbPalette[0] = "333333";
        check(fan is { Name: "Front", FixedDuty: 61, Source: TemperatureSource.Gpu, LedCount: 30, Rgb: true } && lit.RgbPalette[0] == "111111", "lighting is copied without cooling and without sharing lists");

        foreach (var (kind, source, valid) in new[] { (WidgetKind.ArcGauge, WidgetSource.Clock, false), (WidgetKind.AreaGraph, WidgetSource.Text, false), (WidgetKind.PillBar, WidgetSource.Date, false), (WidgetKind.StatTile, WidgetSource.Clock, true), (WidgetKind.StatTile, WidgetSource.TextFileLog, false), (WidgetKind.AnalogClock, WidgetSource.Clock, true), (WidgetKind.AnalogClock, WidgetSource.CpuLoad, false), (WidgetKind.ArcGauge, WidgetSource.CpuLoad, true) })
        {
            var display = new DisplaySettings { Widgets = [new() { Kind = kind, Source = source, ValueFormat = source is WidgetSource.Clock or WidgetSource.Date ? "HH:mm" : "0", Width = 100, Height = 100 }] };
            check(Rejects(() => WidgetLayout.Validate(display, 480, 480)) == !valid, $"{kind} with {source}");
        }
        foreach (var bad in new Action<LcdWidget>[] { w => w.Caption = new string('x', 41), w => w.Caption = "a\nb", w => w.Caption = null!, w => w.SecondColor = "red", w => w.SecondColor = null! })
        { var w = new LcdWidget(); bad(w); check(Rejects(() => WidgetLayout.Validate(new() { Widgets = [w] }, 480, 480)), "invalid caption or second color is rejected"); }

        var display1 = LcdPresets.Create(new() { Enabled = true, Brightness = 33, FramesPerSecond = 4, Rotation = 90 }, "tall-rings", 480, 128);
        check(LayoutLibrary.KeepBeforeReplacing([], display1, 480, 128).Count == 0, "a supplied layout is not stored again");
        display1.Widgets[0].TextTemplate = "MINE";
        var kept = LayoutLibrary.KeepBeforeReplacing([], display1, 480, 128);
        check(kept.Count == 1 && kept[0] is { Name: "Previous layout", Automatic: true, Width: 128, Height: 480 } && kept[0].Widgets[0].TextTemplate == "MINE", "own work is kept before it is replaced");
        check(LayoutLibrary.KeepBeforeReplacing(kept, display1, 480, 128).Count == 1, "the same work is kept once");
        var replaced = LcdPresets.Create(display1, "wide-tiles", 480, 128); var back = LayoutLibrary.Apply(replaced, kept[0], 480, 128);
        check(back is { Rotation: 90, Enabled: true, Brightness: 33, FramesPerSecond: 4 } && LayoutLibrary.SameLook(back, display1.BackgroundColor, display1.Widgets), "a kept layout returns with its orientation and keeps device settings");
        back.Widgets[0].TextTemplate = "CHANGED"; check(kept[0].Widgets[0].TextTemplate == "MINE", "a used layout is independent of the saved one");
        for (int i = 0; i < 6; i++) { display1.Widgets[0].TextTemplate = "V" + i; kept = LayoutLibrary.KeepBeforeReplacing(kept, display1, 480, 128); }
        check(kept.Count == 3 && kept[^1].Widgets[0].TextTemplate == "V5", "automatic copies are bounded and the newest survives");
        var round = LayoutLibrary.Capture(LcdPresets.Create(new(), "round-halo", 480, 480), 480, 480, " Mine "); kept.Add(round);
        check(round.Name == "Mine" && LayoutLibrary.For(kept, 480, 480).Single() == round && LayoutLibrary.For(kept, 480, 128).Count() == 3, "layouts are offered for their own display");
        var profile = new Settings { SavedLayouts = kept, Appearance = AppAppearance.Light }; profile.Validate(); var copy = profile.Copy();
        check(copy.SavedLayouts.Count == 4 && copy.Appearance == AppAppearance.Light && copy.SavedLayouts[3].Widgets.Count == round.Widgets.Count, "saved layouts and appearance survive the profile");
        copy.SavedLayouts[3].Name = copy.SavedLayouts[3].Name; copy.SavedLayouts.Add(round); check(Rejects(copy.Validate), "duplicate layout names are rejected");
        var large = Enumerable.Range(0, 7).Select(i => new SavedLayout { Name = "L" + i, Width = 480, Height = 480, Widgets = Enumerable.Range(0, 40).Select(_ => new LcdWidget()).ToList() }).ToList();
        check(Rejects(() => LayoutLibrary.Validate(large)), "total saved size is bounded");
        large.RemoveAt(6); profile.SavedLayouts = large; foreach (var w in large.SelectMany(l => l.Widgets)) { w.LogFilePath = "C:\\" + new string('a', 400); w.TextTemplate = new string('t', 200); }
        profile.Panel.Widgets = large[0].Copy().Widgets; profile.Aio.Widgets = large[1].Copy().Widgets; foreach (var w in profile.Panel.Widgets) { w.Width = 100; }
        profile.Validate(); check(JsonSerializer.SerializeToUtf8Bytes(profile, Settings.JsonOptions).Length < SettingsStore.MaximumProfileBytes, "the fullest allowed library still fits the profile limit");
    }
    private static DisplaySettings Copy(this SavedLayout layout) => new DisplaySettings { Widgets = layout.Widgets }.Copy();
}
