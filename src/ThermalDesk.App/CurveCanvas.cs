using System.Drawing.Drawing2D;
using ThermalDesk.Core;

namespace ThermalDesk.App;

// Direct editing of one temperature → duty curve. Drag a point, double-click to
// add one, right-click or Delete to remove it, arrow keys for exact steps.
internal sealed class CurveCanvas : Control
{
    private readonly Func<PortSettings> read; private readonly Action<int, CurvePoint> update; private readonly Func<Telemetry>? telemetry;
    private readonly Font small = new("Segoe UI", 9f), strong = new("Segoe UI Semibold", 9.5f);
    private int dragging = -1, hover = -1;
    // Optional capabilities; without them the canvas only moves existing points.
    internal Action<CurvePoint>? AddPoint;
    internal Action<int>? RemovePoint;
    internal Action? EditStarting;
    internal Func<CoolingResponse>? Response;
    internal Func<int?>? Commanded;
    internal event Action? SelectionChanged;
    internal int SelectedPoint { get; private set; } = -1;
    public CurveCanvas(Func<PortSettings> read, Action<int, CurvePoint> update, Func<Telemetry>? telemetry = null)
    {
        this.read = read; this.update = update; this.telemetry = telemetry; Dock = DockStyle.Fill; BackColor = Theme.Card; TabStop = true;
        AccessibleName = "Fan curve"; AccessibleRole = AccessibleRole.Chart; AccessibleDescription = "Page Up and Page Down select a point, arrow keys move it, Delete removes it.";
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
    }
    private const double LowestDuty = 20;
    private RectangleF Plot => new(46, 26, Math.Max(1, ClientSize.Width - 66), Math.Max(1, ClientSize.Height - 54));
    // Idle temperatures below 20 °C do not occur indoors; use that width for
    // the range people edit unless the profile really has a colder point.
    private static double Coldest(PortSettings p) => p.Curve.Count > 0 && p.Curve[0].Temperature < 20 ? 0 : 20;
    private PointF View(CurvePoint p, double coldest) { var a = Plot; return new(a.Left + (float)((p.Temperature - coldest) / (100 - coldest)) * a.Width, a.Bottom - (float)((p.Duty - LowestDuty) / (100 - LowestDuty)) * a.Height); }
    private CurvePoint Model(Point p, double coldest) { var a = Plot; return new(coldest + (p.X - a.Left) / a.Width * (100 - coldest), LowestDuty + (a.Bottom - p.Y) / a.Height * (100 - LowestDuty)); }
    internal static List<CurvePoint> EffectiveCurve(PortSettings p)
    {
        int floor = Math.Max(p.Role == PortRole.Pump ? 60 : 30, p.MinimumDuty);
        if (p.Mode == ControlMode.Fixed) return [new(0, Math.Max(floor, p.FixedDuty)), new(100, Math.Max(floor, p.FixedDuty))];
        if (p.Mode == ControlMode.Preserve || p.Curve.Count < 2) return [];
        var points = p.Curve.ToList();
        // Include crossings so the minimum is a flat clamp, not an early ramp.
        foreach (var (a, b) in p.Curve.Zip(p.Curve.Skip(1)))
            if ((a.Duty < floor && b.Duty > floor) || (a.Duty > floor && b.Duty < floor))
                points.Add(new(a.Temperature + (floor - a.Duty) / (b.Duty - a.Duty) * (b.Temperature - a.Temperature), floor));
        points.Add(new(0, p.Curve[0].Duty)); points.Add(new(100, p.Curve[^1].Duty));
        return points.OrderBy(p => p.Temperature).Select(p => new CurvePoint(p.Temperature, Math.Max(floor, p.Duty))).ToList();
    }
    internal void Select(int index) { if (index == SelectedPoint) return; SelectedPoint = index; Invalidate(); SelectionChanged?.Invoke(); }
    private int At(PortSettings settings, Point point)
    {
        double coldest = Coldest(settings); int best = -1; double distance = 16 * 16;
        for (int i = 0; i < settings.Curve.Count; i++)
        { var v = View(settings.Curve[i], coldest); double d = (v.X - point.X) * (v.X - point.X) + (v.Y - point.Y) * (v.Y - point.Y); if (d <= distance) { best = i; distance = d; } }
        return best;
    }
    // Whole degrees and percents: what is shown is exactly what is stored.
    private static CurvePoint? Fit(IReadOnlyList<CurvePoint> curve, int index, CurvePoint wanted)
    {
        double low = index == 0 ? 0 : Math.Floor(curve[index - 1].Temperature) + 1, high = index == curve.Count - 1 ? 100 : Math.Ceiling(curve[index + 1].Temperature) - 1;
        return low > high ? null : new(Math.Clamp(Math.Round(wanted.Temperature), low, high), Math.Clamp(Math.Round(wanted.Duty), 30, 100));
    }
    internal void MoveSelected(CurvePoint wanted)
    {
        var settings = read(); if (settings.Mode != ControlMode.Curve || SelectedPoint < 0 || SelectedPoint >= settings.Curve.Count) return;
        if (Fit(settings.Curve, SelectedPoint, wanted) is { } next && next != settings.Curve[SelectedPoint]) { EditStarting?.Invoke(); update(SelectedPoint, next); Invalidate(); }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias; var a = Plot;
        void Write(string text, Font font, Color color, float x, float y, TextFormatFlags align = TextFormatFlags.Left)
        {
            var size = TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            float left = align == TextFormatFlags.HorizontalCenter ? x - size.Width / 2f : align == TextFormatFlags.Right ? x - size.Width : x;
            left = Math.Clamp(left, 2, Math.Max(2, Width - size.Width - 2));
            TextRenderer.DrawText(g, text, font, new Point((int)left, (int)y), color, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
        PortSettings settings; try { settings = read(); } catch (Exception) { Write("Finish the value in the table to see the curve", small, Theme.Muted, a.Left + a.Width / 2, a.Top + a.Height / 2, TextFormatFlags.HorizontalCenter); return; }
        double coldest = Coldest(settings); PointF At(double temperature, double duty) => View(new(temperature, duty), coldest);
        using (var grid = new Pen(Color.FromArgb(38, 47, 61)))
        {
            for (double x = coldest; x <= 100; x += 10) { float px = At(x, 20).X; g.DrawLine(grid, px, a.Top, px, a.Bottom); Write($"{x:0}°", small, Theme.Muted, px, a.Bottom + 6, TextFormatFlags.HorizontalCenter); }
            for (int y = 20; y <= 100; y += 20) { float py = At(coldest, y).Y; g.DrawLine(grid, a.Left, py, a.Right, py); Write($"{y}%", small, Theme.Muted, a.Left - 8, py - small.Height / 2f, TextFormatFlags.Right); }
        }
        if (settings.Mode == ControlMode.Preserve) { Write("ThermalDesk does not control this port", strong, Theme.Muted, a.Left + a.Width / 2, a.Top + a.Height / 2 - 10, TextFormatFlags.HorizontalCenter); return; }
        if (Response?.Invoke() is { } response && settings.Role != PortRole.Unknown)
        {
            double limit = settings.Source == TemperatureSource.Gpu ? response.GpuLimit : response.CpuLimit; var top = At(limit, 100);
            using var zone = new SolidBrush(Color.FromArgb(22, Theme.Danger)); g.FillRectangle(zone, top.X, a.Top, a.Right - top.X, a.Height);
            using var line = new Pen(Color.FromArgb(150, Theme.Danger)) { DashStyle = DashStyle.Dash }; g.DrawLine(line, top.X, a.Top, top.X, a.Bottom);
            Write($"Heat limit {limit:0}°", small, Theme.Danger, a.Right, 5, TextFormatFlags.Right);
        }
        var effective = EffectiveCurve(settings).Where(p => p.Temperature >= coldest).ToList(); var line2 = effective.Select(p => View(p, coldest)).ToArray();
        if (line2.Length > 1)
        {
            if (line2[0].X > a.Left + 1) line2 = [new(a.Left, line2[0].Y), .. line2];
            using var fill = new LinearGradientBrush(new RectangleF(a.Left, a.Top - 1, a.Width, a.Height + 2), Color.FromArgb(90, Theme.Accent), Color.FromArgb(6, Theme.Accent), 90f);
            g.FillPolygon(fill, (PointF[])[.. line2, new(line2[^1].X, a.Bottom), new(line2[0].X, a.Bottom)]);
            using var pen = new Pen(Theme.Accent, 2.5f) { LineJoin = LineJoin.Round }; g.DrawLines(pen, line2);
        }
        if (settings.Mode == ControlMode.Curve)
        {
            var points = settings.Curve.Select(p => View(p, coldest)).ToArray();
            using (var raw = new Pen(Theme.Muted, 1.2f) { DashStyle = DashStyle.Dot }) if (points.Length > 1) g.DrawLines(raw, points);
            for (int i = 0; i < points.Length; i++)
            {
                bool active = i == SelectedPoint || i == hover || i == dragging; float r = active ? 8 : 6;
                using var ring = new SolidBrush(Theme.Card); g.FillEllipse(ring, points[i].X - r - 2, points[i].Y - r - 2, 2 * r + 4, 2 * r + 4);
                using var dot = new SolidBrush(i == SelectedPoint ? Theme.Text : Theme.Accent); g.FillEllipse(dot, points[i].X - r, points[i].Y - r, 2 * r, 2 * r);
                if (active) Write($"{settings.Curve[i].Temperature:0.#} °C → {settings.Curve[i].Duty:0.#} %", strong, Theme.Text, points[i].X, points[i].Y > a.Top + 34 ? points[i].Y - 32 : points[i].Y + 14, TextFormatFlags.HorizontalCenter);
            }
        }
        if (telemetry is null) return;
        var t = telemetry(); bool gpu = settings.Source == TemperatureSource.Gpu || settings.Source == TemperatureSource.Maximum && t.GpuTemperature > t.CpuTemperature;
        if ((gpu ? t.GpuTemperature : t.CpuTemperature) is not { } now || now is < 5 or > 115) { Write("Waiting for a temperature", small, Theme.Muted, a.Left, 5); return; }
        var color = gpu ? Theme.Gpu : Theme.Cpu; float nowX = At(Math.Clamp(now, coldest, 100), 20).X;
        using (var marker = new Pen(Color.FromArgb(190, color), 1.5f)) g.DrawLine(marker, nowX, a.Top, nowX, a.Bottom);
        int? duty = Commanded?.Invoke();
        if (duty is { } sent) { var dot = At(Math.Clamp(now, coldest, 100), Math.Max(LowestDuty, sent)); using var brush = new SolidBrush(color); g.FillEllipse(brush, dot.X - 5, dot.Y - 5, 10, 10); }
        Write($"{(gpu ? "GPU" : "CPU")} {now:0.0} °C now" + (duty is { } d ? $" · fan set to {d}%" : ""), strong, color, a.Left, 4);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e); if (CanFocus) Focus();
        try
        {
            var settings = read(); if (settings.Mode != ControlMode.Curve) return; int index = At(settings, e.Location);
            if (e.Button == MouseButtons.Right && index >= 0) { Remove(index, settings); return; }
            if (e.Button != MouseButtons.Left) return;
            Select(index); dragging = index; if (index >= 0) { EditStarting?.Invoke(); Capture = true; }
        }
        catch (Exception) { dragging = -1; }
    }
    private void Remove(int index, PortSettings settings) { if (RemovePoint is null || settings.Curve.Count <= 2 || index < 0 || index >= settings.Curve.Count) return; EditStarting?.Invoke(); Select(-1); hover = -1; RemovePoint(index); Invalidate(); }
    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e); if (e.Button != MouseButtons.Left || AddPoint is null) return;
        try { var settings = read(); if (settings.Mode == ControlMode.Curve && At(settings, e.Location) < 0 && settings.Curve.Count < 20) Insert(Model(e.Location, Coldest(settings))); } catch (Exception) { }
    }
    // Returns false when no whole degree is free at the requested place.
    internal bool Insert(CurvePoint wanted)
    {
        var settings = read(); double temperature = Math.Clamp(Math.Round(wanted.Temperature), 0, 100);
        if (AddPoint is null || settings.Curve.Count >= 20 || settings.Curve.Any(p => Math.Abs(p.Temperature - temperature) < 1)) return false;
        EditStarting?.Invoke(); AddPoint(new(temperature, Math.Clamp(Math.Round(wanted.Duty), 30, 100)));
        Select(read().Curve.FindIndex(p => p.Temperature == temperature)); Invalidate(); return true;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        try
        {
            var settings = read();
            if (dragging < 0) { int next = settings.Mode == ControlMode.Curve ? At(settings, e.Location) : -1; if (next != hover) { hover = next; Cursor = hover >= 0 ? Cursors.SizeAll : Cursors.Default; Invalidate(); } return; }
            if (e.Button != MouseButtons.Left || !Capture || settings.Mode != ControlMode.Curve) { dragging = -1; Capture = false; return; }
            if (dragging < settings.Curve.Count && Fit(settings.Curve, dragging, Model(e.Location, Coldest(settings))) is { } point && point != settings.Curve[dragging]) { update(dragging, point); Invalidate(); SelectionChanged?.Invoke(); }
        }
        catch (Exception) { }
    }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragging = -1; Capture = false; }
    protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) dragging = -1; }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (hover >= 0) { hover = -1; Invalidate(); } }
    protected override bool IsInputKey(Keys key) => (key & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(key);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        try
        {
            var settings = read(); if (settings.Mode != ControlMode.Curve) return; e.Handled = true;
            if (e.KeyCode is Keys.PageDown or Keys.PageUp) { Select(Math.Clamp(SelectedPoint + (e.KeyCode == Keys.PageDown ? 1 : -1), 0, settings.Curve.Count - 1)); return; }
            if (SelectedPoint < 0 || SelectedPoint >= settings.Curve.Count) { e.Handled = false; return; }
            var p = settings.Curve[SelectedPoint]; int step = e.Shift ? 5 : 1;
            switch (e.KeyCode)
            {
                case Keys.Left: MoveSelected(p with { Temperature = p.Temperature - step }); break;
                case Keys.Right: MoveSelected(p with { Temperature = p.Temperature + step }); break;
                case Keys.Up: MoveSelected(p with { Duty = p.Duty + step }); break;
                case Keys.Down: MoveSelected(p with { Duty = p.Duty - step }); break;
                case Keys.Delete: Remove(SelectedPoint, settings); break;
                default: e.Handled = false; break;
            }
            SelectionChanged?.Invoke();
        }
        catch (Exception) { }
    }
    protected override void Dispose(bool disposing) { if (disposing) { small.Dispose(); strong.Dispose(); } base.Dispose(disposing); }
    internal Point PointForTest(int index) { var p = read(); return Point.Round(View(p.Curve[index], Coldest(p))); }
    internal void MouseDownForTest(Point point, MouseButtons button = MouseButtons.Left) => OnMouseDown(new MouseEventArgs(button, 1, point.X, point.Y, 0));
    internal void MouseMoveForTest(Point point, MouseButtons buttons) => OnMouseMove(new MouseEventArgs(buttons, 0, point.X, point.Y, 0));
    internal void DoubleClickForTest(Point point) => OnMouseDoubleClick(new MouseEventArgs(MouseButtons.Left, 2, point.X, point.Y, 0));
    internal void KeyForTest(Keys key) => OnKeyDown(new KeyEventArgs(key));
}
