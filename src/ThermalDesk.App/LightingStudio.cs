using ThermalDesk.Core;

namespace ThermalDesk.App;

// The lighting page: see every fan, pick what to change, watch it change.
// It edits copies and reports them; MainForm stays the only owner of the profile.
internal sealed class LightingStudio : UserControl
{
    private static readonly Color[] Quick = new[] { "FFFFFF", "FFB46B", "FF0000", "FF6A00", "FFD000", "40FF00", "23D6BA", "00C8FF", "0040FF", "AA00FF", "FF00A8" }.Select(FrameRenderer.ParseColor).ToArray();
    private LightCard[] cards = []; private BufferedTableLayoutPanel cardRow = null!; private Control ledRow = null!;
    private readonly EffectTile[] effects; private readonly SceneTile[] scenes;
    private readonly SegmentedChoice scope = new("What to change", "Only this", "Everything lit"), state = new("Lighting of this item", "On", "Off", "Not controlled"), owner = new("Color source", "Own color", "Shared color"), direction = new("Direction", "Forward", "Reverse");
    private readonly ColorPad pad = new(); private readonly ColorRow quick = new("Quick colors", selectable: false), palette = new("Colors of this effect", selectable: true);
    private readonly TextBox hex = new() { Width = 78, MaxLength = 7, AccessibleName = "Exact color as six hexadecimal digits" };
    private readonly ValueSlider brightness = new("Brightness", 0, 100, v => $"{v:0}%"), period = new("One cycle takes", 1, 60, v => $"{v:0} s");
    private readonly NumericUpDown leds = new() { Minimum = 1, Maximum = 62, Width = 62, AccessibleName = "Number of LEDs on this fan" };
    private readonly Label heading = new() { AutoSize = false, AutoEllipsis = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false, Font = new Font("Segoe UI Semibold", 12.5f) }, hint = new() { AutoSize = false, AutoEllipsis = true, Dock = DockStyle.Fill, ForeColor = Theme.Muted, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ThemedButton undo = new("Undo"), addColor = new("+") { AccessibleName = "Add a color", MinimumSize = new Size(32, 28) }, removeColor = new("−") { AccessibleName = "Remove the selected color", MinimumSize = new Size(32, 28) };
    private readonly System.Windows.Forms.Timer clock = new() { Interval = 100 }; private readonly ToolTip tips = new() { AutoPopDelay = 16000, InitialDelay = 450 };
    private readonly Func<Telemetry> telemetry; private readonly DateTime started = DateTime.UtcNow;
    private readonly Stack<(List<PortSettings> Ports, string Shared)> history = new(); private DateTime lastEdit; private string lastGesture = "";
    private List<PortSettings> ports = Enumerable.Range(1, 5).Select(i => new PortSettings { Port = i }).ToList(); private ScheduledLighting schedule = ScheduledLighting.Unchanged;
    private string shared = "23D6BA"; private bool master, binding; private int selected, swatch;
    public event Action<IReadOnlyList<PortSettings>>? PortsEdited; public event Action<string>? SharedColorEdited; public event Action? ScheduleRequested;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] internal Func<DateTime, ScheduledLighting>? Schedule { get; set; }
    // What the memory search is doing, while there is nothing to show yet.
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] internal Func<string>? MemoryNotice { get; set; }

    public LightingStudio(Func<Telemetry> telemetry, Control masterSwitch, Control memorySwitch)
    {
        this.telemetry = telemetry; Dock = DockStyle.Fill; BackColor = Theme.Window; ForeColor = Theme.Text; Margin = new Padding(0); DoubleBuffered = true; Font = new Font("Segoe UI", 10);
        effects = new[] { RgbEffect.Static, RgbEffect.PaletteWave, RgbEffect.Gradient, RgbEffect.RainbowWave, RgbEffect.Comet, RgbEffect.Breathing, RgbEffect.ColorCycle, RgbEffect.Blink, RgbEffect.Temperature, RgbEffect.HeatRing }.Select(e => new EffectTile(e)).ToArray();
        scenes = LightingScenes.All.Select(s => new SceneTile(s, SceneFrame)).ToArray();
        static BufferedTableLayoutPanel Table(int columns, params RowStyle[] rows) { var t = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = columns, RowCount = rows.Length, Margin = new Padding(0) }; foreach (var r in rows) t.RowStyles.Add(r); return t; }
        static RowStyle Fixed(float height) => new(SizeType.Absolute, height); static RowStyle Rest(float share = 100) => new(SizeType.Percent, share);
        var root = Table(1, Fixed(42), Rest(44), Fixed(104), Rest(56)); root.ColumnStyles.Add(new(SizeType.Percent, 100)); root.Padding = new Padding(12, 0, 12, 10); Controls.Add(root);

        var bar = Table(2, Rest()); bar.ColumnStyles.Add(new(SizeType.Percent, 100)); bar.ColumnStyles.Add(new(SizeType.AutoSize)); root.Controls.Add(bar, 0, 0);
        var left = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0) }; masterSwitch.Margin = new Padding(4, 7, 14, 0); left.Controls.Add(masterSwitch); memorySwitch.Margin = masterSwitch.Margin; left.Controls.Add(memorySwitch); hint.Dock = DockStyle.None; hint.AutoSize = true; hint.Margin = new Padding(0, 10, 0, 0); left.Controls.Add(hint); bar.Controls.Add(left, 0, 0);
        var right = new BufferedFlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0), Anchor = AnchorStyles.Right }; var plan = new ThemedButton("Night schedule…"); plan.Click += (_, _) => ScheduleRequested?.Invoke(); right.Controls.AddRange([scope, undo, plan]); bar.Controls.Add(right, 1, 0);

        cardRow = Table(1, Rest()); root.Controls.Add(cardRow, 0, 1); BuildCards();
        var sceneGrid = Table(5, Rest(50), Rest(50)); for (int i = 0; i < 5; i++) sceneGrid.ColumnStyles.Add(new(SizeType.Percent, 20));
        for (int i = 0; i < scenes.Length; i++) { var tile = scenes[i]; sceneGrid.Controls.Add(tile, i % 5, i / 5); tile.Click += (_, _) => Edit("scene", p => LightingScenes.Apply(p, tile.Scene)); tips.SetToolTip(tile, "Use this look. Brightness, LED count and fan speed stay."); } root.Controls.Add(sceneGrid, 0, 2);

        var lower = Table(2, Rest()); lower.ColumnStyles.Add(new(SizeType.Percent, 40)); lower.ColumnStyles.Add(new(SizeType.Percent, 60)); root.Controls.Add(lower, 0, 3);
        var effectCard = new CardBox { Text = "Effect", Margin = new Padding(4), Padding = new Padding(11, 8, 11, 10) }; var effectGrid = Table(2, Enumerable.Range(0, 5).Select(_ => Rest(20)).ToArray()); effectGrid.ColumnStyles.Add(new(SizeType.Percent, 50)); effectGrid.ColumnStyles.Add(new(SizeType.Percent, 50));
        for (int i = 0; i < effects.Length; i++) { var tile = effects[i]; effectGrid.Controls.Add(tile, i % 2, i / 2); tile.Click += (_, _) => PickEffect(tile.Effect); } effectCard.Controls.Add(effectGrid); lower.Controls.Add(effectCard, 0, 0);

        var look = new CardBox { Margin = new Padding(4), Padding = new Padding(12, 8, 12, 10) }; lower.Controls.Add(look, 1, 0);
        var lookGrid = Table(2, Fixed(38), Rest()); lookGrid.ColumnStyles.Add(new(SizeType.Percent, 54)); lookGrid.ColumnStyles.Add(new(SizeType.Percent, 46)); look.Controls.Add(lookGrid);
        state.Anchor = AnchorStyles.Right; lookGrid.Controls.Add(heading, 0, 0); lookGrid.Controls.Add(state, 1, 0);
        var paint = Table(1, Fixed(38), Rest(), Fixed(30), Fixed(36)); paint.ColumnStyles.Add(new(SizeType.Percent, 100)); lookGrid.Controls.Add(paint, 0, 1);
        owner.Dock = DockStyle.Left; var paletteRow = Table(3, Rest()); paletteRow.ColumnStyles.Add(new(SizeType.Percent, 100)); paletteRow.ColumnStyles.Add(new(SizeType.AutoSize)); paletteRow.ColumnStyles.Add(new(SizeType.AutoSize)); addColor.MinimumSize = removeColor.MinimumSize = new Size(34, 30);
        paletteRow.Controls.Add(palette, 0, 0); paletteRow.Controls.Add(addColor, 1, 0); paletteRow.Controls.Add(removeColor, 2, 0);
        var source = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) }; source.Controls.Add(owner); source.Controls.Add(paletteRow); paint.Controls.Add(source, 0, 0); paint.Controls.Add(pad, 0, 1); paint.Controls.Add(quick, 0, 2); quick.Show(Quick);
        var exact = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0) }; exact.Controls.Add(new Label { Text = "Exact  #", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(3, 7, 2, 0) }); hex.Margin = new Padding(2, 4, 3, 0); exact.Controls.Add(hex); paint.Controls.Add(exact, 0, 3);
        var motion = Table(1, Fixed(54), Fixed(54), Fixed(40), Fixed(40), Rest()); motion.ColumnStyles.Add(new(SizeType.Percent, 100)); motion.Padding = new Padding(10, 0, 0, 0); lookGrid.Controls.Add(motion, 1, 1);
        motion.Controls.Add(brightness, 0, 0); motion.Controls.Add(period, 0, 1); direction.Dock = DockStyle.Left; direction.Margin = new Padding(8, 3, 3, 3); motion.Controls.Add(direction, 0, 2);
        var count = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(5, 0, 0, 0) }; count.Controls.Add(new Label { Text = "LEDs on the fan", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(3, 8, 6, 0) }); leds.Margin = new Padding(3, 5, 3, 0); count.Controls.Add(leds); ledRow = count; motion.Controls.Add(count, 0, 3);

        scope.Picked += _ => { lastGesture = ""; Bind(); }; undo.Click += (_, _) => Undo(); state.Picked += i => Edit("state", p => { p.Rgb = i == 0; p.RgbOffRequested = i == 1; }, single: i == 2);
        owner.Picked += i => { if (i == 1) Edit("owner", p => p.RgbColor = ""); else { string own = shared; Edit("owner", p => { if (p.RgbColor.Length == 0) p.RgbColor = own; }); } };
        pad.Changed += c => PickColor(c, "pad"); quick.Picked += i => PickColor(Quick[i], "quick"); palette.Picked += i => { swatch = i; Bind(); };
        addColor.Click += (_, _) => Edit("palette+", p => { if (p.RgbPalette.Count is >= 2 and < 8) p.RgbPalette.Insert(Math.Min(swatch + 1, p.RgbPalette.Count), p.RgbPalette[Math.Min(swatch, p.RgbPalette.Count - 1)]); }); removeColor.Click += (_, _) => Edit("palette-", p => { if (p.RgbPalette.Count > 2) p.RgbPalette.RemoveAt(Math.Min(swatch, p.RgbPalette.Count - 1)); });
        hex.TextChanged += (_, _) => { if (!binding && hex.Text.Trim().TrimStart('#') is { Length: 6 } text && WidgetLayout.IsColor(text)) PickColor(FrameRenderer.ParseColor(text), "hex"); }; hex.Leave += (_, _) => Bind();
        brightness.Changed += v => Edit("brightness", p => p.RgbBrightness = (int)v); period.Changed += v => Edit("period", p => p.RgbPeriodSeconds = v); direction.Picked += i => Edit("direction", p => p.RgbDirection = (RgbDirection)i); leds.ValueChanged += (_, _) => { if (!binding) Edit("leds", p => p.LedCount = (int)leds.Value); };
        tips.SetToolTip(scope, "Everything lit: changes reach every fan and memory module that is switched on, and the selected one. What is not controlled stays alone."); tips.SetToolTip(owner, "Shared color: everything that uses it changes together. Own color: only what you edit changes.");
        tips.SetToolTip(leds, "How many LEDs the fan on this port has, not how many fans. ThermalDesk cannot detect it. Too few leaves part of the ring dark."); tips.SetToolTip(state, "Not controlled leaves this light to other software. Off keeps it dark. Fan speed is never changed here.");
        tips.SetToolTip(undo, "Take back the last change on this page."); tips.SetToolTip(pad, "Click or drag to pick a color. Brightness has its own slider.");
        Theme.StyleInputs(this); clock.Tick += (_, _) => Animate(); VisibleChanged += (_, _) => { clock.Enabled = Visible; if (Visible) { Bind(); Animate(); } }; Bind();
    }

    internal void ShowProfile(IEnumerable<PortSettings> values, string sharedColor, bool masterOn)
    {
        if (WidgetLayout.IsColor(sharedColor)) shared = sharedColor.TrimStart('#').ToUpperInvariant();
        master = masterOn; ports = values.Select(p => p.Copy()).OrderBy(p => p.Port).ToList(); selected = Math.Min(selected, ports.Count - 1); BuildCards(); Bind();
    }
    // Fans share the row evenly; a memory module is slim and needs less.
    private void BuildCards()
    {
        var kinds = ports.Select(MemoryLight.IsMemory).ToArray(); if (cards.Length == kinds.Length && cardRow.Tag is bool[] before && before.SequenceEqual(kinds)) return;
        cardRow.SuspendLayout(); foreach (var old in cards) { cardRow.Controls.Remove(old); old.Dispose(); }
        cards = kinds.Select(_ => new LightCard()).ToArray(); cardRow.Tag = kinds; cardRow.ColumnStyles.Clear(); cardRow.ColumnCount = cards.Length; float whole = kinds.Sum(memory => memory ? .7f : 1);
        for (int i = 0; i < cards.Length; i++) { int index = i; cardRow.ColumnStyles.Add(new(SizeType.Percent, (kinds[i] ? 70 : 100) / whole)); cardRow.Controls.Add(cards[i], i, 0); cards[i].Click += (_, _) => SelectPort(index); }
        cardRow.ResumeLayout();
    }
    internal void ForgetHistory() { history.Clear(); undo.Enabled = false; }
    internal void SelectPort(int index) { selected = index; swatch = 0; lastGesture = ""; Bind(); }
    private bool All => scope.SelectedIndex == 1;
    private bool Targets(PortSettings p) => p == ports[selected] || All && p.Rgb;
    private double Elapsed => (DateTime.UtcNow - started).TotalSeconds;
    private LedColor[] SceneFrame(LightingScene scene) { var p = new PortSettings { LedCount = 12, RgbBrightness = 100 }; LightingScenes.Apply(p, scene); return Lighting.Frame(p, shared, .6, Warm()); }
    // Tiles explain an effect even when a sensor is missing.
    private Telemetry Warm() { var t = telemetry(); return t with { CpuTemperature = t.CpuTemperature ?? 58, GpuTemperature = t.GpuTemperature ?? 52 }; }

    private void Edit(string gesture, Action<PortSettings> change, bool single = false)
    {
        if (binding) return; Remember(gesture); var edited = new List<PortSettings>();
        foreach (int i in Enumerable.Range(0, ports.Count).Where(i => Targets(ports[i])).ToArray())
        {
            if (single && i != selected) continue; // Giving a port back to other software is never a bulk action.
            var next = ports[i].Copy(); change(next); if (Same(next, ports[i])) continue; edited.Add(next);
        }
        foreach (var next in edited) ports[ports.FindIndex(p => p.Port == next.Port)] = next;
        Bind(); if (edited.Count > 0) PortsEdited?.Invoke(edited.Select(p => p.Copy()).ToList());
    }
    private static bool Same(PortSettings a, PortSettings b) => a.Rgb == b.Rgb && a.RgbOffRequested == b.RgbOffRequested && a.LedCount == b.LedCount && a.RgbEffect == b.RgbEffect && a.RgbColor == b.RgbColor && a.RgbBrightness == b.RgbBrightness && a.RgbPeriodSeconds == b.RgbPeriodSeconds && a.RgbDirection == b.RgbDirection && a.RgbPalette.SequenceEqual(b.RgbPalette);
    private void PickEffect(RgbEffect effect) => Edit("effect", p =>
    {
        if (Lighting.UsesPalette(effect) && p.RgbPalette.Count < 2) p.RgbPalette = [p.RgbColor.Length > 0 ? p.RgbColor : shared, "AA00FF"];
        p.RgbEffect = effect; p.Rgb = true; p.RgbOffRequested = false;
    });
    private void PickColor(Color color, string gesture)
    {
        string value = LightArt.Hex(color); var effect = ports[selected].RgbEffect;
        if (Lighting.UsesPalette(effect)) Edit(gesture, p => { if (p.RgbPalette.Count > swatch) p.RgbPalette[swatch] = value; });
        else if (!Lighting.UsesColor(effect)) return;
        else if (ports[selected].RgbColor.Length > 0) Edit(gesture, p => p.RgbColor = value);
        else if (value != shared) { Remember(gesture); shared = value; Bind(); SharedColorEdited?.Invoke(value); }
    }
    // One drag is one step back.
    private void Remember(string gesture)
    {
        var now = DateTime.UtcNow; bool same = gesture == lastGesture && (now - lastEdit).TotalMilliseconds < 700; lastEdit = now; lastGesture = gesture; if (same && history.Count > 0) return;
        history.Push((ports.Select(p => p.Copy()).ToList(), shared)); if (history.Count > 100) { var keep = history.Take(50).Reverse().ToArray(); history.Clear(); foreach (var item in keep) history.Push(item); }
    }
    internal void Undo()
    {
        while (history.Count > 0)
        {
            var (before, color) = history.Pop(); var changed = before.Where(p => ports.Any(x => x.Port == p.Port && !Same(p, x))).ToList(); bool recolored = color != shared; if (changed.Count == 0 && !recolored) continue;
            lastGesture = ""; foreach (var p in changed) ports[ports.FindIndex(x => x.Port == p.Port)] = p; shared = color; Bind();
            if (recolored) SharedColorEdited?.Invoke(color); if (changed.Count > 0) PortsEdited?.Invoke(changed.Select(p => p.Copy()).ToList()); return;
        }
        Bind();
    }
    private void Bind()
    {
        if (binding) return; binding = true;
        try
        {
            var p = ports[selected]; int affected = ports.Count(Targets); bool lit = p.Rgb, uses = Lighting.UsesColor(p.RgbEffect), many = Lighting.UsesPalette(p.RgbEffect); var scene = LightingScenes.Identify(p);
            heading.Text = All && affected > 1 ? $"{affected} lights together" : PortCard.DisplayName(p); state.Select(p.Rgb ? 0 : p.RgbOffRequested ? 1 : 2);
            foreach (var tile in effects) tile.Selected = lit && tile.Effect == p.RgbEffect; foreach (var tile in scenes) tile.Selected = tile.Scene == scene;
            owner.Visible = !many; owner.Parent!.Controls[1].Visible = many; owner.Enabled = lit && uses; owner.Select(p.RgbColor.Length == 0 ? 1 : 0);
            swatch = Math.Clamp(swatch, 0, Math.Max(0, p.RgbPalette.Count - 1)); palette.Show(p.RgbPalette.Select(FrameRenderer.ParseColor), swatch); palette.Enabled = lit; addColor.Enabled = lit && p.RgbPalette.Count < 8; removeColor.Enabled = lit && p.RgbPalette.Count > 2;
            pad.Enabled = quick.Enabled = hex.Enabled = lit && (uses || many); string value = many && p.RgbPalette.Count > swatch ? p.RgbPalette[swatch] : p.RgbColor.Length > 0 ? p.RgbColor : shared; pad.Value = FrameRenderer.ParseColor(value); if (!hex.Focused || !string.Equals(hex.Text.TrimStart('#'), value.TrimStart('#'), StringComparison.OrdinalIgnoreCase)) hex.Text = value.TrimStart('#').ToUpperInvariant();
            brightness.SetValue(p.RgbBrightness); brightness.Enabled = lit; period.SetValue(p.RgbPeriodSeconds); period.Enabled = lit && Lighting.UsesPeriod(p.RgbEffect); direction.Select((int)p.RgbDirection); direction.Enabled = lit && Lighting.UsesDirection(p.RgbEffect); leds.Value = p.LedCount; leds.Enabled = Lighting.IsManaged(p); ledRow.Visible = !MemoryLight.IsMemory(p);
            undo.Enabled = history.Count > 0; Explain(); foreach (var tile in scenes) tile.Invalidate(); Animate();
        }
        finally { binding = false; }
    }
    private void Explain()
    {
        var p = ports[selected]; string notice = MemoryNotice?.Invoke() ?? ""; bool memory = MemoryLight.IsMemory(p), scheduled = schedule != ScheduledLighting.Unchanged && (schedule.BrightnessPercent < 100 || schedule.Color.Length > 0);
        string text = !master ? "Lighting control is off." : notice.Length > 0 ? notice : scheduled ? $"Night schedule is active: {schedule.Description}" : !Lighting.IsManaged(p) ? $"This {(memory ? "module" : "fan")}'s light is its own. Choose On to take over." : Lighting.UsesTemperature(p.RgbEffect) && p.Rgb ? $"Follows the temperature: {PortCard.Source(p)}." : "";
        if (hint.Text != text) hint.Text = text; var color = !master || notice.Length > 0 || scheduled ? Theme.Warning : Theme.Muted; if (hint.ForeColor != color) hint.ForeColor = color;
    }
    private void Animate()
    {
        if (!Visible || FindForm() is { WindowState: FormWindowState.Minimized }) return; double at = Elapsed; var t = telemetry(); var before = schedule; schedule = Schedule?.Invoke(DateTime.Now) ?? ScheduledLighting.Unchanged; Explain();
        for (int i = 0; i < cards.Length; i++) cards[i].Show(ports[i], Lighting.IsManaged(ports[i]) ? Lighting.OutputFrame(ports[i], shared, at, t, schedule) : null, !master, Targets(ports[i]));
        var look = ports[selected]; var warm = Warm();
        foreach (var tile in effects)
        {
            var p = new PortSettings { LedCount = 24, RgbBrightness = 100, RgbEffect = tile.Effect, RgbColor = look.RgbColor, RgbPeriodSeconds = Math.Clamp(look.RgbPeriodSeconds, 2, 6), RgbDirection = look.RgbDirection, Source = look.Source, RgbPalette = look.RgbPalette.Count >= 2 ? look.RgbPalette : [look.RgbColor.Length > 0 ? look.RgbColor : shared, "AA00FF"] };
            tile.Show(Lighting.Frame(p, shared, tile.Animated ? at : p.RgbPeriodSeconds * .42, warm));
        }
    }
    internal LightCard[] CardsForTest => cards; internal EffectTile EffectForTest(RgbEffect effect) => effects.Single(t => t.Effect == effect); internal SceneTile SceneForTest(string id) => scenes.Single(t => t.Scene.Id == id);
    internal ColorPad PadForTest => pad; internal ColorRow PaletteForTest => palette; internal SegmentedChoice ScopeForTest => scope; internal SegmentedChoice StateForTest => state; internal SegmentedChoice OwnerForTest => owner; internal TextBox HexForTest => hex; internal ValueSlider BrightnessForTest => brightness; internal ValueSlider PeriodForTest => period; internal NumericUpDown LedsForTest => leds; internal SegmentedChoice DirectionForTest => direction; internal string HintForTest => hint.Text; internal void EndGestureForTest() => lastGesture = ""; internal void AddColorForTest() => addColor.PerformClick(); internal void RemoveColorForTest() => removeColor.PerformClick();
    protected override void Dispose(bool disposing) { if (disposing) { clock.Dispose(); tips.Dispose(); } base.Dispose(disposing); }
}
