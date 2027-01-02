using System.Runtime.InteropServices;
using Microsoft.Win32;
using ThermalDesk.Core;

namespace ThermalDesk.App;

/// <summary>Colour roles of the window. LCD pictures and LED colours never use them.</summary>
internal sealed record Palette(bool Light, Color Window, Color Sidebar, Color Card, Color Raised, Color Border, Color Text, Color Muted, Color Accent, Color OnAccent,
    Color AccentSoft, Color Warning, Color Danger, Color Cpu, Color Gpu, Color Grid)
{
    private static Color Rgb(int value) => Color.FromArgb(value >> 16 & 255, value >> 8 & 255, value & 255);
    internal static Palette Dark { get; } = new(false, Rgb(0x0E1219), Rgb(0x090C11), Rgb(0x171D27), Rgb(0x242D3B), Rgb(0x303B4B), Rgb(0xEDF2F8), Rgb(0x9AA8BA),
        Rgb(0x2DD4B0), Rgb(0x080B10), Rgb(0x163E3C), Rgb(0xFFBE5C), Rgb(0xFF7070), Rgb(0x68AAFF), Rgb(0xBD9CFF), Rgb(0x262F3D));
    internal static Palette Bright { get; } = new(true, Rgb(0xF3F5F9), Rgb(0xE7EBF2), Rgb(0xFFFFFF), Rgb(0xEBEFF5), Rgb(0xC9D2DE), Rgb(0x17202C), Rgb(0x50607A),
        Rgb(0x00715D), Rgb(0xFFFFFE), Rgb(0xD5F1EA), Rgb(0x8F5200), Rgb(0xB8232C), Rgb(0x1B5FCC), Rgb(0x7740CF), Rgb(0xE2E7EE));
    // Roles that controls store as BackColor or ForeColor, in a fixed order.
    internal Color[] Stored => [Window, Sidebar, Card, Raised, Border, Text, Muted, Accent, AccentSoft, Warning, Danger, Cpu, Gpu, Grid];
}

/// <summary>Implemented by controls that keep a palette colour in a field.</summary>
internal interface IThemed { void Recolor(Func<Color, Color> map); }

internal static partial class Theme
{
    private static Palette palette = Palette.Dark;
    private static AppAppearance appearance;
    private static bool following;
    public static bool IsLight => palette.Light;
    internal static Palette Current => palette;
    public static Color Window => palette.Window; public static Color Sidebar => palette.Sidebar; public static Color Card => palette.Card; public static Color Raised => palette.Raised;
    public static Color Border => palette.Border; public static Color Text => palette.Text; public static Color Muted => palette.Muted; public static Color Accent => palette.Accent;
    public static Color OnAccent => palette.OnAccent; public static Color AccentSoft => palette.AccentSoft; public static Color Warning => palette.Warning; public static Color Danger => palette.Danger;
    public static Color Cpu => palette.Cpu; public static Color Gpu => palette.Gpu; public static Color Grid => palette.Grid;
    // The glass of a switched-off LCD or a fan is dark in both themes.
    public static readonly Color Glass = Color.FromArgb(10, 14, 21);
    public static Color Blend(Color from, Color to, double amount) => Color.FromArgb((int)(from.R + (to.R - from.R) * amount), (int)(from.G + (to.G - from.G) * amount), (int)(from.B + (to.B - from.B) * amount));

    internal static bool WindowsIsLight()
    {
        try { return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is not int value || value != 0; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return false; }
    }
    /// <summary>Call on the UI thread. Open windows are recoloured in place; nothing is rebuilt.</summary>
    internal static void Apply(AppAppearance choice)
    {
        appearance = choice;
        if (!following) { following = true; SystemEvents.UserPreferenceChanged += OnPreferenceChanged; Application.ApplicationExit += (_, _) => SystemEvents.UserPreferenceChanged -= OnPreferenceChanged; }
        Switch(choice == AppAppearance.Light || choice == AppAppearance.System && WindowsIsLight());
    }
    private static void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (appearance != AppAppearance.System || e.Category != UserPreferenceCategory.General) return;
        var form = Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.IsHandleCreated); if (form is null) return;
        void Follow() { if (appearance == AppAppearance.System) Switch(WindowsIsLight()); }
        try { if (form.InvokeRequired) form.BeginInvoke((Action)Follow); else Follow(); } catch (InvalidOperationException) { } // The window is closing.
    }
    private static void Switch(bool light)
    {
        var before = palette; palette = light ? Palette.Bright : Palette.Dark;
        Application.SetColorMode(light ? SystemColorMode.Classic : SystemColorMode.Dark);
        ToolStripManager.Renderer = new MenuRenderer();
        if (before == palette) return;
        Color[] old = before.Stored, next = palette.Stored;
        Color Map(Color color) { int i = Array.FindIndex(old, c => c.ToArgb() == color.ToArgb()); return i < 0 ? color : next[i]; }
        foreach (Form form in Application.OpenForms.Cast<Form>().ToArray()) Repaint(form, Map);
    }
    /// <summary>Also used for a window that was created but not shown yet.</summary>
    private static void Repaint(Form form, Func<Color, Color> map)
    {
        form.SuspendLayout();
        try { Recolor(form, map); } finally { form.ResumeLayout(true); }
        if (form.IsHandleCreated) TitleBar(form);
        form.Invalidate(true);
    }
    // Parents first: a child that only inherits its colour already reports the
    // new one, so nothing is pinned to it.
    private static void Recolor(Control control, Func<Color, Color> map)
    {
        if (control is not ColorChip)
        {
            var back = map(control.BackColor); if (back != control.BackColor) control.BackColor = back;
            var fore = map(control.ForeColor); if (fore != control.ForeColor) control.ForeColor = fore;
        }
        switch (control)
        {
            case LinkLabel link: link.LinkColor = map(link.LinkColor); link.ActiveLinkColor = map(link.ActiveLinkColor); link.VisitedLinkColor = map(link.VisitedLinkColor); break;
            case DataGridView grid: StyleGrid(grid); break;
            case PropertyGrid properties: StyleProperties(properties); break;
        }
        (control as IThemed)?.Recolor(map); NativeLook(control);
        foreach (Control child in control.Controls) Recolor(child, map);
    }
    internal static void StyleProperties(PropertyGrid p)
    {
        p.BackColor = p.HelpBackColor = p.CommandsBackColor = Window; p.ViewBackColor = Card; p.ForeColor = p.ViewForeColor = p.HelpForeColor = p.CommandsForeColor = Text; p.CategoryForeColor = Accent; p.LineColor = Grid; p.CategorySplitterColor = Grid;
        p.SelectedItemWithFocusBackColor = AccentSoft; p.SelectedItemWithFocusForeColor = Text; p.DisabledItemForeColor = Muted; p.ViewBorderColor = p.HelpBorderColor = p.CommandsBorderColor = Border;
    }
    // Scroll bars and spin buttons are drawn by Windows.
    private static void NativeLook(Control control)
    {
        if (!control.IsHandleCreated || control is Form or Label or ButtonBase) return;
        _ = SetWindowTheme(control.Handle, IsLight ? "Explorer" : "DarkMode_Explorer", null);
    }
    private static void TitleBar(Form form) { int dark = IsLight ? 0 : 1; _ = DwmSetWindowAttribute(form.Handle, 20, ref dark, sizeof(int)); }
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] private static extern int SetWindowTheme(IntPtr window, string? name, string? classes);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    private sealed class MenuColors : ProfessionalColorTable
    {
        public MenuColors() => UseSystemColors = false;
        public override Color ToolStripDropDownBackground => Card; public override Color MenuBorder => Border; public override Color MenuItemBorder => AccentSoft; public override Color MenuItemSelected => AccentSoft;
        public override Color MenuItemSelectedGradientBegin => AccentSoft; public override Color MenuItemSelectedGradientEnd => AccentSoft; public override Color MenuItemPressedGradientBegin => Raised; public override Color MenuItemPressedGradientEnd => Raised;
        public override Color ImageMarginGradientBegin => Card; public override Color ImageMarginGradientMiddle => Card; public override Color ImageMarginGradientEnd => Card;
        public override Color SeparatorDark => Border; public override Color SeparatorLight => Card; public override Color CheckBackground => AccentSoft; public override Color CheckSelectedBackground => AccentSoft; public override Color CheckPressedBackground => AccentSoft;
    }
    private sealed class MenuRenderer() : ToolStripProfessionalRenderer(new MenuColors())
    {
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { e.TextColor = e.Item.Enabled ? Text : Muted; base.OnRenderItemText(e); }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = e.Item?.Enabled == false ? Muted : Text; base.OnRenderArrow(e); }
    }
}
