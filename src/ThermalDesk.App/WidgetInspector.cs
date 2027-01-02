using ThermalDesk.Core;

namespace ThermalDesk.App;

// The settings people change every day. It edits the same widget as the full
// property list; the designer validates, records undo and redraws.
internal sealed class WidgetInspector : UserControl
{
    private sealed record Choice<T>(T Value, string Label) { public override string ToString() => Label; }
    private static readonly Color[] Quick = new[] { "FFFFFF", "8FA3B8", "202C3D", "22D3EE", "34D399", "A3E635", "FBBF24", "FB923C", "F87171", "F472B6", "A78BFA", "38BDF8" }.Select(FrameRenderer.ParseColor).ToArray();
    private readonly ComboBox source = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, MaxDropDownItems = 18, DropDownWidth = 360, AccessibleName = "What it shows" }, kind = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, MaxDropDownItems = 18, AccessibleName = "Style" };
    private readonly TextBox caption = new() { Dock = DockStyle.Fill, AccessibleName = "Title" }, text = new() { Dock = DockStyle.Fill, AccessibleName = "Text around the value" }, hex = new() { Width = 78, MaxLength = 7, AccessibleName = "Exact color as six hexadecimal digits" };
    private readonly ValueSlider size = new("Text size", 6, 120, v => $"{v:0} px"); private readonly NumericUpDown page = new() { Maximum = 16, Width = 60, AccessibleName = "Page, 0 is always visible" };
    private readonly SegmentedChoice role = new("Which color", "Main", "Second", "Text", "Back"); private readonly ColorPad pad = new(); private readonly ColorRow quick = new("Quick colors", selectable: false); private readonly ThemedButton none = new("None");
    private readonly BufferedTableLayoutPanel rows; private LcdWidget? widget; private bool binding;
    /// <summary>The argument says whether the change is one finished step.</summary>
    public event Action<bool>? Changed;
    public WidgetInspector()
    {
        Dock = DockStyle.Fill; BackColor = Theme.Card; ForeColor = Theme.Text; Padding = new Padding(8, 4, 8, 4); AutoScroll = true; Font = new Font("Segoe UI", 9.5f);
        source.Items.AddRange(new WidgetSourceConverter().GetStandardValues(null!)!.Cast<WidgetSource>().Select(s => (object)new Choice<WidgetSource>(s, WidgetSourceConverter.Label(s))).ToArray()); kind.Items.AddRange(Enum.GetValues<WidgetKind>().Select(k => (object)new Choice<WidgetKind>(k, WidgetKindConverter.Label(k))).ToArray());
        rows = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 9, Margin = new Padding(0) }; rows.ColumnStyles.Add(new(SizeType.Absolute, 62)); rows.ColumnStyles.Add(new(SizeType.Percent, 100)); Controls.Add(rows);
        foreach (float height in new[] { 34f, 34, 34, 34, 52, 34, 40, 0, 32 }) rows.RowStyles.Add(height == 0 ? new(SizeType.Percent, 100) : new(SizeType.Absolute, height)); rows.RowStyles.Add(new(SizeType.Absolute, 38)); rows.RowCount = 10;
        void Row(int row, string label, Control control) { if (label.Length > 0) { rows.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(2, 8, 0, 0) }, 0, row); rows.Controls.Add(control, 1, row); } else { rows.Controls.Add(control, 0, row); rows.SetColumnSpan(control, 2); } }
        Row(0, "Shows", source); Row(1, "Style", kind); Row(2, "Title", caption); Row(3, "Text", text); Row(4, "", size); Row(5, "Page", page); Row(6, "", role); Row(7, "", pad); Row(8, "", quick); quick.Show(Quick); role.Dock = DockStyle.Left; role.Margin = new Padding(0, 3, 0, 3);
        var exact = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0) }; exact.Controls.AddRange([new Label { Text = "#", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(3, 9, 0, 0) }, hex, none]); hex.Margin = new Padding(3, 6, 8, 0); none.MinimumSize = new Size(0, 30); Row(9, "", exact);
        source.SelectedIndexChanged += (_, _) => Edit(p => p.Source = ((Choice<WidgetSource>)source.SelectedItem!).Value); kind.SelectedIndexChanged += (_, _) => Edit(p => p.Kind = ((Choice<WidgetKind>)kind.SelectedItem!).Value); page.ValueChanged += (_, _) => Edit(p => p.Group = (int)page.Value);
        caption.TextChanged += (_, _) => Edit(p => p.Caption = caption.Text, false); text.TextChanged += (_, _) => Edit(p => p.Text = text.Text, false); size.Changed += v => Edit(p => p.FontSize = (float)v, false);
        role.Picked += _ => Bind(); pad.Changed += c => Tint(c, false); quick.Picked += i => Tint(Quick[i], true); none.Click += (_, _) => Tint(Color.Transparent, true);
        hex.TextChanged += (_, _) => { if (!binding && hex.Text.Trim().TrimStart('#') is { Length: 6 } value && WidgetLayout.IsColor(value)) Tint(FrameRenderer.ParseColor(value), true); };
        Theme.StyleInputs(this); Bind();
    }
    internal void Show(LcdWidget? value) { widget = value; Bind(); }
    private void Edit(Action<WidgetProperties> change, bool finished = true) { if (binding || widget is null) return; change(new(widget)); Changed?.Invoke(finished); }
    private void Tint(Color color, bool finished) => Edit(p => { switch (role.SelectedIndex) { case 1: p.SecondColor = color; break; case 2: p.TextColor = color; break; case 3: p.Background = color; break; default: if (color.A > 0) p.Foreground = color; break; } }, finished);
    private static void Put(TextBox box, string value) { if (box.Text != value) box.Text = value; }
    private void Bind()
    {
        if (binding) return; binding = true;
        try
        {
            rows.Enabled = widget is not null; if (widget is not { } w) return;
            bool online = w.Kind == WidgetKind.OnlineImage, clock = w.Kind == WidgetKind.AnalogClock, modern = w.Kind >= WidgetKind.ArcGauge;
            source.SelectedItem = source.Items.Cast<Choice<WidgetSource>>().FirstOrDefault(c => c.Value == w.Source); kind.SelectedItem = kind.Items.Cast<Choice<WidgetKind>>().Single(c => c.Value == w.Kind);
            Put(caption, w.Caption); Put(text, w.TextTemplate); size.SetValue(w.FontSize); page.Value = w.Group; source.Enabled = !online && !clock; caption.Enabled = WidgetLayout.UsesCaption(w.Kind); text.Enabled = size.Enabled = !online && !clock;
            string value = role.SelectedIndex switch { 1 => w.SecondColor, 2 => w.GaugeTextColor, 3 => w.Background, _ => w.Foreground }; bool usable = !online && role.SelectedIndex switch { 1 => modern && !clock, 2 => modern || WidgetLayout.IsGauge(w.Kind), _ => true } || role.SelectedIndex == 3;
            pad.Enabled = quick.Enabled = hex.Enabled = usable; none.Enabled = usable && role.SelectedIndex != 0 && value.Length > 0; pad.Value = value.Length == 0 ? Color.White : FrameRenderer.ParseColor(value); if (!hex.Focused || value.Length > 0) Put(hex, value.TrimStart('#').ToUpperInvariant());
        }
        finally { binding = false; }
    }
    internal void SourceForTest(WidgetSource value) => source.SelectedItem = source.Items.Cast<Choice<WidgetSource>>().Single(c => c.Value == value); internal void KindForTest(WidgetKind value) => kind.SelectedItem = kind.Items.Cast<Choice<WidgetKind>>().Single(c => c.Value == value);
    internal void ColorForTest(int which, int swatch) { role.PickForTest(which); quick.PickForTest(swatch); } internal void CaptionForTest(string value) => caption.Text = value;
}

internal static class WidgetSamples
{
    /// <summary>A small picture of one widget, drawn by the real renderer.</summary>
    internal static Bitmap Draw(FrameRenderer renderer, LcdWidget widget, Telemetry telemetry, Size size)
    {
        widget.X = widget.Y = 4; using var full = renderer.Render(telemetry, new DisplaySettings { UseCustomLayout = true, BackgroundColor = "0B111B", Widgets = [widget] }, 480, 480);
        var result = new Bitmap(size.Width, size.Height); using var g = Graphics.FromImage(result); g.Clear(FrameRenderer.ParseColor("0B111B")); g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        float scale = Math.Min((size.Width - 4f) / widget.Width, (size.Height - 4f) / widget.Height), w = widget.Width * scale, h = widget.Height * scale; g.DrawImage(full, new RectangleF((size.Width - w) / 2, (size.Height - h) / 2, w, h), new RectangleF(4, 4, widget.Width, widget.Height), GraphicsUnit.Pixel); return result;
    }
}
