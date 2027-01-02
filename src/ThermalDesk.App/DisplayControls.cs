using System.Drawing.Drawing2D;
using ThermalDesk.Core;

namespace ThermalDesk.App;

internal static class DisplayArt
{
    /// <summary>Draws a finished picture the way the device shows it, round or rectangular, in a dark bezel.</summary>
    internal static RectangleF Screen(Graphics g, Image? picture, Size canvas, RectangleF area, float bezel)
    {
        float scale = Math.Max(.01f, Math.Min((area.Width - bezel * 2) / canvas.Width, (area.Height - bezel * 2) / canvas.Height)); float w = canvas.Width * scale, h = canvas.Height * scale;
        var screen = new RectangleF(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h); bool round = canvas.Width == canvas.Height; var frame = RectangleF.Inflate(screen, bezel, bezel);
        g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        using (var body = new SolidBrush(Color.FromArgb(28, 33, 42))) { if (round) g.FillEllipse(body, frame); else { using var box = Theme.Round(frame, bezel + 4); g.FillPath(body, box); } }
        using var shape = round ? new GraphicsPath() : Theme.Round(screen, Math.Max(2, bezel * .8f)); if (round) shape.AddEllipse(screen);
        if (picture is null) { using var glass = new SolidBrush(Theme.Glass); g.FillPath(glass, shape); return screen; }
        // A textured fill keeps the curved edge smooth; a clip region would not.
        using var texture = new TextureBrush(picture, WrapMode.Clamp); texture.TranslateTransform(screen.X, screen.Y); texture.ScaleTransform(screen.Width / picture.Width, screen.Height / picture.Height); g.FillPath(texture, shape);
        return screen;
    }
}

/// <summary>The round LCD on the overview, without the corners the device does not have.</summary>
internal sealed class RoundPicture : PictureBox
{
    protected override void OnPaint(PaintEventArgs e) { e.Graphics.Clear(Theme.Behind(this)); DisplayArt.Screen(e.Graphics, Image, new(480, 480), RectangleF.Inflate(ClientRectangle, -2, -2), 9); }
}

// The display as it looks right now. Clicking a part opens the designer there.
internal sealed class DisplayPreview : Control
{
    private readonly ToolTip tips = new() { InitialDelay = 250 }; private readonly FrameRenderer renderer = new();
    private Bitmap? picture; private DisplaySettings shown = new(); private Size canvas = new(480, 128); private RectangleF screen; private LcdWidget? hover; private string problem = "";
    private DateTimeOffset moment = DateTimeOffset.Now;
    public event Action<string?>? WidgetClicked; public event Action? Rendered;
    public DisplayPreview()
    {
        Dock = DockStyle.Fill; Margin = new Padding(0); TabStop = true; Cursor = Cursors.Hand; AccessibleRole = AccessibleRole.Graphic; AccessibleName = "Display preview"; AccessibleDescription = "Shows the current picture. Press Enter to edit its widgets.";
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
    }
    internal Bitmap? Picture => picture; internal Size CanvasSize => canvas; internal string Problem => problem;
    internal void Show(DisplaySettings settings, int width, int height, Telemetry telemetry)
    {
        // The viewer looks at the mounted display, so the picture stays upright.
        var upright = settings.Copy(); var size = WidgetLayout.Canvas(settings, width, height); upright.Rotation = 0; shown = upright; canvas = new(size.Width, size.Height); moment = telemetry.PresentationTime;
        try { var next = renderer.Render(telemetry, upright, size.Width, size.Height); picture?.Dispose(); picture = next; problem = ""; }
        catch (Exception error) when (error is IOException or ArgumentException or OutOfMemoryException or UnauthorizedAccessException or System.Runtime.InteropServices.ExternalException or System.ComponentModel.Win32Exception)
        {
            picture?.Dispose(); picture = null;
            problem = settings.Content == DisplayContent.Image ? settings.MediaPath.Trim().Length == 0 ? "Choose a picture or GIF." : "This picture cannot be shown.\nUse a JPG, PNG, GIF or BMP up to 25 MiB." : error.Message;
        }
        Invalidate(); Rendered?.Invoke();
    }
    private LcdWidget? At(Point p)
    {
        if (!shown.UseCustomLayout || screen.Width < 1 || shown.Content != DisplayContent.Dashboard && !shown.Overlay) return null; float x = (p.X - screen.X) * canvas.Width / screen.Width, y = (p.Y - screen.Y) * canvas.Height / screen.Height;
        return WidgetRotation.Visible(shown, moment).Where(w => x >= w.X && y >= w.Y && x < w.X + w.Width && y < w.Y + w.Height).OrderBy(w => w.Width * w.Height).FirstOrDefault();
    }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); var hit = At(e.Location); if (hit?.Id == hover?.Id) return; hover = hit; tips.SetToolTip(this, hit is null ? "" : hit.Name + " · click to edit"); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (hover is null) return; hover = null; Invalidate(); }
    protected override void OnMouseClick(MouseEventArgs e) { base.OnMouseClick(e); Focus(); if (e.Button == MouseButtons.Left) WidgetClicked?.Invoke(At(e.Location)?.Id); }
    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode is Keys.Enter or Keys.Space) { WidgetClicked?.Invoke(null); e.Handled = true; } }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    internal string? WidgetAtForTest(double x, double y) => At(new Point((int)(screen.X + x * screen.Width), (int)(screen.Y + y * screen.Height)))?.Id;
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(Theme.Behind(this)); screen = DisplayArt.Screen(g, picture, canvas, RectangleF.Inflate(ClientRectangle, -3, -3), 9);
        if (problem.Length > 0) TextRenderer.DrawText(g, problem, Font, Rectangle.Inflate(Rectangle.Round(screen), -6, -6), Color.FromArgb(200, 210, 222), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        if (hover is { } w) { float k = screen.Width / canvas.Width; using var box = Theme.Round(new RectangleF(screen.X + w.X * k, screen.Y + w.Y * k, w.Width * k, w.Height * k), 5); using var pen = new Pen(Color.White, 2); g.DrawPath(pen, box); }
        if (Focused) { using var pen = new Pen(Theme.Accent, 2); using var edge = Theme.Round(RectangleF.Inflate(ClientRectangle, -1, -1), 8); g.DrawPath(pen, edge); }
    }
    protected override void Dispose(bool disposing) { if (disposing) { picture?.Dispose(); renderer.Dispose(); tips.Dispose(); } base.Dispose(disposing); }
}

// One of the two displays: what it shows, and whether it is connected.
internal sealed class DisplayTab : PickTile
{
    private readonly Font title = new("Segoe UI Semibold", 10.5f); private readonly string name; private readonly DisplayEditor editor;
    public DisplayTab(string name, DisplayEditor editor) { this.name = name; this.editor = editor; Dock = DockStyle.Fill; Margin = new Padding(4, 2, 4, 6); AccessibleName = name; editor.PreviewForTest.Rendered += Invalidate; }
    private protected override void PaintContent(Graphics g)
    {
        int art = 92; DisplayArt.Screen(g, editor.PreviewForTest.Picture, editor.PreviewForTest.CanvasSize, new(8, 5, art, Height - 11), 2); var (state, good) = editor.Connection; bool on = editor.IsOn;
        Caption(g, name, new(art + 18, Height / 2 - title.Height - 1, Width - art - 26, title.Height + 2), Theme.Text, TextFormatFlags.Left, title);
        Caption(g, on ? state : "Off · not controlled", new(art + 18, Height / 2 + 2, Width - art - 26, Font.Height + 3), on && good ? Theme.Accent : Theme.Muted, TextFormatFlags.Left);
    }
    protected override void Dispose(bool disposing) { if (disposing) title.Dispose(); base.Dispose(disposing); }
}

internal sealed class LayoutTile : PickTile
{
    private readonly Bitmap picture; private readonly Size canvas; private bool overClose;
    internal LcdPreset? Preset { get; } internal SavedLayout? Saved { get; } internal string Title { get; }
    public event Action? DeleteRequested;
    public LayoutTile(string title, Bitmap picture, Size canvas, LcdPreset? preset, SavedLayout? saved)
    {
        Title = title; this.picture = picture; this.canvas = canvas; Preset = preset; Saved = saved; AccessibleName = title + " layout"; Margin = new Padding(4);
        Size = canvas.Width > canvas.Height ? new(264, 97) : canvas.Width < canvas.Height ? new(96, 224) : new(126, 146);
    }
    private Rectangle Close => new(Width - 26, 4, 22, 22);
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); bool over = Saved is not null && Close.Contains(e.Location); if (over != overClose) { overClose = over; Invalidate(); } }
    protected override void OnMouseLeave(EventArgs e) { overClose = false; base.OnMouseLeave(e); }
    protected override void OnClick(EventArgs e) { if (overClose) DeleteRequested?.Invoke(); else base.OnClick(e); }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Delete && Saved is not null) { DeleteRequested?.Invoke(); e.Handled = true; return; } base.OnKeyDown(e); }
    private protected override void PaintContent(Graphics g)
    {
        int text = Font.Height + 6; DisplayArt.Screen(g, picture, canvas, new(5, 5, Width - 10, Height - text - 8), 2); Caption(g, Title, new(4, Height - text - 1, Width - 8, text), Selected ? Theme.Text : Theme.Muted);
        if (Saved is null || !Hover && !Focused) return;
        Theme.FillRound(g, Close, 6, overClose ? Theme.Danger : Theme.Raised, Theme.Border); TextRenderer.DrawText(g, "✕", Font, Close, overClose ? Theme.OnAccent : Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
    protected override void Dispose(bool disposing) { if (disposing) picture.Dispose(); base.Dispose(disposing); }
}

/// <summary>The layouts the user keeps, shared by both displays.</summary>
internal sealed class LayoutShelf
{
    private List<SavedLayout> items = [];
    public event Action? Changed;
    internal IReadOnlyList<SavedLayout> Items => items;
    internal void Load(IEnumerable<SavedLayout> values) { items = values.ToList(); Changed?.Invoke(); }
    internal void Replace(List<SavedLayout> values) { LayoutLibrary.Validate(values); items = values; Changed?.Invoke(); }
}

internal sealed class NameDialog : Form
{
    private readonly TextBox input = new() { Dock = DockStyle.Top, MaxLength = 40, AccessibleName = "Layout name" };
    internal string Value => input.Text.Trim();
    public NameDialog(string title, string suggestion)
    {
        Text = title; Font = new Font("Segoe UI", 10); BackColor = Theme.Window; ForeColor = Theme.Text; ClientSize = new Size(360, 124); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent; Padding = new Padding(16);
        var save = new ThemedButton("Save", ButtonLook.Primary) { DialogResult = DialogResult.OK }; var cancel = new ThemedButton("Cancel") { DialogResult = DialogResult.Cancel };
        var row = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 42, FlowDirection = FlowDirection.RightToLeft, WrapContents = false }; row.Controls.AddRange([save, cancel]);
        input.Text = suggestion; input.TextChanged += (_, _) => save.Enabled = Value.Length > 0; Controls.Add(input); Controls.Add(new Label { Text = "Name", Dock = DockStyle.Top, Height = 24, ForeColor = Theme.Muted }); Controls.Add(row); AcceptButton = save; CancelButton = cancel; Theme.StyleInputs(this);
    }
}
