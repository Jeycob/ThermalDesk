namespace ThermalDesk.Core;

// Layouts built from the styles added in 0.5. Ids and content of the older
// layouts stay as they are, so a saved layout never changes by itself.
public static partial class LcdPresets
{
    private const string Night = "060A12", Surface = "121A27", Track = "202C3D", Ink = "F4F8FC", Soft = "8FA3B8";
    private static readonly (string From, string To) CpuTone = ("22D3EE", "34D399"), GpuTone = ("A78BFA", "F472B6"), MemoryTone = ("FBBF24", "FB923C"), LoadTone = ("38BDF8", "818CF8");
    private static string BackgroundOf(string id) => IsModern(id) ? Night : "0A111D";
    internal static bool IsModern(string id) => id.Split('-')[^1] is "tiles" or "arcs" or "pulse" or "night" or "halo" or "duo" or "analog";

    /// <summary>The layout a new installation starts with, for a canvas as the viewer sees it.</summary>
    public static List<LcdWidget> Recommended(int width, int height) =>
        Build(width >= height * 2 ? "wide-tiles" : width < 240 ? "tall-tiles" : "round-halo");

    private static LcdWidget Modern(WidgetKind kind, string name, WidgetSource source, string template, string caption,
        int x, int y, int w, int h, float font, (string From, string To) tone) => new()
    {
        Name = name, Kind = kind, Source = source, TextTemplate = template, Caption = caption, X = x, Y = y, Width = w, Height = h,
        FontFamily = "Segoe UI", FontSize = font, ValueFormat = "0", Foreground = tone.From, SecondColor = tone.To, GaugeTrackColor = Track, GaugeTextColor = Ink, GaugeThickness = 10
    };
    private static LcdWidget Tile(string name, WidgetSource source, string template, int x, int y, int w, int h, float font, (string, string) tone, string format = "0")
    {
        var tile = Modern(WidgetKind.StatTile, name, source, template, name.ToUpperInvariant(), x, y, w, h, font, tone);
        tile.Background = Surface; tile.CornerRadius = 14; tile.ValueFormat = format; tile.GaugeThickness = 5; return tile;
    }
    private static LcdWidget Arc(string name, WidgetSource source, string template, int x, int y, int size, float font, float thickness, (string, string) tone, bool text = true)
    {
        var arc = Modern(WidgetKind.ArcGauge, name, source, template, name.ToUpperInvariant(), x, y, size, size, font, tone);
        arc.GaugeThickness = thickness; arc.GaugeShowText = text; return arc;
    }
    private static LcdWidget Pill(string name, WidgetSource source, int x, int y, int w, int h, float font, (string, string) tone, string template = "{value}%")
    {
        var pill = Modern(WidgetKind.PillBar, name, source, template, name, x, y, w, h, font, tone); pill.GaugeThickness = 7; return pill;
    }
    private static LcdWidget Area(string name, WidgetSource source, string template, int x, int y, int w, int h, float font, (string, string) tone)
    {
        var area = Modern(WidgetKind.AreaGraph, name, source, template, name.ToUpperInvariant(), x, y, w, h, font, tone);
        area.Background = Surface; area.CornerRadius = 14; area.GraphMinutes = 15; area.GraphLineWidth = 2.5f; return area;
    }
    /// <summary>A ready-to-use widget of one of the newer styles, or null for the older ones.</summary>
    public static LcdWidget? Starter(WidgetKind kind, int width, int height)
    {
        int w = width - 16, h = height - 16, disc = Math.Min(170, Math.Min(w, h));
        return kind switch
        {
            WidgetKind.StatTile => Tile("CPU", WidgetSource.CpuTemperature, "{value} °C", 8, 8, Math.Min(150, w), Math.Min(112, h), width < 240 ? 34 : 42, CpuTone),
            WidgetKind.ArcGauge => Arc("CPU", WidgetSource.CpuTemperature, "{value} °C", 8, 8, disc, disc * .29f, disc * .09f, CpuTone),
            WidgetKind.PillBar => Pill("CPU", WidgetSource.CpuTemperature, 8, 8, Math.Min(220, w), 32, 17, CpuTone, "{value} °C"),
            WidgetKind.AreaGraph => Area("GPU", WidgetSource.GpuTemperature, "{value} °C", 8, 8, Math.Min(240, w), Math.Min(112, h), width < 240 ? 24 : 32, GpuTone),
            WidgetKind.AnalogClock => new LcdWidget { Name = "Analog clock", Kind = kind, Source = WidgetSource.Clock, TextTemplate = "{value}", ValueFormat = "HH:mm:ss", X = 8, Y = 8, Width = disc, Height = disc, Foreground = CpuTone.From, GaugeTextColor = Ink, GaugeTrackColor = "3A4A60" },
            _ => null
        };
    }
    private static LcdWidget Time(string name, WidgetSource source, string format, int x, int y, int w, int h, float font, string color, bool bold = true)
    {
        var text = Text(name, source, "{value}", x, y, w, h, font, color, format); text.Bold = bold; if (!bold) text.FontFamily = "Segoe UI Light"; return text;
    }
    private static List<LcdWidget>? Modern(string id) => id switch
    {
        "wide-tiles" =>
        [
            Tile("CPU", WidgetSource.CpuTemperature, "{value} °C", 6, 8, 112, 112, 42, CpuTone),
            Tile("GPU", WidgetSource.GpuTemperature, "{value} °C", 124, 8, 112, 112, 42, GpuTone),
            Tile("GPU load", WidgetSource.GpuLoad, "{value}%", 242, 8, 112, 112, 42, LoadTone),
            Tile("Time", WidgetSource.Clock, "{value}", 360, 8, 114, 53, 27, MemoryTone, "HH:mm"),
            Tile("Memory", WidgetSource.MemoryUsedPercent, "{value}%", 360, 67, 114, 53, 22, MemoryTone)
        ],
        "wide-arcs" =>
        [
            Arc("CPU", WidgetSource.CpuTemperature, "{value} °C", 4, 4, 120, 36, 11, CpuTone),
            Arc("GPU", WidgetSource.GpuTemperature, "{value} °C", 356, 4, 120, 36, 11, GpuTone),
            Time("Clock", WidgetSource.Clock, "HH:mm", 134, 2, 212, 46, 38, Ink),
            Pill("CPU load", WidgetSource.CpuLoad, 144, 50, 192, 23, 12, CpuTone),
            Pill("GPU load", WidgetSource.GpuLoad, 144, 75, 192, 23, 12, GpuTone),
            Pill("Memory", WidgetSource.MemoryUsedPercent, 144, 100, 192, 23, 12, MemoryTone)
        ],
        "wide-pulse" =>
        [
            Area("CPU", WidgetSource.CpuTemperature, "{value} °C", 6, 8, 231, 112, 32, CpuTone),
            Area("GPU", WidgetSource.GpuTemperature, "{value} °C", 243, 8, 231, 112, 32, GpuTone)
        ],
        "wide-night" =>
        [
            Time("Clock", WidgetSource.Clock, "HH:mm", 6, 4, 250, 96, 88, Ink, bold: false),
            Time("Date", WidgetSource.Date, "dddd d MMMM", 6, 98, 250, 24, 15, Soft),
            Pill("CPU", WidgetSource.CpuTemperature, 272, 14, 190, 30, 16, CpuTone, "{value} °C"),
            Pill("GPU", WidgetSource.GpuTemperature, 272, 49, 190, 30, 16, GpuTone, "{value} °C"),
            Pill("Memory", WidgetSource.MemoryUsedPercent, 272, 84, 190, 30, 16, MemoryTone)
        ],
        "tall-tiles" =>
        [
            Time("Clock", WidgetSource.Clock, "HH:mm", 4, 6, 120, 50, 38, Ink),
            Time("Date", WidgetSource.Date, "ddd d MMM", 6, 54, 116, 20, 13, Soft),
            Tile("CPU", WidgetSource.CpuTemperature, "{value} °C", 8, 82, 112, 94, 38, CpuTone),
            Tile("GPU", WidgetSource.GpuTemperature, "{value} °C", 8, 182, 112, 94, 38, GpuTone),
            Tile("GPU load", WidgetSource.GpuLoad, "{value}%", 8, 282, 112, 92, 38, LoadTone),
            Tile("Memory", WidgetSource.MemoryUsedPercent, "{value}%", 8, 380, 112, 92, 38, MemoryTone)
        ],
        "tall-arcs" =>
        [
            Arc("CPU", WidgetSource.CpuTemperature, "{value} °C", 4, 8, 120, 36, 11, CpuTone),
            Pill("Load", WidgetSource.CpuLoad, 14, 124, 100, 24, 12, CpuTone),
            Arc("GPU", WidgetSource.GpuTemperature, "{value} °C", 4, 166, 120, 36, 11, GpuTone),
            Pill("Load", WidgetSource.GpuLoad, 14, 282, 100, 24, 12, GpuTone),
            Pill("Memory", WidgetSource.MemoryUsedPercent, 14, 330, 100, 26, 12, MemoryTone),
            Time("Clock", WidgetSource.Clock, "HH:mm", 4, 378, 120, 54, 38, Ink),
            Time("Date", WidgetSource.Date, "ddd d MMM", 6, 434, 116, 24, 14, Soft)
        ],
        "tall-pulse" =>
        [
            Time("Clock", WidgetSource.Clock, "HH:mm", 4, 6, 120, 50, 38, Ink),
            Area("CPU", WidgetSource.CpuTemperature, "{value} °C", 8, 66, 112, 130, 30, CpuTone),
            Area("GPU", WidgetSource.GpuTemperature, "{value} °C", 8, 204, 112, 130, 30, GpuTone),
            Area("GPU load", WidgetSource.GpuLoad, "{value}%", 8, 342, 112, 130, 30, LoadTone)
        ],
        "tall-night" =>
        [
            Time("Hours", WidgetSource.Clock, "HH", 2, 30, 124, 98, 86, Ink, bold: false),
            Time("Minutes", WidgetSource.Clock, "mm", 2, 126, 124, 98, 86, CpuTone.From, bold: false),
            Time("Weekday", WidgetSource.Date, "dddd", 4, 238, 120, 24, 16, Ink),
            Time("Date", WidgetSource.Date, "d MMMM", 4, 262, 120, 24, 15, Soft),
            Pill("CPU", WidgetSource.CpuTemperature, 14, 326, 100, 32, 16, CpuTone, "{value} °C"),
            Pill("GPU", WidgetSource.GpuTemperature, 14, 374, 100, 32, 16, GpuTone, "{value} °C"),
            Pill("RAM", WidgetSource.MemoryUsedPercent, 14, 422, 100, 32, 16, MemoryTone)
        ],
        "round-halo" =>
        [
            Arc("CPU ring", WidgetSource.CpuTemperature, "{value} °C", 14, 14, 452, 30, 24, CpuTone, text: false),
            Arc("GPU ring", WidgetSource.GpuTemperature, "{value} °C", 52, 52, 376, 30, 18, GpuTone, text: false),
            Time("Clock", WidgetSource.Clock, "HH:mm", 140, 92, 200, 48, 36, Ink),
            Label("CPU", 110, 158, 120, 24, 17, CpuTone.From), Label("GPU", 250, 158, 120, 24, 17, GpuTone.From),
            Text("CPU", WidgetSource.CpuTemperature, "{value}", 98, 184, 140, 80, 64, Ink), Text("GPU", WidgetSource.GpuTemperature, "{value}", 242, 184, 140, 80, 64, Ink),
            Text("CPU unit", WidgetSource.Text, "°C", 110, 264, 120, 26, 18, Soft), Text("GPU unit", WidgetSource.Text, "°C", 250, 264, 120, 26, 18, Soft),
            Pill("GPU load", WidgetSource.GpuLoad, 140, 302, 200, 34, 17, LoadTone), Pill("Memory", WidgetSource.MemoryUsedPercent, 155, 344, 170, 34, 17, MemoryTone)
        ],
        "round-duo" =>
        [
            Time("Clock", WidgetSource.Clock, "HH:mm", 130, 34, 220, 66, 54, Ink),
            Time("Date", WidgetSource.Date, "ddd d MMM", 140, 98, 200, 26, 18, Soft),
            Tile("CPU", WidgetSource.CpuTemperature, "{value} °C", 50, 138, 184, 168, 68, CpuTone), Tile("GPU", WidgetSource.GpuTemperature, "{value} °C", 246, 138, 184, 168, 68, GpuTone),
            Pill("CPU load", WidgetSource.CpuLoad, 90, 320, 142, 36, 17, CpuTone), Pill("GPU load", WidgetSource.GpuLoad, 248, 320, 142, 36, 17, GpuTone),
            Pill("Memory", WidgetSource.MemoryUsedPercent, 150, 372, 180, 38, 17, MemoryTone)
        ],
        "round-pulse" =>
        [
            Time("Clock", WidgetSource.Clock, "HH:mm", 150, 30, 180, 60, 50, Ink),
            Area("CPU", WidgetSource.CpuTemperature, "{value} °C", 56, 96, 368, 140, 46, CpuTone), Area("GPU", WidgetSource.GpuTemperature, "{value} °C", 56, 246, 368, 140, 46, GpuTone),
            Pill("Memory", WidgetSource.MemoryUsedPercent, 155, 398, 170, 36, 17, MemoryTone)
        ],
        "round-analog" =>
        [
            new LcdWidget { Name = "Analog clock", Kind = WidgetKind.AnalogClock, Source = WidgetSource.Clock, TextTemplate = "{value}", ValueFormat = "HH:mm:ss", X = 10, Y = 10, Width = 460, Height = 460,
                Foreground = CpuTone.From, GaugeTextColor = Ink, GaugeTrackColor = "3A4A60" },
            Text("CPU", WidgetSource.CpuTemperature, "CPU {value} °C", 160, 112, 160, 30, 21, CpuTone.To), Text("GPU", WidgetSource.GpuTemperature, "GPU {value} °C", 160, 316, 160, 30, 21, GpuTone.From),
            Time("Date", WidgetSource.Date, "ddd d MMM", 170, 346, 140, 26, 17, Soft)
        ],
        _ => null
    };
}
