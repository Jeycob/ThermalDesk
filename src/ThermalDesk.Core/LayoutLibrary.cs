using System.Text.Json;

namespace ThermalDesk.Core;

/// <summary>A layout the user keeps. Width and height are the canvas as the viewer sees it.</summary>
public sealed class SavedLayout
{
    public string Name { get; set; } = "";
    public int Width { get; set; }
    public int Height { get; set; }
    public bool Automatic { get; set; }
    public string BackgroundColor { get; set; } = "0A111D";
    public bool RotateWidgetGroups { get; set; }
    public int WidgetGroupSeconds { get; set; } = 5;
    public List<LcdWidget> Widgets { get; set; } = [];
}

public static class LayoutLibrary
{
    // Named layouts and automatic copies are limited separately, and the total
    // number of widgets keeps the whole profile below its size limit.
    public const int MaximumNamed = 12, MaximumAutomaticPerDisplay = 3, MaximumWidgets = 260;
    private static bool Round(SavedLayout layout) => layout.Width == layout.Height;
    public static IEnumerable<SavedLayout> For(IEnumerable<SavedLayout> layouts, int physicalWidth, int physicalHeight) => layouts.Where(l => Round(l) == (physicalWidth == physicalHeight));

    public static void Validate(IReadOnlyList<SavedLayout> layouts)
    {
        if (layouts.Any(l => l is null) || layouts.Count(l => !l.Automatic) > MaximumNamed || layouts.Count(l => l.Automatic) > MaximumAutomaticPerDisplay * 2)
            throw new ArgumentException($"Keep at most {MaximumNamed} saved layouts.");
        var names = new HashSet<(bool, string)>();
        foreach (var layout in layouts)
        {
            if (string.IsNullOrWhiteSpace(layout.Name) || layout.Name.Length > 40 || layout.Name.Any(char.IsControl)) throw new ArgumentException("Layout names need 1–40 printable characters.");
            if (!names.Add((Round(layout), layout.Name.ToUpperInvariant()))) throw new ArgumentException($"A layout named “{layout.Name}” already exists.");
            if ((layout.Width, layout.Height) is not ((480, 128) or (128, 480) or (480, 480))) throw new ArgumentException($"{layout.Name}: unknown display size.");
            WidgetLayout.Validate(new DisplaySettings { BackgroundColor = layout.BackgroundColor, WidgetGroupSeconds = layout.WidgetGroupSeconds, Widgets = layout.Widgets }, layout.Width, layout.Height);
        }
        if (layouts.Sum(l => l.Widgets.Count) > MaximumWidgets) throw new ArgumentException("The saved layouts are too large together. Delete one first.");
    }

    public static SavedLayout Capture(DisplaySettings display, int physicalWidth, int physicalHeight, string name)
    {
        var (width, height) = WidgetLayout.Canvas(display, physicalWidth, physicalHeight);
        return new() { Name = name.Trim(), Width = width, Height = height, BackgroundColor = display.BackgroundColor, RotateWidgetGroups = display.RotateWidgetGroups, WidgetGroupSeconds = display.WidgetGroupSeconds, Widgets = display.Copy().Widgets };
    }
    /// <summary>Returns a changed copy. Brightness, frame rate and the on/off state stay.</summary>
    public static DisplaySettings Apply(DisplaySettings current, SavedLayout layout, int physicalWidth, int physicalHeight)
    {
        var result = current.Copy();
        if (WidgetLayout.Canvas(result, physicalWidth, physicalHeight) != (layout.Width, layout.Height)) result.Rotation = layout.Height > layout.Width ? 90 : 0;
        result.Content = DisplayContent.Dashboard; result.UseCustomLayout = true;
        result.BackgroundColor = layout.BackgroundColor; result.RotateWidgetGroups = layout.RotateWidgetGroups; result.WidgetGroupSeconds = layout.WidgetGroupSeconds;
        result.Widgets = new DisplaySettings { Widgets = layout.Widgets }.Copy().Widgets;
        WidgetLayout.Validate(result, physicalWidth, physicalHeight); return result;
    }
    private static string Content(string background, IEnumerable<LcdWidget> widgets) => background.TrimStart('#').ToUpperInvariant() + JsonSerializer.Serialize(widgets, Settings.JsonOptions)
        .Split('\n').Where(line => !line.TrimStart().StartsWith("\"Id\":", StringComparison.Ordinal)).Aggregate(new System.Text.StringBuilder(), (text, line) => text.Append(line.Trim())).ToString();
    public static bool SameLook(DisplaySettings display, string background, IEnumerable<LcdWidget> widgets) => Content(display.BackgroundColor, display.Widgets) == Content(background, widgets);

    /// <summary>Called before a layout is replaced. Work that exists nowhere else is kept as "Previous layout".</summary>
    public static List<SavedLayout> KeepBeforeReplacing(IReadOnlyList<SavedLayout> layouts, DisplaySettings display, int physicalWidth, int physicalHeight)
    {
        var result = layouts.ToList();
        if (!display.UseCustomLayout || display.Widgets.Count == 0) return result;
        string current = Content(display.BackgroundColor, display.Widgets);
        if (result.Any(l => Content(l.BackgroundColor, l.Widgets) == current)) return result;
        foreach (var preset in LcdPresets.Available(physicalWidth, physicalHeight))
        { var supplied = LcdPresets.Create(display, preset.Id, physicalWidth, physicalHeight); if (SameLook(display, supplied.BackgroundColor, supplied.Widgets)) return result; }
        bool round = physicalWidth == physicalHeight;
        var older = result.Where(l => l.Automatic && Round(l) == round).ToList();
        while (older.Count >= MaximumAutomaticPerDisplay || older.Count > 0 && result.Sum(l => l.Widgets.Count) + display.Widgets.Count > MaximumWidgets)
        { result.Remove(older[0]); older.RemoveAt(0); }
        int number = 1; string Name() => number == 1 ? "Previous layout" : "Previous layout " + number;
        while (result.Any(l => Round(l) == round && string.Equals(l.Name, Name(), StringComparison.OrdinalIgnoreCase))) number++;
        var kept = Capture(display, physicalWidth, physicalHeight, Name()); kept.Automatic = true; result.Add(kept);
        Validate(result); return result;
    }
}
