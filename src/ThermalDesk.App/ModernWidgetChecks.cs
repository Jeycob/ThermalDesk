using System.Drawing.Imaging;
using ThermalDesk.Core;

namespace ThermalDesk.App;

internal static class ModernWidgetChecks
{
    internal static void Run(Action<bool, string> check, Telemetry t, string directory)
    {
        check(FrameRenderer.SplitValue("45 °C") == ("45", "°C") && FrameRenderer.SplitValue("— °C") == ("—", "°C") && FrameRenderer.SplitValue("3.5 GiB") == ("3.5", "GiB") && FrameRenderer.SplitValue("12:34") == ("12:34", "") && FrameRenderer.SplitValue("CPU 45 °C") == ("CPU 45 °C", ""), "value and unit are separated only when the text starts with a number");
        var empty = new Telemetry(t.Time, null, null, null, null, null); var complete = SampleTelemetry.Complete(empty);
        check(complete.CpuTemperature is > 0 && complete.History.Points.Count > 100 && SampleTelemetry.Complete(t with { CpuTemperature = 91 }).CpuTemperature == 91, "gallery samples fill gaps and keep real readings");
        using var renderer = new FrameRenderer();
        foreach (var (w, h) in new[] { (480, 128), (480, 480) })
        {
            var modern = LcdPresets.Available(w, h).Where(p => LcdPresets.Create(new(), p.Id, w, h).Widgets.Any(x => x.Kind >= WidgetKind.ArcGauge)).ToList(); check(modern.Count >= 4, "modern layouts are offered");
            foreach (bool missing in new[] { false, true })
            {
                int cellW = w == h ? 300 : modern.Max(p => p.Portrait ? 128 : 480), cellH = w == h ? 300 : 480; var wide = modern.Where(p => !p.Portrait).ToList(); var tall = modern.Where(p => p.Portrait).ToList();
                using var sheet = new Bitmap(w == h ? modern.Count * 320 : 1000 + tall.Count * 148, w == h ? 320 : 500); using var g = Graphics.FromImage(sheet); g.Clear(Color.FromArgb(40, 40, 46));
                foreach (var preset in modern)
                {
                    var s = LcdPresets.Create(new(), preset.Id, w, h); s.Rotation = 0; var size = preset.Portrait ? new Size(128, 480) : new Size(w, h);
                    using var image = renderer.Render(missing ? empty with { RenderTime = empty.Time } : complete, s, size.Width, size.Height); int at = modern.IndexOf(preset);
                    if (w == h) { using var circle = new System.Drawing.Drawing2D.GraphicsPath(); circle.AddEllipse(10 + at * 320, 10, 300, 300); g.SetClip(circle); g.DrawImage(image, 10 + at * 320, 10, 300, 300); g.ResetClip(); }
                    else if (preset.Portrait) g.DrawImageUnscaled(image, 1000 + tall.IndexOf(preset) * 148, 10); else g.DrawImageUnscaled(image, 10 + wide.IndexOf(preset) % 2 * 490, 10 + wide.IndexOf(preset) / 2 * 138);
                    if (w == h) foreach (var x in s.Widgets.Where(x => x.Kind is not (WidgetKind.ArcGauge or WidgetKind.AnalogClock)))
                        check(new[] { (x.X, x.Y), (x.X + x.Width, x.Y), (x.X, x.Y + x.Height), (x.X + x.Width, x.Y + x.Height) }.All(p => Math.Pow(p.Item1 - 240, 2) + Math.Pow(p.Item2 - 240, 2) <= 240 * 240), $"{preset.Id}/{x.Name} stays inside the round glass");
                }
                sheet.Save(Path.Combine(directory, $"modern-{h}{(missing ? "-missing" : "")}.png"), ImageFormat.Png);
            }
        }
        // The picture must be redrawn when something visible changes, and only then.
        var clock = LcdPresets.Create(new(), "round-analog", 480, 480); var at0 = t with { RenderTime = t.Time };
        check(FrameRenderer.VisualKey(at0, clock) != FrameRenderer.VisualKey(at0 with { RenderTime = t.Time.AddSeconds(1) }, clock), "the second hand moves");
        clock.Widgets[0].ValueFormat = "HH:mm"; var start = new DateTimeOffset(2027, 1, 2, 10, 0, 1, TimeSpan.Zero);
        check(FrameRenderer.VisualKey(at0 with { Time = start, RenderTime = start }, clock) == FrameRenderer.VisualKey(at0 with { Time = start, RenderTime = start.AddSeconds(1) }, clock), "a clock without seconds is not redrawn every second");
        var arc = new DisplaySettings { UseCustomLayout = true, Widgets = [new() { Kind = WidgetKind.ArcGauge, Source = WidgetSource.CpuTemperature, GaugeShowText = false, X = 0, Y = 0, Width = 128, Height = 128, Foreground = "FF0000", SecondColor = "0000FF" }] };
        using var hot = renderer.Render(t with { CpuTemperature = 100 }, arc, 128, 128); int red = 0, blue = 0;
        for (int y = 0; y < 128; y++) for (int x = 0; x < 128; x++) { var c = hot.GetPixel(x, y); if (c.R > 200 && c.B < 60 && c.G < 60) red++; if (c.B > 200 && c.R < 60 && c.G < 60) blue++; }
        check(red > 20 && blue > 20, "the second color ends the arc");
    }
}
