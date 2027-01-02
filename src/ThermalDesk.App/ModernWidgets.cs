using System.Drawing.Drawing2D;
using ThermalDesk.Core;

namespace ThermalDesk.App;

// Styles added in 0.5. They draw their own anti-aliased background, so the
// older styles in the other half of this class keep their exact pixels.
internal sealed partial class FrameRenderer
{
    private static bool IsModern(WidgetKind kind) => kind >= WidgetKind.ArcGauge;
    private static Color Mix(Color a, Color b, double amount) => Color.FromArgb((int)Math.Round(a.R + (b.R - a.R) * amount), (int)Math.Round(a.G + (b.G - a.G) * amount), (int)Math.Round(a.B + (b.B - a.B) * amount));
    private static Color SecondOf(LcdWidget w) => ParseColor(w.SecondColor.Length > 0 ? w.SecondColor : w.Foreground);
    private static Color TextOf(LcdWidget w) => w.GaugeTextColor.Length > 0 ? ParseColor(w.GaugeTextColor) : Color.White;
    private static StringFormat Line(StringAlignment across, StringAlignment down = StringAlignment.Center) =>
        new(StringFormat.GenericTypographic) { Alignment = across, LineAlignment = down, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip, Trimming = StringTrimming.EllipsisCharacter };

    // "45 °C" becomes a large number and a small unit; other text stays whole.
    // Short peaks stay visible in graphs: each column shows its highest reading.
    internal static (string Number, string Unit) SplitValue(string text)
    {
        text = text.Trim(); int end = 0;
        while (end < text.Length && (char.IsDigit(text[end]) || text[end] is '.' or ',' or ':' or '-' or '—')) end++;
        return end == 0 ? (text, "") : (text[..end], text[end..].Trim());
    }
    private float FitFont(Graphics g, LcdWidget w, string text, float size, float width)
    {
        using var format = Line(StringAlignment.Near);
        float measured = g.MeasureString(text, Ink(w, size), new SizeF(10000, 10000), format).Width;
        return measured <= width ? size : Math.Max(6, (float)Math.Floor(size * width / measured * 2) / 2);
    }
    private Font Ink(LcdWidget w, float size, bool strong = true) => FontFor(w.FontFamily, size, strong && w.Bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);

    // Draws number and unit on one baseline. Returns the height of the number.
    private void DrawValue(Graphics g, LcdWidget w, string text, RectangleF area, float size, StringAlignment across, Color color)
    {
        var (number, unit) = SplitValue(text); using var format = Line(StringAlignment.Near, StringAlignment.Near); var open = new SizeF(10000, 10000);
        float small = Math.Max(8, size * .42f), gap = unit.Length == 0 ? 0 : size * .1f;
        float unitWidth = unit.Length == 0 ? 0 : g.MeasureString(unit, Ink(w, small), open, format).Width;
        size = FitFont(g, w, number, size, Math.Max(8, area.Width - unitWidth - gap));
        var big = Ink(w, size); var numberSize = g.MeasureString(number, big, open, format);
        float total = numberSize.Width + gap + unitWidth, x = across switch { StringAlignment.Near => area.X, StringAlignment.Far => area.Right - total, _ => area.X + (area.Width - total) / 2 };
        float y = area.Y + (area.Height - numberSize.Height) / 2;
        using var ink = new SolidBrush(color); g.DrawString(number, big, ink, new PointF(x, y), format);
        if (unit.Length == 0) return;
        var tiny = Ink(w, small); static float Ascent(Font f) => f.Size * f.FontFamily.GetCellAscent(f.Style) / f.FontFamily.GetEmHeight(f.Style);
        using var soft = new SolidBrush(Color.FromArgb(165, color)); g.DrawString(unit, tiny, soft, new PointF(x + numberSize.Width + gap, y + Ascent(big) - Ascent(tiny)), format);
    }
    private void DrawCaption(Graphics g, LcdWidget w, RectangleF area, float size, StringAlignment across)
    {
        if (w.Caption.Length == 0) return;
        size = FitFont(g, w, w.Caption, size, area.Width); using var format = Line(across); using var ink = new SolidBrush(Color.FromArgb(165, TextOf(w)));
        g.DrawString(w.Caption, Ink(w, size), ink, area, format);
    }
    private static void FillPill(Graphics g, RectangleF area, Brush brush)
    {
        if (area.Width < .5f || area.Height < .5f) return;
        float d = Math.Min(area.Height, area.Width); using var path = new GraphicsPath();
        path.AddArc(area.X, area.Y, d, area.Height, 90, 180); path.AddArc(area.Right - d, area.Y, d, area.Height, 270, 180); path.CloseFigure(); g.FillPath(brush, path);
    }
    private static void DrawBar(Graphics g, LcdWidget w, RectangleF area, double? fraction)
    {
        using (var track = new SolidBrush(ParseColor(w.GaugeTrackColor))) FillPill(g, area, track);
        if (fraction is not > 0) return;
        // The gradient spans the full track, so colour also tells the level.
        using var fill = new LinearGradientBrush(new PointF(area.Left - 1, 0), new PointF(area.Right + 1, 0), ParseColor(w.Foreground), SecondOf(w));
        FillPill(g, area with { Width = Math.Max(area.Height, area.Width * (float)fraction.Value) }, fill);
    }
    private void DrawModern(Graphics g, LcdWidget w, Telemetry t, Rectangle box)
    {
        var outer = new RectangleF(box.X, box.Y, box.Width, box.Height);
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        if (w.Background.Length > 0)
        {
            using var brush = new SolidBrush(ParseColor(w.Background));
            if (w.CornerRadius == 0) g.FillRectangle(brush, outer);
            else { using var shape = Theme.Round(RectangleF.Inflate(outer, -.5f, -.5f), w.CornerRadius); g.FillPath(brush, shape); }
        }
        switch (w.Kind)
        {
            case WidgetKind.ArcGauge: DrawArcGauge(g, w, t, outer); break;
            case WidgetKind.StatTile: DrawTile(g, w, t, outer); break;
            case WidgetKind.PillBar: DrawPillBar(g, w, t, outer); break;
            case WidgetKind.AreaGraph: DrawArea(g, w, t, outer); break;
            case WidgetKind.AnalogClock: DrawClock(g, w, t, outer); break;
        }
    }
    private void DrawTile(Graphics g, LcdWidget w, Telemetry t, RectangleF box)
    {
        bool bar = WidgetLayout.IsNumeric(w.Source); float pad = w.Background.Length == 0 ? 2 : Math.Clamp(Math.Min(box.Width, box.Height) * .11f, 5, 18);
        var inside = RectangleF.Inflate(box, -pad, -pad); float caption = w.Caption.Length == 0 ? 0 : Math.Clamp(w.FontSize * .31f, 9, 22), thick = bar ? Math.Min(w.GaugeThickness, inside.Height / 4) : 0;
        DrawCaption(g, w, new(inside.X, inside.Y, inside.Width, caption * 1.15f), caption, StringAlignment.Near);
        float top = inside.Y + caption * 1.15f, bottom = inside.Bottom - (bar ? thick + 2 : 0);
        if (w.GaugeShowText) DrawValue(g, w, WidgetLayout.Format(w, t), RectangleF.FromLTRB(inside.X, top, inside.Right, Math.Max(top + 1, bottom)), w.FontSize, StringAlignment.Near, TextOf(w));
        if (bar) DrawBar(g, w, new(inside.X, inside.Bottom - thick, inside.Width, thick), WidgetLayout.GaugeFraction(w, t));
    }
    private void DrawPillBar(Graphics g, LcdWidget w, Telemetry t, RectangleF box)
    {
        float thick = Math.Min(w.GaugeThickness, box.Height); float text = box.Height - thick - 2; var line = new RectangleF(box.X + 1, box.Y, box.Width - 2, Math.Max(1, text));
        if (w.GaugeShowText && text >= 7)
        {
            float size = Math.Min(w.FontSize, text); string value = WidgetLayout.Format(w, t); using var far = Line(StringAlignment.Far); using var ink = new SolidBrush(TextOf(w));
            float width = g.MeasureString(value, Ink(w, size), new SizeF(10000, 10000), far).Width;
            g.DrawString(value, Ink(w, size), ink, line, far); DrawCaption(g, w, line with { Width = Math.Max(4, line.Width - width - 6) }, size * .92f, StringAlignment.Near);
        }
        DrawBar(g, w, new(box.X, box.Bottom - thick, box.Width, thick), WidgetLayout.GaugeFraction(w, t));
    }
    private void DrawArcGauge(Graphics g, LcdWidget w, Telemetry t, RectangleF box)
    {
        double? fraction = WidgetLayout.GaugeFraction(w, t); float size = Math.Min(box.Width, box.Height) - w.GaugeThickness - 2;
        var arc = new RectangleF(box.X + (box.Width - size) / 2, box.Y + (box.Height - size) / 2, size, size); float start = w.GaugeStartAngle, sweep = w.GaugeSweepAngle;
        using (var track = new Pen(ParseColor(w.GaugeTrackColor), w.GaugeThickness) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(track, arc, start, sweep);
        Color from = ParseColor(w.Foreground), to = SecondOf(w);
        PointF On(float angle, float radius) => new(arc.X + size / 2 + (float)Math.Cos(angle * Math.PI / 180) * radius, arc.Y + size / 2 + (float)Math.Sin(angle * Math.PI / 180) * radius);
        void Dot(float angle, Color color, float diameter) { var p = On(angle, size / 2); using var brush = new SolidBrush(color); g.FillEllipse(brush, p.X - diameter / 2, p.Y - diameter / 2, diameter, diameter); }
        if (fraction is > 0)
        {
            float filled = (float)fraction.Value * sweep; int parts = Math.Max(1, (int)Math.Ceiling(filled / 3)); float step = filled / parts;
            Dot(start, from, w.GaugeThickness);
            for (int i = 0; i < parts; i++)
            {
                // Each part overlaps the next one, which hides anti-aliased seams.
                using var pen = new Pen(Mix(from, to, (i + .5) * step / sweep), w.GaugeThickness); g.DrawArc(pen, arc, start + i * step, Math.Min(step + 1.2f, filled - i * step));
            }
            Dot(start + filled, Mix(from, to, fraction.Value), w.GaugeThickness); Dot(start + filled, Color.FromArgb(235, 255, 255, 255), Math.Max(2, w.GaugeThickness * .42f));
        }
        if (!w.GaugeShowText) return;
        float inner = size - w.GaugeThickness, caption = w.Caption.Length == 0 ? 0 : Math.Clamp(w.FontSize * .36f, 8, 30); var middle = new RectangleF(arc.X + (size - inner * .78f) / 2, arc.Y, inner * .78f, size);
        DrawValue(g, w, WidgetLayout.Format(w, t), middle with { Y = middle.Y - caption * .25f }, w.FontSize, StringAlignment.Center, TextOf(w));
        DrawCaption(g, w, new(arc.X + size / 2 - inner * .3f, arc.Y + size / 2 + w.FontSize * .52f, inner * .6f, caption * 1.3f), caption, StringAlignment.Center);
    }
    private void DrawArea(Graphics g, LcdWidget w, Telemetry t, RectangleF box)
    {
        float pad = w.Background.Length == 0 ? 2 : Math.Clamp(box.Height * .09f, 5, 14), size = Math.Min(w.FontSize, box.Height * .36f), head = w.GraphShowLabels ? size * 1.15f : 0;
        if (w.GraphShowLabels)
        {
            var line = new RectangleF(box.X + pad, box.Y + pad * .6f, box.Width - pad * 2, head); string text = WidgetLayout.Format(w, t); bool narrow = box.Width < size * 5.2f;
            if (narrow) { DrawCaption(g, w, line with { Height = size * .5f }, size * .42f, StringAlignment.Near); line.Y += size * .5f; }
            else DrawCaption(g, w, line with { Width = line.Width * .5f }, size * .42f, StringAlignment.Near);
            DrawValue(g, w, text, line, size, narrow ? StringAlignment.Near : StringAlignment.Far, TextOf(w)); head += narrow ? size * .5f : 0;
        }
        var area = RectangleF.FromLTRB(box.Left + (w.Background.Length == 0 ? 1 : 0), box.Top + pad * .6f + head + w.GraphLineWidth, box.Right, box.Bottom); if (area.Height < 4) return;
        var buckets = GraphProjection.Build(t.History, w.Source, t.PresentationTime, w.GraphMinutes, (int)Math.Clamp(area.Width / 4, 8, 120), w.Port); var state = g.Save();
        try
        {
            if (w.Background.Length > 0 && w.CornerRadius > 0) { using var shape = Theme.Round(box, w.CornerRadius); g.SetClip(shape, CombineMode.Intersect); }
            if (buckets.Count == 0) { using var rest = new Pen(ParseColor(w.GaugeTrackColor), w.GraphLineWidth) { DashStyle = DashStyle.Dot }; g.DrawLine(rest, area.Left + pad, area.Bottom - area.Height * .3f, area.Right - pad, area.Bottom - area.Height * .3f); return; }
            double low = w.GaugeMinimum, high = w.GaugeMaximum;
            if (w.GraphAutoScale)
            {
                // At least a tenth of the full range is shown, so idle noise stays flat.
                low = buckets.Min(b => b.Maximum!.Value); high = buckets.Max(b => b.Maximum!.Value); double span = Math.Max(high - low, Math.Min(w.GaugeMaximum - w.GaugeMinimum, 100) * .1), centre = (high + low) / 2;
                low = centre - span * .62; high = centre + span * .55;
            }
            float Y(double number) => area.Bottom - (float)Math.Clamp((number - low) / (high - low), 0, 1) * area.Height;
            using var along = new LinearGradientBrush(new PointF(area.Left - 1, 0), new PointF(area.Right + 1, 0), ParseColor(w.Foreground), SecondOf(w));
            using var pen = new Pen(along, w.GraphLineWidth) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
            using var under = new LinearGradientBrush(new PointF(0, area.Top - 1), new PointF(0, area.Bottom + 1), Color.FromArgb(120, Mix(ParseColor(w.Foreground), SecondOf(w), .5)), Color.FromArgb(8, ParseColor(w.Foreground)));
            var run = new List<PointF>();
            void Flush()
            {
                if (run.Count > 1) { var curve = run.ToArray(); using var fill = new GraphicsPath(); fill.AddLines(curve); fill.AddLine(curve[^1].X, area.Bottom + 1, curve[0].X, area.Bottom + 1); fill.CloseFigure(); g.FillPath(under, fill); g.DrawLines(pen, curve); }
                run.Clear();
            }
            foreach (var bucket in buckets) { if (bucket.BreakBefore) Flush(); run.Add(new(area.Left + (float)bucket.X * area.Width, Y(bucket.Maximum!.Value))); }
            Flush();
        }
        finally { g.Restore(state); }
    }
    private void DrawClock(Graphics g, LcdWidget w, Telemetry t, RectangleF box)
    {
        var time = t.PresentationTime.LocalDateTime; float r = Math.Min(box.Width, box.Height) / 2 - 2; var c = new PointF(box.X + box.Width / 2, box.Y + box.Height / 2);
        PointF At(double turn, double radius) => new(c.X + (float)(Math.Sin(turn * Math.Tau) * radius * r), c.Y - (float)(Math.Cos(turn * Math.Tau) * radius * r));
        void Hand(double turn, double from, double to, float width, Color color) { using var pen = new Pen(color, width) { StartCap = LineCap.Round, EndCap = LineCap.Round }; g.DrawLine(pen, At(turn, from), At(turn, to)); }
        Color tick = ParseColor(w.GaugeTrackColor), hands = TextOf(w), accent = ParseColor(w.Foreground);
        for (int i = 0; i < 60; i++) if (i % 5 == 0) Hand(i / 60d, .86, .95, Math.Max(1.5f, r * .018f), i % 15 == 0 ? hands : Mix(tick, hands, .45)); else if (r > 60) Hand(i / 60d, .92, .95, Math.Max(1, r * .007f), tick);
        Hand((time.Hour % 12 + time.Minute / 60d) / 12, -.07, .5, Math.Max(3, r * .05f), hands); Hand((time.Minute + (w.ValueFormat.Contains('s') ? time.Second / 60d : 0)) / 60d, -.09, .78, Math.Max(2, r * .03f), hands);
        if (w.ValueFormat.Contains('s')) Hand(time.Second / 60d, -.16, .84, Math.Max(1, r * .011f), accent);
        float hub = Math.Max(4, r * .05f); using var dot = new SolidBrush(accent); g.FillEllipse(dot, c.X - hub, c.Y - hub, hub * 2, hub * 2);
    }
}
