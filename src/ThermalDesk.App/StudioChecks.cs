using ThermalDesk.Core;

namespace ThermalDesk.App;

internal static class StudioChecks
{
    internal static int Run(string directory)
    {
        int count = 0; void Check(bool value, string name) { count++; if (!value) throw new InvalidOperationException("Studios: " + name); }
        static double Light(Color c) { static double L(byte v) { double x = v / 255d; return x <= .03928 ? x / 12.92 : Math.Pow((x + .055) / 1.055, 2.4); } return .2126 * L(c.R) + .7152 * L(c.G) + .0722 * L(c.B); }
        static double Contrast(Color a, Color b) { double x = Light(a), y = Light(b); return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05); }
        foreach (var p in new[] { Palette.Dark, Palette.Bright })
        {
            string name = p.Light ? "light" : "dark"; Check(p.Stored.Select(c => c.ToArgb()).Distinct().Count() == p.Stored.Length, name + " roles are distinct, so switching themes cannot mix them up");
            foreach (var back in new[] { p.Window, p.Sidebar, p.Card, p.Raised, p.AccentSoft })
            {
                Check(Contrast(p.Text, back) >= 7, $"{name} text is easy to read on {back}"); Check(Contrast(p.Muted, back) >= 4.5, $"{name} secondary text is readable on {back} ({Contrast(p.Muted, back):0.00})");
            }
            foreach (var back in new[] { p.Window, p.Card }) foreach (var ink in new[] { p.Accent, p.Warning, p.Danger, p.Cpu, p.Gpu }) Check(Contrast(ink, back) >= 4.5, $"{name} {ink} is readable on {back} ({Contrast(ink, back):0.00})");
            Check(Contrast(p.OnAccent, p.Accent) >= 4.5, name + " text on the accent is readable");
        }
        try
        {
            foreach (var look in new[] { AppAppearance.Dark, AppAppearance.Light })
            {
                string name = look.ToString().ToLowerInvariant(); Theme.Apply(look); var settings = Demo(); settings.Appearance = look;
                using var form = new MainForm(settings, Path.Combine(directory, $"studio-{name}.json")); count += form.ExerciseStudiosForTest(directory, name);
                using var designer = new WidgetDesignerForm("Design check", settings.Panel, 480, 128, () => SampleTelemetry.Complete(new(DateTimeOffset.Now, 55, 46, 23, 41, 48))); designer.RenderForTest(Path.Combine(directory, $"designer-{name}.png"));
                foreach (var display in new[] { (Look: settings.Panel, Width: 480, Height: 128), (Look: settings.Aio, Width: 480, Height: 480) }) { using var tools = new WidgetDesignerForm("Design check", display.Look, display.Width, display.Height, () => SampleTelemetry.Complete(new(DateTimeOffset.Now, 55, 46, 23, 41, 48))); count += tools.ExerciseStudioForTest(); }
                using var wiring = new PortEditorForm(settings.Ports[0]); wiring.StartPosition = FormStartPosition.Manual; wiring.Location = new(-20000, -20000); wiring.Show(); Application.DoEvents(); using var image = new Bitmap(wiring.Width, wiring.Height); wiring.DrawToBitmap(image, new(Point.Empty, wiring.Size)); image.Save(Path.Combine(directory, $"port-{name}.png"));
            }
            Theme.Apply(AppAppearance.System); Check(Theme.IsLight == Theme.WindowsIsLight(), "the system choice follows Windows");
        }
        finally { Theme.Apply(AppAppearance.Dark); }
        return count;
    }
    private static Settings Demo()
    {
        var s = new Settings { RgbEnabled = true }; string[] names = ["Front top", "Front middle", "Front bottom", "Rear", "Radiator"];
        foreach (var p in s.Ports) { p.Name = names[p.Port - 1]; p.LedCount = 12; p.Rgb = p.Port != 5; p.RgbBrightness = 70; }
        s.Ports[0].RgbEffect = RgbEffect.PaletteWave; s.Ports[0].RgbPalette = ["F90006", "AA00FF"]; s.Ports[2].RgbEffect = RgbEffect.RainbowWave; s.Ports[3].RgbColor = "FF6A00";
        s.Panel = LcdPresets.Create(s.Panel, "tall-tiles", 480, 128); s.Aio = LcdPresets.Create(s.Aio, "round-halo", 480, 480); return s;
    }
}

internal sealed partial class MainForm
{
    internal int ExerciseStudiosForTest(string directory, string look)
    {
        int count = 0; void Check(bool value, string name) { count++; if (!value) throw new InvalidOperationException($"Studios ({look}): " + name); }
        ShowOffscreenForTest(); ClientSize = new Size(1180, 820); engine.Start(ReadSettings(), false); Check(SpinWait.SpinUntil(() => engine.Latest.CpuTemperature is not null, 4000), "preview readings arrive");
        void Shot(string name) { Application.DoEvents(); using var image = new Bitmap(Width, Height); DrawToBitmap(image, new Rectangle(Point.Empty, Size)); image.Save(Path.Combine(directory, $"{name}-{look}.png")); }
        void Go(string page) { navigation.Single(b => b.Text == page).PerformClick(); Application.DoEvents(); RefreshData(); }
        PortSettings Port(int n) => ReadSettings().Ports.Single(p => p.Port == n);

        Go("Lighting"); var before = ReadSettings(); Check(lights.CardsForTest[0].LedsForTest is { Length: 12 } && lights.CardsForTest[4].State == "Not controlled", "fans show their own light"); Shot("lighting");
        lights.EffectForTest(RgbEffect.Comet).ClickForTest(); Check(Port(1).RgbEffect == RgbEffect.Comet && Port(2).RgbEffect == RgbEffect.Static && Port(1).RgbPalette.Count == 2, "one click changes the effect of one fan");
        Check(Port(1).Mode == before.Ports[0].Mode && Port(1).Curve.SequenceEqual(before.Ports[0].Curve) && Port(1).Name == "Front top", "lighting keeps cooling and names"); lights.Undo(); Check(Port(1).RgbEffect == RgbEffect.PaletteWave, "undo takes back the effect");
        lights.PaletteForTest.PickForTest(1); lights.PadForTest.PickForTest(1 / 3d, 0); Check(Port(1).RgbPalette[1] == "00FF00" && Port(1).RgbPalette[0] == "F90006", "the color field edits the chosen palette color: " + string.Join(",", Port(1).RgbPalette));
        lights.AddColorForTest(); Check(Port(1).RgbPalette.Count == 3, "a palette can grow"); lights.RemoveColorForTest(); lights.RemoveColorForTest(); lights.RemoveColorForTest(); Check(Port(1).RgbPalette.Count == 2, "a palette keeps two colors");
        lights.SelectPort(1); string shared = ReadSettings().RgbColor; lights.EndGestureForTest(); lights.HexForTest.Text = "3366FF"; Check(ReadSettings().RgbColor == "3366FF" && Port(2).RgbColor == "" && Port(4).RgbColor == "FF6A00", "the shared color reaches fans that use it"); lights.Undo(); Check(ReadSettings().RgbColor == shared && color.Text == shared, "undo restores the shared color");
        lights.OwnerForTest.PickForTest(0); Check(Port(2).RgbColor == shared && Port(3).RgbColor == "", "own color starts with the same color"); lights.ScopeForTest.PickForTest(1); lights.SceneForTest("ocean").ClickForTest();
        Check(ReadSettings().Ports.Take(4).All(p => LightingScenes.Identify(p)?.Id == "ocean") && !Port(5).Rgb, "a scene reaches all lit fans and leaves the others alone"); lights.Undo(); Check(Port(3).RgbEffect == RgbEffect.RainbowWave && Port(4).RgbColor == "FF6A00", "undo restores every fan at once");
        lights.ScopeForTest.PickForTest(0); lights.SelectPort(4); Check(!lights.PadForTest.Enabled && lights.StateForTest.SelectedIndex == 2, "a fan that is not controlled offers only On"); lights.StateForTest.PickForTest(1); Check(Port(5) is { Rgb: false, RgbOffRequested: true }, "off keeps the fan dark"); lights.StateForTest.PickForTest(0); Check(Port(5).Rgb && lights.PadForTest.Enabled, "on enables the controls"); lights.StateForTest.PickForTest(2); Check(Port(5) is { Rgb: false, RgbOffRequested: false }, "release gives the light back");
        rgb.Checked = false; Check(lights.HintForTest.Contains("off") && lights.CardsForTest[0].State == "Paused", "the main switch explains itself"); rgb.Checked = true;

        // Memory modules join the same page, and never the fan profile.
        memoryLights = [new() { Address = 0x19, Rgb = true, RgbEffect = RgbEffect.RainbowWave }, new() { Address = 0x1B }]; memoryLighting.Checked = true; Application.DoEvents(); Check(lights.CardsForTest.Length == 7 && lights.CardsForTest[5].LedsForTest is { Length: 10 } && lights.CardsForTest[6].State == "Not controlled", "memory modules appear beside the fans");
        MemoryLight Module(int address) => ReadSettings().MemoryLights.Single(m => m.Address == address); var fans = ReadSettings().Ports.Select(p => System.Text.Json.JsonSerializer.Serialize(p)).ToArray(); lights.SelectPort(6); Check(!lights.LedsForTest.Visible && lights.HintForTest.Contains("module"), "a module offers no LED count and explains itself");
        lights.SceneForTest("sunset").ClickForTest(); Check(Module(0x1B) is { Rgb: true, RgbEffect: RgbEffect.PaletteWave } && Module(0x19).RgbEffect == RgbEffect.RainbowWave && ReadSettings().Ports.Select(p => System.Text.Json.JsonSerializer.Serialize(p)).SequenceEqual(fans), "a scene reaches one module and no fan"); Shot("lighting-memory");
        lights.ScopeForTest.PickForTest(1); lights.SceneForTest("ocean").ClickForTest(); Check(Module(0x19).RgbPalette.SequenceEqual(Port(1).RgbPalette) && Port(2).RgbEffect == Module(0x1B).RgbEffect, "one click gives fans and memory the same look"); lights.Undo(); Check(Module(0x19).RgbEffect == RgbEffect.RainbowWave, "undo covers memory too"); lights.ScopeForTest.PickForTest(0);
        memoryLighting.Checked = false; Application.DoEvents(); Check(lights.CardsForTest.Length == 5 && ReadSettings() is { MemoryLighting: false, MemoryLights.Count: 2 }, "hiding memory keeps its looks"); lights.Undo(); lights.SelectPort(0);

        Go("Displays"); displayStudio.Open(0); Application.DoEvents(); Check(panelEditor.TilesForTest.Count == 11 && panelEditor.TilesForTest.Single(t => t.Selected).Title == "Tiles", "the gallery marks the current layout: " + panelEditor.TilesForTest.Count); Shot("displays-panel");
        Check(panelEditor.PreviewForTest.CanvasSize == new Size(128, 480) && panelEditor.PreviewForTest.WidgetAtForTest(.5, .1) is not null, "the preview is upright and its parts can be clicked");
        panelEditor.EditForTest(d => { d.Widgets[0].X += 3; d.Brightness = 55; }); var own = panelEditor.Read(); panelEditor.TilesForTest.Single(t => t.Title == "Arcs").ClickForTest(); Application.DoEvents();
        var kept = ReadSettings(); Check(kept.Panel.Brightness == 55 && kept.Panel.Rotation == 90 && kept.SavedLayouts.Single() is { Automatic: true, Name: "Previous layout" } && kept.SavedLayouts[0].Widgets[0].X == own.Widgets[0].X, "own work is kept before a layout replaces it");
        Check(panelEditor.TilesForTest[0].Title == "Previous layout" && panelEditor.TilesForTest.Single(t => t.Selected).Title == "Arcs", "the kept layout is offered first"); panelEditor.Undo(); Check(panelEditor.Read().Widgets[0].X == own.Widgets[0].X, "undo brings the layout back");
        panelEditor.TilesForTest.Single(t => t.Title == "Pulse").ClickForTest(); panelEditor.TilesForTest.Single(t => t.Title == "Previous layout").ClickForTest(); Check(panelEditor.Read().Widgets[0].X == own.Widgets[0].X && ReadSettings().SavedLayouts.Count == 1, "a kept layout returns without piling up copies");
        panelEditor.TilesForTest.Single(t => t.Title == "Tiles").ClickForTest(); panelEditor.MountForTest(0); Check(LayoutLibrary.SameLook(panelEditor.Read(), "060A12", LcdPresets.Create(new(), "wide-tiles", 480, 128).Widgets), "turning the panel picks the matching layout"); Application.DoEvents(); Shot("displays-wide");
        panelEditor.TilesForTest.Single(t => t.Title == "Classic").ClickForTest(); Check(!panelEditor.Read().UseCustomLayout, "the classic picture stays available"); panelEditor.SaveLayoutAs("Desk"); Check(ReadSettings().SavedLayouts.Any(l => l.Name == "Desk" && !l.Automatic), "a layout can be saved");
        panelEditor.ContentForTest(DisplayContent.Image); Application.DoEvents(); Check(panelEditor.PreviewForTest.Problem.Length > 0, "a missing picture explains what to do"); Shot("displays-picture"); panelEditor.ContentForTest(DisplayContent.Dashboard);
        displayStudio.Open(1); Application.DoEvents(); Check(aioEditor.Visible && !panelEditor.Visible && aioEditor.TilesForTest.Count == 11, "the round display has its own gallery"); Shot("displays-round");

        foreach (var page in new[] { "Overview", "Cooling", "Sensors", "Processes", "Settings", "Diagnostics", "About" }) { Go(page); Shot("page-" + page.ToLowerInvariant()); }
        // Switching back and forth while the window is open must leave no color behind.
        List<(string, int, int)> Colors() { var all = new List<(string, int, int)>(); void Walk(Control c, string path) { all.Add((path, c.BackColor.ToArgb(), c.ForeColor.ToArgb())); for (int i = 0; i < c.Controls.Count; i++) Walk(c.Controls[i], path + "/" + c.Controls[i].GetType().Name + i); } Walk(this, ""); return all; }
        var first = Colors(); bool light = Theme.IsLight; appearance.PickForTest(light ? 0 : 1); Check(Theme.IsLight != light && ReadSettings().Appearance == (light ? AppAppearance.Dark : AppAppearance.Light), "the appearance switches at once and is saved"); Application.DoEvents();
        var old = light ? Palette.Bright : Palette.Dark; var leftover = Colors().Where(c => c.Item2 == old.Window.ToArgb() || c.Item2 == old.Sidebar.ToArgb() || c.Item2 == old.Raised.ToArgb() || c.Item3 == old.Text.ToArgb() || c.Item3 == old.Muted.ToArgb()).Select(c => c.Item1).ToList();
        Check(leftover.Count == 0, "no control keeps the old theme: " + string.Join(", ", leftover.Take(6))); Go("Settings"); Shot("switched-from");
        appearance.PickForTest(light ? 1 : 0); Application.DoEvents(); var again = Colors(); var changed = first.Zip(again).Where(p => p.First != p.Second).Select(p => p.First.Item1).ToList(); Check(changed.Count == 0, "switching back restores every color: " + string.Join(", ", changed.Take(6)));
        Task.Run(async () => await engine.Stop()).GetAwaiter().GetResult(); return count;
    }
}
