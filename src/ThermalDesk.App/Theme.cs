using System.Drawing.Drawing2D;

namespace ThermalDesk.App;

// One palette for the whole application. Text/background pairs keep at least
// 4.5:1 contrast; orange and red are reserved for states that need attention.
internal static class Theme
{
    public static readonly Color Window = Color.FromArgb(14, 18, 25), Sidebar = Color.FromArgb(9, 12, 17), Card = Color.FromArgb(23, 29, 39),
        Raised = Color.FromArgb(36, 45, 59), Border = Color.FromArgb(48, 59, 75), Text = Color.FromArgb(237, 242, 248), Muted = Color.FromArgb(154, 168, 186),
        Accent = Color.FromArgb(45, 212, 176), AccentSoft = Color.FromArgb(22, 62, 60), Warning = Color.FromArgb(255, 190, 92), Danger = Color.FromArgb(255, 112, 112),
        Cpu = Color.FromArgb(104, 170, 255), Gpu = Color.FromArgb(189, 156, 255);

    public static GraphicsPath Round(RectangleF bounds, float radius)
    {
        float d = Math.Max(1, Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height)));
        var path = new GraphicsPath();
        path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90); path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90); path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure(); return path;
    }
    public static void FillRound(Graphics g, RectangleF bounds, float radius, Color fill, Color? border = null)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        bounds = new(bounds.X + .5f, bounds.Y + .5f, Math.Max(1, bounds.Width - 1), Math.Max(1, bounds.Height - 1));
        using var path = Round(bounds, radius); using var brush = new SolidBrush(fill); g.FillPath(brush, path);
        if (border is { } color) { using var pen = new Pen(color); g.DrawPath(pen, path); }
    }
    // Native inputs keep their behavior; only colors and flat borders change.
    public static void StyleInputs(Control parent)
    {
        foreach (Control c in parent.Controls)
        {
            if (c is TextBox { ReadOnly: true } reading) { reading.BackColor = Card; reading.ForeColor = Text; }
            else if (c is TextBox or ComboBox or NumericUpDown) { c.BackColor = Raised; c.ForeColor = Text; if (c is ComboBox combo) StyleCombo(combo); }
            else if (c is Label && c.ForeColor == SystemColors.ControlText) c.ForeColor = Text;
            if (c is not NumericUpDown) StyleInputs(c);
        }
    }
    // The native dark theme leaves some lists white, so draw the items here.
    private static void StyleCombo(ComboBox combo)
    {
        combo.FlatStyle = FlatStyle.Flat; if (combo.DropDownStyle != ComboBoxStyle.DropDownList || combo.DrawMode != DrawMode.Normal) return;
        combo.DrawMode = DrawMode.OwnerDrawFixed; combo.ItemHeight = Math.Max(combo.ItemHeight, combo.Font.Height + 2);
        combo.DrawItem += (_, e) =>
        {
            bool closed = (e.State & DrawItemState.ComboBoxEdit) != 0, marked = !closed && (e.State & DrawItemState.Selected) != 0; var fill = marked ? AccentSoft : Raised;
            using var brush = new SolidBrush(fill); e.Graphics.FillRectangle(brush, e.Bounds);
            if (e.Index >= 0) TextRenderer.DrawText(e.Graphics, combo.GetItemText(combo.Items[e.Index]), combo.Font, e.Bounds, combo.Enabled ? Text : Muted, fill, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
        var frame = new ComboFrame(combo); if (combo.IsHandleCreated) frame.AssignHandle(combo.Handle);
        combo.HandleCreated += (_, _) => frame.AssignHandle(combo.Handle); combo.EnabledChanged += (_, _) => combo.Invalidate();
    }
    // Paints over the native light border and arrow once Windows has drawn them.
    private sealed class ComboFrame(ComboBox combo) : NativeWindow
    {
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x000F) { using var g = Graphics.FromHwnd(combo.Handle); Draw(g); }
            else if (m.Msg is 0x0317 or 0x0318 && m.WParam != IntPtr.Zero) { using var g = Graphics.FromHdc(m.WParam); Draw(g); }
        }
        private void Draw(Graphics g)
        {
            int width = combo.Width, height = combo.Height, arrow = SystemInformation.VerticalScrollBarWidth + 1; using var fill = new SolidBrush(Raised); using var inner = new Pen(Raised); using var outer = new Pen(Border);
            g.FillRectangle(fill, width - arrow - 1, 1, arrow, height - 2); g.DrawRectangle(inner, 1, 1, width - 3, height - 3); g.DrawRectangle(outer, 0, 0, width - 1, height - 1);
            g.SmoothingMode = SmoothingMode.AntiAlias; float x = width - 1 - arrow / 2f, y = height / 2f; using var line = new Pen(combo.Enabled ? Text : Muted, 1.6f); g.DrawLines(line, [new PointF(x - 4, y - 2), new(x, y + 2), new(x + 4, y - 2)]);
        }
    }
    public static void StyleGrid(DataGridView grid)
    {
        grid.EnableHeadersVisualStyles = false; grid.BorderStyle = BorderStyle.None; grid.BackgroundColor = Card; grid.GridColor = Border; grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal; grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        grid.DefaultCellStyle.BackColor = Card; grid.DefaultCellStyle.ForeColor = Text; grid.DefaultCellStyle.SelectionBackColor = AccentSoft; grid.DefaultCellStyle.SelectionForeColor = Text;
        grid.ColumnHeadersDefaultCellStyle.BackColor = grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Window; grid.ColumnHeadersDefaultCellStyle.ForeColor = grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Muted;
    }
    public static Color Behind(Control c) => c.Parent?.BackColor ?? Window;
}

// A titled, rounded surface. Derives from GroupBox so child layout, padding and
// accessibility names stay native; only the etched frame is replaced.
internal class CardBox : GroupBox
{
    private readonly Font titleFont = new("Segoe UI Semibold", 10.5f);
    public CardBox() { DoubleBuffered = true; BackColor = Theme.Card; ForeColor = Theme.Text; Dock = DockStyle.Fill; Margin = new Padding(6); Padding = new Padding(14, 8, 14, 12); }
    public override Rectangle DisplayRectangle
    {
        get
        {
            int top = Padding.Top + (Text.Length > 0 ? titleFont.Height + 8 : 0);
            return new(Padding.Left, top, Math.Max(0, ClientSize.Width - Padding.Horizontal), Math.Max(0, ClientSize.Height - top - Padding.Bottom));
        }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Theme.Behind(this));
        Theme.FillRound(e.Graphics, ClientRectangle, 10, BackColor, Theme.Border);
        if (Text.Length > 0) TextRenderer.DrawText(e.Graphics, Text, titleFont, new Rectangle(Padding.Left, Padding.Top, Math.Max(1, Width - Padding.Horizontal), titleFont.Height + 4), Theme.Text, BackColor, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
    protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }
    protected override void Dispose(bool disposing) { if (disposing) titleFont.Dispose(); base.Dispose(disposing); }
}

// Windows paints disabled text almost black; these two stay readable.
internal sealed class HintLabel : Label
{
    protected override void OnPaint(PaintEventArgs e) => TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Theme.Muted, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
}
internal sealed class ColorChip : Button
{
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor); using var pen = new Pen(FlatAppearance.BorderColor, FlatAppearance.BorderSize) { Alignment = PenAlignment.Inset };
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1); TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -4, -4), ForeColor, BackColor);
    }
}

internal enum ButtonLook { Normal, Primary, Navigation, Quiet }

internal sealed class ThemedButton : Button
{
    private readonly ButtonLook look;
    private bool hover, pressed;
    internal bool Selected;
    public ThemedButton(string text, ButtonLook look = ButtonLook.Normal)
    {
        this.look = look; Text = text; AutoSize = look != ButtonLook.Navigation; Cursor = Cursors.Hand; FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
        Margin = new Padding(3); MinimumSize = new Size(0, 34); Padding = new Padding(8, 2, 8, 2); ForeColor = Theme.Text; BackColor = Theme.Raised;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }
    internal void SetSelected(bool value) { if (Selected == value) return; Selected = value; Invalidate(); }
    public override Size GetPreferredSize(Size proposed)
    {
        var size = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPrefix);
        return new(size.Width + Padding.Horizontal + 10, Math.Max(MinimumSize.Height, size.Height + Padding.Vertical + 8));
    }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = pressed = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); pressed = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); pressed = false; Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; var behind = Theme.Behind(this); g.Clear(behind);
        Color fill = look switch { ButtonLook.Primary => Theme.Accent, ButtonLook.Navigation => Selected ? Theme.AccentSoft : behind, ButtonLook.Quiet => behind, _ => Theme.Raised };
        Color text = look switch { ButtonLook.Primary => Theme.Sidebar, ButtonLook.Navigation => Selected ? Theme.Text : Theme.Muted, _ => Theme.Text };
        if (!Enabled) { fill = look == ButtonLook.Primary ? Theme.AccentSoft : fill; text = look == ButtonLook.Primary ? Theme.Accent : Theme.Muted; }
        else if (pressed) fill = ControlPaint.Dark(fill, .02f);
        else if (hover && !(look == ButtonLook.Navigation && Selected)) fill = look is ButtonLook.Navigation or ButtonLook.Quiet ? Theme.Raised : ControlPaint.Light(fill, .12f);
        Theme.FillRound(g, ClientRectangle, 7, fill, look == ButtonLook.Normal ? Theme.Border : null);
        if (look == ButtonLook.Navigation && Selected) Theme.FillRound(g, new RectangleF(0, 8, 4, Height - 16), 2, Theme.Accent);
        var area = look == ButtonLook.Navigation ? new Rectangle(18, 0, Width - 22, Height) : ClientRectangle;
        TextRenderer.DrawText(g, Text, Font, area, text, fill, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | (look == ButtonLook.Navigation ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter));
        if (Focused && ShowFocusCues) { g.SmoothingMode = SmoothingMode.AntiAlias; using var path = Theme.Round(RectangleF.Inflate(ClientRectangle, -2.5f, -2.5f), 6); using var pen = new Pen(look == ButtonLook.Primary ? Theme.Sidebar : Theme.Accent, 1.5f); g.DrawPath(pen, path); }
    }
}

// A switch is still a CheckBox for keyboard, screen readers and change events.
internal sealed class ToggleSwitch : CheckBox
{
    public ToggleSwitch()
    {
        AutoSize = true; Cursor = Cursors.Hand; Margin = new Padding(3, 4, 12, 4);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }
    public override Size GetPreferredSize(Size proposed)
    { var size = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPrefix); return new(size.Width + 48, Math.Max(26, size.Height + 6)); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; var behind = Theme.Behind(this); g.Clear(behind);
        var track = new RectangleF(1, (Height - 20) / 2f, 36, 20);
        Theme.FillRound(g, track, 10, !Enabled ? Theme.Raised : Checked ? Theme.Accent : Theme.Raised, Checked ? Theme.Accent : Theme.Muted);
        using var knob = new SolidBrush(Checked ? Theme.Sidebar : Theme.Text); g.FillEllipse(knob, Checked ? track.Right - 17 : track.Left + 3, track.Top + 3, 14, 14);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(44, 0, Math.Max(1, Width - 44), Height), Enabled ? Theme.Text : Theme.Muted, behind, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
        if (Focused && ShowFocusCues) { using var pen = new Pen(Theme.Accent, 1.5f); using var path = Theme.Round(RectangleF.Inflate(track, 0, 2.5f), 12); g.DrawPath(pen, path); }
    }
}

// Two to four mutually exclusive choices, all visible without opening a list.
internal sealed class SegmentedChoice : Control
{
    private readonly string[] options;
    private int selected, hover = -1;
    public event Action<int>? Picked;
    public SegmentedChoice(string name, params string[] options)
    {
        this.options = options; AccessibleName = name; AccessibleRole = AccessibleRole.PageTabList; TabStop = true; Cursor = Cursors.Hand; Height = 34; Margin = new Padding(3);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
        Font = new Font("Segoe UI", 10); Width = options.Sum(o => TextRenderer.MeasureText(o, Font).Width + 26);
    }
    internal int SelectedIndex => selected;
    internal void Select(int index) { if (index == selected) return; selected = index; AccessibleDescription = index >= 0 ? options[index] : "None"; Invalidate(); }
    internal void Pick(int index) { if (!Enabled || index < 0 || index >= options.Length || index == selected) return; Select(index); Picked?.Invoke(index); }
    private RectangleF[] Segments()
    {
        var widths = options.Select(o => TextRenderer.MeasureText(o, Font).Width + 26f).ToArray(); float scale = Width / widths.Sum(), x = 0;
        return widths.Select(w => { var r = new RectangleF(x, 0, w * scale, Height); x += w * scale; return r; }).ToArray();
    }
    private int At(Point point) => Array.FindIndex(Segments(), r => r.Contains(point));
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); if (e.Button == MouseButtons.Left) Pick(At(e.Location)); }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int next = At(e.Location); if (next != hover) { hover = next; Invalidate(); } }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    protected override bool IsInputKey(Keys key) => key is Keys.Left or Keys.Right || base.IsInputKey(key);
    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode is Keys.Left or Keys.Right) { Pick(selected + (e.KeyCode == Keys.Left ? -1 : 1)); e.Handled = true; } }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(Theme.Behind(this)); Theme.FillRound(g, ClientRectangle, 7, Theme.Window, Focused ? Theme.Accent : Theme.Border);
        var areas = Segments();
        for (int i = 0; i < options.Length; i++)
        {
            bool on = i == selected; Color fill = on ? Enabled ? Theme.Accent : Theme.Raised : i == hover && Enabled ? Theme.Raised : Theme.Window;
            if (on || i == hover && Enabled) Theme.FillRound(g, RectangleF.Inflate(areas[i], -3, -3), 5, fill);
            TextRenderer.DrawText(g, options[i], Font, Rectangle.Round(areas[i]), on && Enabled ? Theme.Sidebar : Enabled ? Theme.Text : Theme.Muted, fill, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }
}

// Label, live value and track in one control: drag, wheel or arrow keys.
internal sealed class ValueSlider : Control
{
    private readonly double minimum, maximum; private readonly Func<double, string> format; private readonly Color color;
    private double value; private bool dragging;
    public event Action<double>? Changed;
    public ValueSlider(string name, double minimum, double maximum, Func<double, string> format, Color? color = null)
    {
        Text = AccessibleName = name; this.minimum = minimum; this.maximum = maximum; this.format = format; this.color = color ?? Theme.Accent; value = minimum;
        AccessibleRole = AccessibleRole.Slider; TabStop = true; Height = 46; Dock = DockStyle.Fill; Margin = new Padding(8, 3, 8, 3); Font = new Font("Segoe UI", 9.5f);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
    }
    internal double Value => value;
    internal void SetValue(double next) { next = Math.Clamp(Math.Round(next), minimum, maximum); if (next == value) return; value = next; AccessibleDescription = format(value); Invalidate(); }
    internal void Edit(double next) { double before = value; SetValue(next); if (value != before) Changed?.Invoke(value); }
    private RectangleF Track => new(7, Height - 14, Math.Max(1, Width - 14), 4);
    private void Drag(int x) => Edit(minimum + (x - Track.Left) / Track.Width * (maximum - minimum));
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); if (e.Button != MouseButtons.Left) return; dragging = true; Capture = true; if (e.Y > Height / 2) Drag(e.X); }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (dragging && e.Button == MouseButtons.Left) Drag(e.X); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragging = false; }
    protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) dragging = false; }
    // Only a focused slider reacts to the wheel, so scrolling past cannot change cooling.
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); if (Focused) Edit(value + Math.Sign(e.Delta)); }
    protected override bool IsInputKey(Keys key) => key is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(key);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e); int step = e.KeyCode switch { Keys.Right or Keys.Up => 1, Keys.Left or Keys.Down => -1, Keys.PageUp => 5, Keys.PageDown => -5, _ => 0 };
        if (step != 0) { Edit(value + step); e.Handled = true; }
    }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; var behind = Theme.Behind(this); g.Clear(behind); var t = Track; float at = t.Left + (float)((value - minimum) / (maximum - minimum)) * t.Width;
        string shown = format(value); int width = TextRenderer.MeasureText(shown, Font).Width; var line = new Rectangle(0, 2, Width, Font.Height + 4);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(2, 2, Math.Max(1, Width - width - 6), line.Height), Theme.Muted, behind, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, shown, Font, line, Enabled ? Theme.Text : Theme.Muted, behind, TextFormatFlags.Right | TextFormatFlags.NoPrefix);
        Theme.FillRound(g, t, 2, Theme.Border); if (at > t.Left + 2) Theme.FillRound(g, new RectangleF(t.Left, t.Top, at - t.Left, t.Height), 2, Enabled ? color : Theme.Muted);
        using var knob = new SolidBrush(Enabled ? Theme.Text : Theme.Muted); g.FillEllipse(knob, at - 7, t.Top - 5, 14, 14);
        if (Focused) { using var pen = new Pen(color, 2); g.DrawEllipse(pen, at - 7, t.Top - 5, 14, 14); }
    }
}

// Text stays "CAPTION\nvalue · detail", so refresh code, tests and screen
// readers keep working; painting only gives each part its own size.
internal sealed class MetricLabel : Label
{
    private readonly Font caption = new("Segoe UI Semibold", 9f), big = new("Segoe UI Semibold", 20f), small = new("Segoe UI", 10f);
    private readonly Color color;
    public MetricLabel(Color color) { this.color = color; Dock = DockStyle.Fill; AutoSize = false; SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor); var lines = Text.Split('\n', 2); var parts = (lines.Length > 1 ? lines[1] : "").Split('·', 2, StringSplitOptions.TrimEntries);
        const TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        using (var dot = new SolidBrush(color)) { g.SmoothingMode = SmoothingMode.AntiAlias; g.FillEllipse(dot, 4, caption.Height / 2f - 3, 8, 8); }
        TextRenderer.DrawText(g, lines[0], caption, new Rectangle(16, 0, Width - 16, caption.Height + 2), Theme.Muted, BackColor, flags);
        bool message = !parts[0].Any(char.IsDigit);
        TextRenderer.DrawText(g, parts[0], message ? small : big, new Rectangle(0, caption.Height + 3, Width, big.Height), message ? Theme.Muted : ForeColor, BackColor, flags);
        if (parts.Length > 1) TextRenderer.DrawText(g, parts[1], small, new Rectangle(2, caption.Height + big.Height + 3, Width - 2, small.Height + 2), Theme.Muted, BackColor, flags);
    }
    protected override void Dispose(bool disposing) { if (disposing) { caption.Dispose(); big.Dispose(); small.Dispose(); } base.Dispose(disposing); }
}

// Pages are switched from the side bar; the native header strip and its border
// are removed by reporting the whole client area as the page rectangle.
internal sealed class PageHost : TabControl
{
    public PageHost() { DoubleBuffered = true; Appearance = TabAppearance.FlatButtons; SizeMode = TabSizeMode.Fixed; ItemSize = new Size(1, 1); TabStop = false; }
    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x1328) { message.Result = 1; return; } // TCM_ADJUSTRECT
        base.WndProc(ref message);
    }
}
