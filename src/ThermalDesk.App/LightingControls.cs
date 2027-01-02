using System.Drawing.Drawing2D;
using ThermalDesk.Core;

namespace ThermalDesk.App;

internal static class LightArt
{
    internal static string Label(RgbEffect effect) => effect switch
    {
        RgbEffect.Static => "Solid", RgbEffect.Breathing => "Breathing", RgbEffect.Blink => "Blink", RgbEffect.ColorCycle => "Color cycle", RgbEffect.RainbowWave => "Rainbow",
        RgbEffect.Temperature => "Heat color", RgbEffect.PaletteWave => "Color wave", RgbEffect.Gradient => "Gradient", RgbEffect.Comet => "Comet", RgbEffect.HeatRing => "Heat ring", _ => effect.ToString()
    };
    internal static Color Of(LedColor c) => Color.FromArgb(c.Red, c.Green, c.Blue);
    internal static string Hex(Color c) => $"{c.R:X2}{c.G:X2}{c.B:X2}";
    // A fan seen from the front: dark hub and blades, one glowing dot per LED.
    internal static void Fan(Graphics g, RectangleF area, LedColor[]? leds, double strength = 1)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias; float size = Math.Min(area.Width, area.Height); var c = new PointF(area.X + area.Width / 2, area.Y + area.Height / 2);
        using (var body = new SolidBrush(Theme.Glass)) g.FillEllipse(body, c.X - size / 2, c.Y - size / 2, size, size);
        using (var blade = new SolidBrush(Color.FromArgb(34, 42, 54)))
            for (int i = 0; i < 7; i++)
            {
                double a = i * Math.Tau / 7; PointF At(double angle, double r) => new(c.X + (float)(Math.Cos(angle) * r * size), c.Y + (float)(Math.Sin(angle) * r * size));
                g.FillClosedCurve(blade, [At(a, .1), At(a + .28, .2), At(a + .62, .335), At(a + .98, .335), At(a + .72, .2), At(a + .55, .1)]);
            }
        using (var hub = new SolidBrush(Color.FromArgb(48, 58, 73))) g.FillEllipse(hub, c.X - size * .105f, c.Y - size * .105f, size * .21f, size * .21f);
        int count = leds?.Length ?? 12; float ring = size * .425f, dot = Math.Clamp((float)(Math.Tau * ring / count) * .72f, 2.2f, size * .085f);
        for (int i = 0; i < count; i++)
        {
            double a = i * Math.Tau / count - Math.PI / 2; float x = c.X + (float)Math.Cos(a) * ring, y = c.Y + (float)Math.Sin(a) * ring; var led = leds is null ? default : leds[i].Scale(strength); int peak = Math.Max(led.Red, Math.Max(led.Green, led.Blue));
            using (var off = new SolidBrush(Color.FromArgb(30, 37, 48))) g.FillEllipse(off, x - dot / 2, y - dot / 2, dot, dot);
            if (peak == 0) continue;
            // LEDs look brighter than the same RGB value on a screen.
            double lift = Math.Pow(peak / 255d, .6) * 255 / peak; var shown = Color.FromArgb(Lift(led.Red), Lift(led.Green), Lift(led.Blue)); int Lift(byte v) => (int)Math.Min(255, v * lift);
            using (var halo = new SolidBrush(Color.FromArgb(38, shown))) using (var body = new GraphicsPath()) { body.AddEllipse(c.X - size / 2, c.Y - size / 2, size, size); var state = g.Save(); g.SetClip(body, CombineMode.Intersect); g.FillEllipse(halo, x - dot * 1.5f, y - dot * 1.5f, dot * 3, dot * 3); g.FillEllipse(halo, x - dot, y - dot, dot * 2, dot * 2); g.Restore(state); }
            using var core = new SolidBrush(shown); g.FillEllipse(core, x - dot / 2, y - dot / 2, dot, dot);
        }
    }
    // A memory module standing in its slot: the light bar fills it from the bottom up.
    internal static void Stick(Graphics g, RectangleF area, LedColor[]? leds, double strength = 1)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias; float width = Math.Min(area.Width * .62f, area.Height * .3f); var body = new RectangleF(area.X + (area.Width - width) / 2, area.Y, width, area.Height);
        using (var shape = Theme.Round(body, 7)) using (var fill = new SolidBrush(Theme.Glass)) g.FillPath(fill, shape);
        int count = leds?.Length ?? CorsairMemory.LedCount; float step = (body.Height - 12) / count, bar = width * .5f;
        for (int i = 0; i < count; i++)
        {
            var led = leds is null ? default : leds[i].Scale(strength); int peak = Math.Max(led.Red, Math.Max(led.Green, led.Blue)); var at = new RectangleF(body.X + (width - bar) / 2, body.Bottom - 6 - (i + 1) * step, bar, step + .6f);
            double lift = peak == 0 ? 0 : Math.Pow(peak / 255d, .6) * 255 / peak; int Lift(byte v) => (int)Math.Min(255, v * lift); var shown = peak == 0 ? Color.FromArgb(30, 37, 48) : Color.FromArgb(Lift(led.Red), Lift(led.Green), Lift(led.Blue));
            if (peak > 0) { using var halo = new SolidBrush(Color.FromArgb(46, shown)); g.FillRectangle(halo, body.X + 2, at.Y, width - 4, at.Height); }
            using var core = new SolidBrush(shown); g.FillRectangle(core, at);
        }
    }
    internal static void Strip(Graphics g, RectangleF area, LedColor[] leds)
    {
        using var clip = Theme.Round(area, 5); var state = g.Save(); g.SetClip(clip, CombineMode.Intersect); g.SmoothingMode = SmoothingMode.None; float w = area.Width / leds.Length;
        for (int i = 0; i < leds.Length; i++) { using var b = new SolidBrush(Of(leds[i])); g.FillRectangle(b, area.X + i * w, area.Y, w + 1, area.Height); }
        g.Restore(state); g.SmoothingMode = SmoothingMode.AntiAlias; using var edge = new Pen(Color.FromArgb(60, Theme.Muted)); g.DrawPath(edge, clip);
    }
    // Hue and saturation of a colour; brightness has its own slider.
    internal static (double Hue, double Saturation) Tone(Color c) { int max = Math.Max(c.R, Math.Max(c.G, c.B)), min = Math.Min(c.R, Math.Min(c.G, c.B)); return (c.GetHue() / 360d, max == 0 ? 0 : 1 - min / (double)max); }
    internal static Color FromTone(double hue, double saturation)
    {
        double h = (hue % 1 + 1) % 1 * 6; double Channel(double shift) { double k = (shift + h) % 6; return 1 - saturation * Math.Clamp(Math.Min(k, 4 - k), 0, 1); }
        return Color.FromArgb((int)Math.Round(Channel(5) * 255), (int)Math.Round(Channel(3) * 255), (int)Math.Round(Channel(1) * 255));
    }
}

// Something to choose by looking at it. Works with mouse, keyboard and screen readers.
internal abstract class PickTile : Control
{
    private bool selected, hover;
    private protected Color Fill => selected ? Theme.AccentSoft : hover && Enabled ? Theme.Raised : Theme.Card;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] internal bool Selected { get => selected; set { if (selected == value) return; selected = value; AccessibleDescription = value ? "Selected" : ""; Invalidate(); } }
    private protected bool Hover => hover;
    protected PickTile()
    {
        Cursor = Cursors.Hand; TabStop = true; AccessibleRole = AccessibleRole.RadioButton; Font = new Font("Segoe UI", 9f);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
    }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { Focus(); base.OnMouseDown(e); }
    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode is Keys.Space or Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; } }
    internal void ClickForTest() => OnClick(EventArgs.Empty);
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Theme.Behind(this)); Theme.FillRound(e.Graphics, ClientRectangle, 9, Fill, selected || Focused ? Theme.Accent : Theme.Border);
        if (selected) Theme.FillRound(e.Graphics, RectangleF.Inflate(ClientRectangle, -1, -1), 8, Fill, Theme.Accent);
        PaintContent(e.Graphics);
    }
    private protected abstract void PaintContent(Graphics g);
    private protected void Caption(Graphics g, string text, Rectangle area, Color color, TextFormatFlags flags = TextFormatFlags.HorizontalCenter, Font? font = null) =>
        TextRenderer.DrawText(g, text, font ?? Font, area, color, Fill, flags | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
}

internal sealed class LightCard : PickTile
{
    private readonly Font title = new("Segoe UI Semibold", 9.5f); private PortSettings port = new(); private LedColor[]? leds; private bool paused;
    public LightCard() { Dock = DockStyle.Fill; Margin = new Padding(4); }
    internal string State { get; private set; } = "";
    internal LedColor[]? LedsForTest => leds;
    internal void Show(PortSettings value, LedColor[]? frame, bool masterOff, bool inScope)
    {
        string state = !Lighting.IsManaged(value) ? "Not controlled" : masterOff ? "Paused" : !value.Rgb ? "Off" : LightArt.Label(value.RgbEffect); string name = $"{PortCard.DisplayName(value)}, {state}";
        if (ReferenceEquals(port, value) && paused == masterOff && Selected == inScope && State == state && (leds is null ? frame is null : frame is not null && leds.AsSpan().SequenceEqual(frame))) return;
        port = value; leds = frame; paused = masterOff; State = state; Selected = inScope; if (AccessibleName != name) AccessibleName = name; Invalidate();
    }
    private protected override void PaintContent(Graphics g)
    {
        int text = title.Height + Font.Height + 8; var art = new RectangleF(8, 8, Width - 16, Math.Max(20, Height - text - 14)); if (MemoryLight.IsMemory(port)) LightArt.Stick(g, art, leds, paused ? .25 : 1); else LightArt.Fan(g, art, leds, paused ? .25 : 1);
        Caption(g, PortCard.DisplayName(port), new(6, Height - text - 2, Width - 12, title.Height + 2), Theme.Text, font: title);
        Caption(g, State, new(6, Height - Font.Height - 7, Width - 12, Font.Height + 2), State is "Paused" ? Theme.Warning : Theme.Muted);
    }
    protected override void Dispose(bool disposing) { if (disposing) title.Dispose(); base.Dispose(disposing); }
}

internal sealed class EffectTile : PickTile
{
    private LedColor[] leds = new LedColor[16];
    internal RgbEffect Effect { get; }
    internal bool Animated => Selected || Hover;
    public EffectTile(RgbEffect effect) { Effect = effect; Dock = DockStyle.Fill; Margin = new Padding(3); AccessibleName = LightArt.Label(effect) + " effect"; }
    internal void Show(LedColor[] frame) { if (leds.AsSpan().SequenceEqual(frame)) return; leds = frame; Invalidate(); }
    private protected override void PaintContent(Graphics g)
    {
        int line = Font.Height + 4, bar = Math.Clamp(Height - line - 20, 6, 22), top = Math.Max(5, (Height - bar - line - 5) / 2);
        LightArt.Strip(g, new(9, top, Math.Max(8, Width - 19), bar), leds); Caption(g, LightArt.Label(Effect), new(3, top + bar + 5, Width - 6, line), Selected ? Theme.Text : Theme.Muted);
    }
}

internal sealed class SceneTile : PickTile
{
    private readonly Func<LightingScene, LedColor[]> frame;
    internal LightingScene Scene { get; }
    public SceneTile(LightingScene scene, Func<LightingScene, LedColor[]> frame) { Scene = scene; this.frame = frame; Dock = DockStyle.Fill; Margin = new Padding(3); AccessibleName = scene.Name + " scene"; }
    private protected override void PaintContent(Graphics g)
    {
        float size = Math.Min(Height - 12, 34); LightArt.Fan(g, new(7, (Height - size) / 2, size, size), frame(Scene));
        int x = (int)size + 12; TextRenderer.DrawText(g, Scene.Name, Font, new Rectangle(x, 2, Width - x - 4, Height - 4), Selected ? Theme.Text : Theme.Muted, Fill, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
    }
}

// Every LED colour in one field: hue across, paler towards the bottom.
internal sealed class ColorPad : Control
{
    private Bitmap? field; private Color value = Color.White; private bool dragging;
    public event Action<Color>? Changed;
    public ColorPad()
    {
        Dock = DockStyle.Fill; TabStop = true; Cursor = Cursors.Cross; Margin = new Padding(3); AccessibleName = "Color field"; AccessibleRole = AccessibleRole.Slider; AccessibleDescription = "Arrow keys: left and right change the hue, up and down the strength.";
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
    }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] internal Color Value { get => value; set { if (this.value.ToArgb() == value.ToArgb()) return; this.value = value; Invalidate(); } }
    private void Edit(double x, double y) { var next = LightArt.FromTone(Math.Clamp(x, 0, .999), 1 - Math.Clamp(y, 0, 1)); if (next.ToArgb() == value.ToArgb()) return; Value = next; Changed?.Invoke(next); }
    private void Pick(Point p) => Edit((p.X - 1d) / Math.Max(1, Width - 3), (p.Y - 1d) / Math.Max(1, Height - 3));
    internal void PickForTest(double x, double y) => Edit(x, y);
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); if (e.Button != MouseButtons.Left) return; dragging = Capture = true; Pick(e.Location); }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (dragging && e.Button == MouseButtons.Left) Pick(e.Location); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragging = false; }
    protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) dragging = false; }
    protected override bool IsInputKey(Keys key) => (key & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(key);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e); var (hue, strength) = LightArt.Tone(value); double step = e.Shift ? .05 : .01;
        switch (e.KeyCode) { case Keys.Left: hue = (hue - step + 1) % 1; break; case Keys.Right: hue = (hue + step) % 1; break; case Keys.Up: strength += step * 2; break; case Keys.Down: strength -= step * 2; break; default: return; }
        Edit(hue, 1 - strength); e.Handled = true;
    }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; var behind = Theme.Behind(this); g.Clear(behind); if (Width < 8 || Height < 8) return;
        if (field is null || field.Size != Size)
        {
            field?.Dispose(); field = new Bitmap(Width, Height); using var paint = Graphics.FromImage(field); var all = new Rectangle(0, 0, Width, Height);
            using (var hues = new LinearGradientBrush(all, Color.Red, Color.Red, 0f) { InterpolationColors = new ColorBlend(7) { Colors = [Color.Red, Color.Yellow, Color.Lime, Color.Aqua, Color.Blue, Color.Magenta, Color.Red], Positions = [0, 1 / 6f, 2 / 6f, 3 / 6f, 4 / 6f, 5 / 6f, 1] } }) paint.FillRectangle(hues, all);
            using var pale = new LinearGradientBrush(new Rectangle(0, -1, Width, Height + 2), Color.FromArgb(0, 255, 255, 255), Color.White, 90f); paint.FillRectangle(pale, all);
        }
        g.SmoothingMode = SmoothingMode.AntiAlias; using (var shape = Theme.Round(new RectangleF(.5f, .5f, Width - 1.5f, Height - 1.5f), 8)) { using var texture = new TextureBrush(field); g.FillPath(texture, shape); using var edge = new Pen(Focused ? Theme.Accent : Theme.Border, Focused ? 2 : 1); g.DrawPath(edge, shape); }
        if (!Enabled) { using var veil = new SolidBrush(Color.FromArgb(190, behind)); g.FillRectangle(veil, ClientRectangle); return; }
        var (hue, strength) = LightArt.Tone(value); float x = 1 + (float)hue * (Width - 3), y = 1 + (float)(1 - strength) * (Height - 3); x = Math.Clamp(x, 8, Width - 9); y = Math.Clamp(y, 8, Height - 9);
        using var fill = new SolidBrush(value); g.FillEllipse(fill, x - 7, y - 7, 14, 14); using var dark = new Pen(Color.FromArgb(170, 0, 0, 0), 3.5f); g.DrawEllipse(dark, x - 7, y - 7, 14, 14); using var light = new Pen(Color.White, 2); g.DrawEllipse(light, x - 7, y - 7, 14, 14);
    }
    protected override void Dispose(bool disposing) { if (disposing) field?.Dispose(); base.Dispose(disposing); }
}

// A row of round colour samples. Used for quick colours and for the colours of an effect.
internal sealed class ColorRow : Control
{
    private List<Color> colors = []; private int selected = -1, hover = -1, focus;
    private readonly bool selectable;
    public event Action<int>? Picked;
    public ColorRow(string name, bool selectable)
    {
        this.selectable = selectable; AccessibleName = name; AccessibleRole = AccessibleRole.List; Dock = DockStyle.Fill; Margin = new Padding(3, 1, 3, 1); TabStop = true; Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
    }
    internal int SelectedIndex => selected;
    internal IReadOnlyList<Color> Colors => colors;
    internal void Show(IEnumerable<Color> values, int index = -1) { var next = values.ToList(); if (index == selected && next.SequenceEqual(colors)) return; colors = next; selected = index; focus = Math.Clamp(focus, 0, Math.Max(0, colors.Count - 1)); AccessibleDescription = string.Join(", ", colors.Select(c => "#" + LightArt.Hex(c))); Invalidate(); }
    private float Step => colors.Count == 0 ? 1 : Math.Min(32, (Width - 2f) / colors.Count);
    private RectangleF Cell(int i) { float d = Math.Max(8, Math.Min(Step - 6, Height - 6)); return new(1 + i * Step + (Step - d) / 2, (Height - d) / 2, d, d); }
    private int At(Point p) { int i = (int)((p.X - 1) / Step); return p.X >= 1 && i < colors.Count ? i : -1; }
    internal void PickForTest(int index) => Pick(index);
    private void Pick(int i) { if (i < 0 || i >= colors.Count || !Enabled) return; focus = i; if (selectable) selected = i; Invalidate(); Picked?.Invoke(i); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); if (e.Button == MouseButtons.Left) Pick(At(e.Location)); }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int i = At(e.Location); if (i != hover) { hover = i; Invalidate(); } }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }
    protected override bool IsInputKey(Keys key) => key is Keys.Left or Keys.Right || base.IsInputKey(key);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e); if (colors.Count == 0) return;
        if (e.KeyCode is Keys.Left or Keys.Right) { focus = Math.Clamp(focus + (e.KeyCode == Keys.Left ? -1 : 1), 0, colors.Count - 1); if (selectable) Pick(focus); Invalidate(); e.Handled = true; }
        else if (e.KeyCode is Keys.Space or Keys.Enter) { Pick(focus); e.Handled = true; }
    }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; var behind = Theme.Behind(this); g.Clear(behind); g.SmoothingMode = SmoothingMode.AntiAlias;
        for (int i = 0; i < colors.Count; i++)
        {
            var cell = Cell(i); using var fill = new SolidBrush(Enabled ? colors[i] : Theme.Blend(colors[i], behind, .75)); g.FillEllipse(fill, cell);
            bool marked = i == selected || Focused && i == focus; using var edge = new Pen(marked ? Theme.Accent : i == hover && Enabled ? Theme.Text : Theme.Border, marked ? 2 : 1); g.DrawEllipse(edge, marked ? RectangleF.Inflate(cell, 2.5f, 2.5f) : cell);
        }
    }
}
