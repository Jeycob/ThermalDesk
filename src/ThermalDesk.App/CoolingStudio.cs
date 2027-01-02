using System.Drawing.Drawing2D;
using ThermalDesk.Core;

namespace ThermalDesk.App;

// What one port is doing right now, independent from how it is drawn.
internal sealed record PortLive(int? Rpm, int? ReportedDuty, int? RequestedDuty, int? TargetDuty, string Reason);

internal sealed class PortCard : Control
{
    private readonly Font title = new("Segoe UI Semibold", 10.5f), number = new("Segoe UI Semibold", 15f), small = new("Segoe UI", 9f);
    private PortSettings port = new(); private PortLive live = new(null, null, null, null, ""); private bool selected, hover;
    public PortCard()
    {
        Dock = DockStyle.Fill; Margin = new Padding(0, 0, 0, 8); Cursor = Cursors.Hand; TabStop = true; AccessibleRole = AccessibleRole.RadioButton;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
    }
    internal static string DisplayName(PortSettings p) => p.Name.Trim().Length > 0 ? p.Name.Trim() : "Port " + p.Port;
    internal static string Source(PortSettings p) => p.Source switch { TemperatureSource.Cpu => "CPU", TemperatureSource.Gpu => "GPU", _ => "hotter of CPU/GPU" };
    internal static string Describe(PortSettings p) => p.Mode switch { ControlMode.Preserve => "Not controlled", ControlMode.Fixed => $"Fixed {p.FixedDuty}%", _ => $"{(FanPresets.Identify(p) == FanPreset.Silent ? "Silent curve" : "Curve")} · {Source(p)}" };
    internal void Show(PortSettings value, bool isSelected) { port = value; selected = isSelected; AccessibleName = $"{DisplayName(port)}, {Describe(port)}{(selected ? ", selected" : "")}"; Invalidate(); }
    internal void Show(PortLive value) { if (live == value) return; live = value; AccessibleDescription = value.Rpm is { } rpm ? $"{rpm} RPM, {value.ReportedDuty}%" : "No reading"; Invalidate(); }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { Focus(); base.OnMouseDown(e); }
    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode is Keys.Space or Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; } }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(Theme.Behind(this)); Color fill = selected ? Theme.AccentSoft : hover ? Theme.Raised : Theme.Card;
        Theme.FillRound(g, ClientRectangle, 10, fill, selected || Focused ? Theme.Accent : Theme.Border);
        const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis; bool emergency = live.Reason.StartsWith("Emergency") || live.Reason.StartsWith("Critical");
        string rpm = live.Rpm is { } value ? value.ToString("N0") : "—"; int numberWidth = TextRenderer.MeasureText(rpm, number).Width;
        int top = Math.Max(4, (Height - 62) / 2), right = Width - 14, barTop = Math.Min(top + 52, Height - 13);
        TextRenderer.DrawText(g, rpm, number, new Rectangle(right - numberWidth, top - 3, numberWidth, number.Height), Theme.Text, fill, flags | TextFormatFlags.Right);
        TextRenderer.DrawText(g, "RPM", small, new Rectangle(right - 60, top + number.Height - 4, 60, small.Height + 2), Theme.Muted, fill, flags | TextFormatFlags.Right);
        TextRenderer.DrawText(g, DisplayName(port), title, new Rectangle(12, top - 1, Math.Max(1, right - numberWidth - 18), title.Height + 2), Theme.Text, fill, flags);
        TextRenderer.DrawText(g, emergency ? "Emergency cooling" : Describe(port), small, new Rectangle(12, top + title.Height + 1, Math.Max(1, right - 74), small.Height + 2), emergency ? Theme.Warning : Theme.Muted, fill, flags);
        int? duty = live.RequestedDuty ?? live.ReportedDuty; var bar = new RectangleF(14, barTop, Math.Max(1, Width - 28 - 42), 6);
        Theme.FillRound(g, bar, 3, selected ? Theme.Window : Theme.Border);
        if (duty is { } percent) Theme.FillRound(g, new RectangleF(bar.Left, bar.Top, Math.Max(6, bar.Width * Math.Clamp(percent, 0, 100) / 100f), bar.Height), 3, emergency ? Theme.Warning : Theme.Accent);
        // The tick is where the curve wants to go while the fan is still easing towards it.
        if (live.TargetDuty is { } target && target != duty) { using var tick = new Pen(Theme.Text, 2); float x = bar.Left + bar.Width * Math.Clamp(target, 0, 100) / 100f; g.DrawLine(tick, x, bar.Top - 3, x, bar.Bottom + 3); }
        TextRenderer.DrawText(g, duty is { } shown ? shown + "%" : "—", small, new Rectangle(right - 46, barTop - 7, 46, small.Height + 2), Theme.Text, fill, flags | TextFormatFlags.Right);
    }
    protected override void Dispose(bool disposing) { if (disposing) { title.Dispose(); number.Dispose(); small.Dispose(); } base.Dispose(disposing); }
}

// The everyday cooling page: pick a fan, shape its curve, watch the result.
// It edits copies and reports them; MainForm stays the only owner of the profile.
internal sealed class CoolingStudio : UserControl
{
    private readonly PortCard[] cards = Enumerable.Range(0, 5).Select(_ => new PortCard()).ToArray();
    private readonly SegmentedChoice mode = new("Control mode", "Curve", "Fixed speed", "Not controlled"), source = new("Temperature source", "CPU", "GPU", "Hotter of both");
    private readonly Label heading = new() { AutoSize = false, AutoEllipsis = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI Semibold", 14f), UseMnemonic = false };
    private readonly Label explanation = new() { AutoSize = false, AutoEllipsis = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Theme.Muted, UseMnemonic = false };
    private readonly Label pointHint = new() { AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(6, 9, 6, 0), Text = "Drag a point · double-click adds · right-click removes" };
    private readonly NumericUpDown pointTemperature = new() { Minimum = 0, Maximum = 100, Width = 62, Margin = new Padding(3, 6, 3, 0), AccessibleName = "Selected point temperature in °C" }, pointDuty = new() { Minimum = 30, Maximum = 100, Width = 62, Margin = new Padding(3, 6, 3, 0), AccessibleName = "Selected point fan speed in percent" };
    private readonly FlowLayoutPanel pointFields = new() { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
    private readonly ValueSlider minimum = new("Never below", 30, 100, v => $"{v:0} %"), fixedSpeed = new("Fixed speed", 30, 100, v => $"{v:0} %");
    private readonly ValueSlider delay = new("Ignore peaks shorter than", 0, 30, v => v == 0 ? "off" : $"{v:0} s"), rise = new("Speed up by", 1, 20, v => $"{v:0} % per s"), fall = new("Slow down by", 1, 20, v => $"{v:0} % per s");
    private readonly ValueSlider cpuLimit = new("CPU heat limit", 75, CoolingResponse.ImmediateLimit, v => $"{v:0} °C", Theme.Warning), gpuLimit = new("GPU heat limit", 75, CoolingResponse.ImmediateLimit, v => $"{v:0} °C", Theme.Warning), hold = new("Full speed after", 0, 30, v => v == 0 ? "at once" : $"{v:0} s over limit", Theme.Warning);
    private readonly ThemedButton undo = new("Undo"), copyAll = new("Use for all fans"), details = new("Name, wiring, RGB…"), addPoint = new("Add point"), removePoint = new("Remove");
    private readonly CurveCanvas canvas; private readonly ToolTip tips = new() { AutoPopDelay = 20000, InitialDelay = 400, ShowAlways = true };
    private readonly Stack<List<PortSettings>> history = new(); private DateTime lastSnapshot;
    private List<PortSettings> ports = Enumerable.Range(1, 5).Select(i => new PortSettings { Port = i }).ToList(); private PortLive[] live = Enumerable.Repeat(new PortLive(null, null, null, null, ""), 5).ToArray();
    private int selected; private bool syncing;
    public event Action<PortSettings>? PortEdited;
    public event Action? ResponseEdited;
    public event Action<int>? DetailsRequested;
    public CoolingStudio(Func<Telemetry> telemetry)
    {
        Dock = DockStyle.Fill; BackColor = Theme.Window; ForeColor = Theme.Text; Font = new Font("Segoe UI", 10); DoubleBuffered = true; Margin = new Padding(0);
        canvas = new(() => ports[selected], (index, point) => Change(p => p.Curve[index] = point, snapshot: false), telemetry)
        {
            AddPoint = point => Change(p => { int at = p.Curve.FindIndex(x => x.Temperature > point.Temperature); p.Curve.Insert(at < 0 ? p.Curve.Count : at, point); }, snapshot: false),
            RemovePoint = index => Change(p => p.Curve.RemoveAt(index), snapshot: false), EditStarting = Snapshot, Response = ReadResponse, Commanded = () => live[selected].RequestedDuty
        };
        canvas.SelectionChanged += RefreshPoint;
        var root = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Margin = new Padding(0) };
        root.ColumnStyles.Add(new(SizeType.Absolute, 240)); root.ColumnStyles.Add(new(SizeType.Percent, 100)); root.RowStyles.Add(new(SizeType.Percent, 100)); root.RowStyles.Add(new(SizeType.Absolute, 148)); Controls.Add(root);
        var list = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Margin = new Padding(6, 6, 6, 0) };
        list.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (int i = 0; i < cards.Length; i++)
        {
            int index = i; list.RowStyles.Add(new(SizeType.Percent, 20)); list.Controls.Add(cards[i], 0, i); cards[i].Click += (_, _) => SelectPort(index);
            tips.SetToolTip(cards[i], "Select this fan. The bar is the speed sent now; the white tick is where its curve is heading.");
        }
        root.Controls.Add(list, 0, 0);
        var editor = new CardBox { Padding = new Padding(14, 8, 14, 8) };
        var rows = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, BackColor = Theme.Card, Margin = new Padding(0) };
        rows.ColumnStyles.Add(new(SizeType.Percent, 100)); rows.RowStyles.Add(new(SizeType.Absolute, 42)); rows.RowStyles.Add(new(SizeType.Absolute, 24)); rows.RowStyles.Add(new(SizeType.AutoSize)); rows.RowStyles.Add(new(SizeType.Percent, 100)); rows.RowStyles.Add(new(SizeType.Absolute, 52));
        var top = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
        top.ColumnStyles.Add(new(SizeType.Percent, 100)); top.ColumnStyles.Add(new(SizeType.AutoSize)); top.RowStyles.Add(new(SizeType.Percent, 100)); top.Controls.Add(heading, 0, 0);
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0), Anchor = AnchorStyles.Right }; actions.Controls.AddRange([undo, copyAll, details]); top.Controls.Add(actions, 1, 0);
        rows.Controls.Add(top, 0, 0); rows.Controls.Add(explanation, 0, 1);
        var choices = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = new Padding(0, 2, 0, 4) }; source.Margin = new Padding(12, 3, 3, 3); choices.Controls.AddRange([mode, source]); rows.Controls.Add(choices, 0, 2);
        rows.Controls.Add(canvas, 0, 3);
        var bottom = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
        bottom.ColumnStyles.Add(new(SizeType.Percent, 100)); bottom.ColumnStyles.Add(new(SizeType.Absolute, 180)); bottom.RowStyles.Add(new(SizeType.Percent, 100));
        var pointRow = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
        pointFields.Controls.AddRange([pointTemperature, new Label { Text = "°C →", AutoSize = true, Margin = new Padding(0, 9, 0, 0) }, pointDuty, new Label { Text = "%", AutoSize = true, Margin = new Padding(0, 9, 6, 0) }, removePoint]);
        pointRow.Controls.AddRange([addPoint, pointFields, pointHint]); bottom.Controls.Add(pointRow, 0, 0);
        var speed = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) }; speed.Controls.AddRange([minimum, fixedSpeed]); bottom.Controls.Add(speed, 1, 0); rows.Controls.Add(bottom, 0, 4);
        editor.Controls.Add(rows); root.Controls.Add(editor, 1, 0);
        var behaviour = new CardBox { Text = "How all fans react" }; var sliders = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2, BackColor = Theme.Card, Margin = new Padding(0) };
        for (int i = 0; i < 3; i++) sliders.ColumnStyles.Add(new(SizeType.Percent, 33.333f)); for (int i = 0; i < 2; i++) sliders.RowStyles.Add(new(SizeType.Percent, 50));
        var all = new[] { delay, rise, fall, cpuLimit, gpuLimit, hold }; for (int i = 0; i < all.Length; i++) { sliders.Controls.Add(all[i], i % 3, i / 3); all[i].Changed += _ => { if (!syncing) { canvas.Invalidate(); ResponseEdited?.Invoke(); } }; }
        behaviour.Controls.Add(sliders); root.Controls.Add(behaviour, 0, 1); root.SetColumnSpan(behaviour, 2);
        mode.Picked += index => Change(p => p.Mode = (ControlMode)(index switch { 0 => ControlMode.Curve, 1 => ControlMode.Fixed, _ => ControlMode.Preserve }));
        source.Picked += index => Change(p => p.Source = (TemperatureSource)index);
        minimum.Changed += v => { if (!syncing) Change(p => p.MinimumDuty = (int)v); }; fixedSpeed.Changed += v => { if (!syncing) Change(p => p.FixedDuty = (int)v); };
        pointTemperature.ValueChanged += (_, _) => MovePoint(); pointDuty.ValueChanged += (_, _) => MovePoint();
        addPoint.Click += (_, _) => AddInWidestGap(); removePoint.Click += (_, _) => { canvas.KeyForTest(Keys.Delete); };
        undo.Click += (_, _) => Undo(); copyAll.Click += (_, _) => CopyToAll(); details.Click += (_, _) => DetailsRequested?.Invoke(ports[selected].Port);
        tips.SetToolTip(undo, "Take back the last change on this page. Changes reach running fans about half a second after you stop editing.");
        tips.SetToolTip(copyAll, "Copy this curve, mode, temperature source and minimum to every other controlled fan. Pumps and uncontrolled ports are left alone.");
        tips.SetToolTip(details, "Rename this fan, set its wiring role and edit its lighting.");
        tips.SetToolTip(mode, "Curve follows a temperature. Fixed speed stays constant. Not controlled leaves the port to its own controller.");
        tips.SetToolTip(source, "Which temperature drives this curve. For case fans, the hotter of both follows gaming and CPU work alike.");
        tips.SetToolTip(minimum, "The curve never asks for less than this.");
        tips.SetToolTip(delay, "A temperature rise shorter than this does not speed up the fans at all.");
        tips.SetToolTip(rise, "How quickly fans speed up once a rise lasts. Lower is less noticeable."); tips.SetToolTip(fall, "How quickly fans calm down when it gets cooler.");
        string limits = $"Short boosts over the limit are normal and ignored. Only heat that stays over it takes every controlled fan to 100 %, as a ramp. From {CoolingResponse.ImmediateLimit:0} °C fans go to 100 % at once; this cannot be turned off.";
        foreach (var slider in new[] { cpuLimit, gpuLimit, hold }) tips.SetToolTip(slider, limits);
        RefreshEditor();
    }
    internal void LoadPorts(IEnumerable<PortSettings> values) { ports = values.OrderBy(p => p.Port).Select(p => p.Copy()).ToList(); RefreshEditor(); }
    internal void ForgetHistory() { history.Clear(); undo.Enabled = false; }
    internal void LoadResponse(CoolingResponse value)
    {
        syncing = true;
        try { delay.SetValue(value.RiseDelaySeconds); rise.SetValue(value.RisePercentPerSecond); fall.SetValue(value.FallPercentPerSecond); cpuLimit.SetValue(value.CpuLimit); gpuLimit.SetValue(value.GpuLimit); hold.SetValue(value.LimitHoldSeconds); }
        finally { syncing = false; }
        canvas.Invalidate();
    }
    internal CoolingResponse ReadResponse() => new() { RiseDelaySeconds = delay.Value, RisePercentPerSecond = rise.Value, FallPercentPerSecond = fall.Value, CpuLimit = cpuLimit.Value, GpuLimit = gpuLimit.Value, LimitHoldSeconds = hold.Value };
    internal void UpdateLive(Func<int, PortLive> readLive)
    {
        for (int i = 0; i < cards.Length; i++) { live[i] = readLive(ports[i].Port); cards[i].Show(live[i]); }
        RefreshExplanation(); canvas.Invalidate();
    }
    private void RefreshExplanation()
    {
        var now = live[selected]; var port = ports[selected]; bool emergency = now.Reason.StartsWith("Emergency") || now.Reason.StartsWith("Critical");
        string text = port.Role == PortRole.Unknown ? "Set the wiring role first: choose “Name, wiring, RGB…”."
            : now.RequestedDuty is null ? now.Reason.Length > 0 ? now.Reason : "Not running. The curve applies when live control starts."
            : now.RequestedDuty == now.TargetDuty ? $"Steady at {now.RequestedDuty}% · {now.Reason}" : $"{now.RequestedDuty}% now, heading to {now.TargetDuty}% · {now.Reason}";
        if (explanation.Text != text) explanation.Text = text; explanation.ForeColor = emergency || port.Role == PortRole.Unknown ? Theme.Warning : Theme.Muted;
    }
    internal void SelectPort(int index) { if (index == selected) return; selected = index; canvas.Select(-1); RefreshEditor(); }
    private void RefreshEditor()
    {
        syncing = true;
        try
        {
            var p = ports[selected]; for (int i = 0; i < cards.Length; i++) cards[i].Show(ports[i], i == selected);
            heading.Text = PortCard.DisplayName(p) + (p.Name.Trim().Length > 0 ? $"  ·  port {p.Port}" : ""); bool known = p.Role != PortRole.Unknown, curve = p.Mode == ControlMode.Curve;
            mode.Enabled = known; mode.Select(p.Mode switch { ControlMode.Curve => 0, ControlMode.Fixed => 1, _ => 2 }); source.Enabled = known && curve; source.Select((int)p.Source);
            minimum.SetValue(p.MinimumDuty); fixedSpeed.SetValue(p.FixedDuty); minimum.Visible = curve; fixedSpeed.Visible = p.Mode == ControlMode.Fixed; addPoint.Visible = curve; addPoint.Enabled = p.Curve.Count < 20;
            copyAll.Enabled = p.Role == PortRole.Fan && p.Mode != ControlMode.Preserve; undo.Enabled = history.Count > 0;
        }
        finally { syncing = false; }
        RefreshPoint(); RefreshExplanation(); canvas.Invalidate();
    }
    private void RefreshPoint()
    {
        syncing = true;
        try
        {
            var p = ports[selected]; int index = canvas.SelectedPoint; bool curve = p.Mode == ControlMode.Curve, any = curve && index >= 0 && index < p.Curve.Count;
            pointFields.Visible = any; pointHint.Visible = curve && !any; if (!any) return;
            pointTemperature.Value = (decimal)Math.Clamp(Math.Round(p.Curve[index].Temperature), 0, 100); pointDuty.Value = (decimal)Math.Clamp(Math.Round(p.Curve[index].Duty), 30, 100); removePoint.Enabled = p.Curve.Count > 2;
        }
        finally { syncing = false; }
    }
    private void MovePoint() { if (syncing) return; canvas.MoveSelected(new((double)pointTemperature.Value, (double)pointDuty.Value)); RefreshPoint(); }
    private void AddInWidestGap()
    {
        var curve = ports[selected].Curve; if (curve.Count < 2) return;
        var (a, b) = curve.Zip(curve.Skip(1)).MaxBy(x => x.Second.Temperature - x.First.Temperature); canvas.Insert(new((a.Temperature + b.Temperature) / 2, (a.Duty + b.Duty) / 2)); canvas.Focus();
    }
    // One undo step per gesture: a drag raises dozens of edits within one capture.
    private void Snapshot()
    {
        var now = DateTime.UtcNow; bool sameGesture = (now - lastSnapshot).TotalMilliseconds < 700; lastSnapshot = now; if (sameGesture && history.Count > 0) return;
        history.Push(ports.Select(p => p.Copy()).ToList()); if (history.Count > 100) { var keep = history.Take(50).Reverse().ToArray(); history.Clear(); foreach (var item in keep) history.Push(item); }
        undo.Enabled = true;
    }
    private void Change(Action<PortSettings> edit, bool snapshot = true)
    { if (snapshot) Snapshot(); var p = ports[selected]; edit(p); RefreshEditor(); PortEdited?.Invoke(p.Copy()); }
    internal void Undo()
    {
        // A click on a point without moving it leaves an identical snapshot behind.
        while (history.Count > 0)
        {
            var before = history.Pop(); var changed = before.Where(p => !Same(p, ports.Single(x => x.Port == p.Port))).ToList(); if (changed.Count == 0) continue;
            foreach (var p in changed)
            {
                // Names, wiring and lighting may have changed in the dialog since; take back cooling only.
                var current = ports.Single(x => x.Port == p.Port); CopyCooling(p, current); current.CustomCurveBackup = p.CustomCurveBackup.ToList();
            }
            canvas.Select(-1); lastSnapshot = default; RefreshEditor(); foreach (var p in changed) PortEdited?.Invoke(ports.Single(x => x.Port == p.Port).Copy()); return;
        }
        RefreshEditor();
    }
    private static bool Same(PortSettings a, PortSettings b) => a.Mode == b.Mode && a.Source == b.Source && a.MinimumDuty == b.MinimumDuty && a.FixedDuty == b.FixedDuty && a.Curve.SequenceEqual(b.Curve);
    private static void CopyCooling(PortSettings from, PortSettings to) { to.Mode = from.Mode; to.Source = from.Source; to.MinimumDuty = from.MinimumDuty; to.FixedDuty = from.FixedDuty; to.Curve = from.Curve.ToList(); }
    private void CopyToAll()
    {
        var p = ports[selected]; if (p.Role != PortRole.Fan || p.Mode == ControlMode.Preserve) return; lastSnapshot = default; Snapshot();
        var targets = ports.Where(x => x != p && x.Role == PortRole.Fan && x.Mode != ControlMode.Preserve).ToList(); foreach (var x in targets) CopyCooling(p, x);
        RefreshEditor(); foreach (var x in targets) PortEdited?.Invoke(x.Copy());
    }
    protected override void Dispose(bool disposing) { if (disposing) tips.Dispose(); base.Dispose(disposing); }
    internal CurveCanvas CanvasForTest => canvas;
    internal IReadOnlyList<PortSettings> PortsForTest => ports;
    internal void CopyToAllForTest() => CopyToAll();
    internal void PickModeForTest(int index) => mode.Pick(index);
    internal void EditDelayForTest(double value) => delay.Edit(value);
    internal void EndGestureForTest() => lastSnapshot = default;
}
