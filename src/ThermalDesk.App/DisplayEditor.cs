using ThermalDesk.Core;

namespace ThermalDesk.App;

// Everything about one LCD: what it looks like now, which layout it uses and how
// it is mounted. Every change is one step of Undo and reaches the profile at once.
internal sealed class DisplayEditor : UserControl
{
    private const string Offline = "Offline editor · hardware is opened only in a live session";
    private readonly int width, height; private readonly string title; private readonly Func<Telemetry> telemetry; private readonly LayoutShelf shelf; private readonly bool round;
    private readonly ToolTip hints = new() { AutoPopDelay = 20000, InitialDelay = 450, ShowAlways = true };
    private readonly DisplayPreview preview = new();
    private readonly ToggleSwitch enabled = new() { Text = "Use this display" }, overlay = new() { Text = "Widgets on top" }, cycle = new() { Text = "Rotate pages every" };
    private readonly SegmentedChoice content = new("What the display shows", "Widgets", "Picture or GIF", "PC screen"), mounting;
    private readonly int[] angles;
    private readonly TextBox path = new() { Dock = DockStyle.Fill, AccessibleName = "Picture or GIF file" };
    private readonly ValueSlider brightness = new("Brightness", 0, 100, v => $"{v:0}%"), frames = new("Updates per second", 1, 10, v => $"{v:0}");
    private readonly NumericUpDown cycleSeconds = new() { Minimum = 1, Maximum = 3600, Width = 64, AccessibleName = "Seconds per page" };
    private readonly Label connection = new() { Dock = DockStyle.Fill, AutoEllipsis = true, ForeColor = Theme.Muted, Text = Offline, TextAlign = ContentAlignment.MiddleCenter, UseMnemonic = false };
    private readonly ThemedButton editWidgets = new("Edit widgets…", ButtonLook.Primary), undo = new("Undo"), save = new("Save layout as…");
    private readonly BufferedFlowLayoutPanel gallery = new() { Dock = DockStyle.Fill, AutoScroll = true, Margin = new Padding(0) };
    private readonly BufferedTableLayoutPanel right; private readonly Control mediaRow; private readonly FrameRenderer thumbnails = new();
    private readonly Stack<DisplaySettings> history = new(); private DateTime lastEdit; private string lastGesture = "", galleryKey = ""; private bool binding; private DisplaySettings design;
    public event Action? SettingsChanged;

    public DisplayEditor(string title, DisplaySettings s, int width, int height, Func<Telemetry> telemetry, LayoutShelf? shelf = null)
    {
        design = s.Copy(); this.title = title; this.width = width; this.height = height; this.telemetry = telemetry; this.shelf = shelf ?? new(); round = width == height;
        Dock = DockStyle.Fill; BackColor = Theme.Window; ForeColor = Theme.Text; Margin = new Padding(0); DoubleBuffered = true; Font = new Font("Segoe UI", 10);
        mounting = round ? new("Rotation", "0°", "90°", "180°", "270°") : new("Mounting", "Wide", "Wide flipped", "Tall", "Tall flipped"); angles = round ? [0, 90, 180, 270] : [0, 180, 90, 270];
        static BufferedTableLayoutPanel Table(params RowStyle[] rows) { var t = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = rows.Length, Margin = new Padding(0) }; foreach (var r in rows) t.RowStyles.Add(r); t.ColumnStyles.Add(new(SizeType.Percent, 100)); return t; }
        static RowStyle Fixed(float value) => new(SizeType.Absolute, value); static RowStyle Rest() => new(SizeType.Percent, 100);
        static BufferedFlowLayoutPanel Row(params Control[] items) { var f = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0) }; f.Controls.AddRange(items); return f; }
        var root = Table(Rest()); root.ColumnStyles.Clear(); root.ColumnCount = 2; root.ColumnStyles.Add(new(SizeType.Absolute, 292)); root.ColumnStyles.Add(new(SizeType.Percent, 100)); Controls.Add(root);

        var card = new CardBox { Margin = new Padding(4), Padding = new Padding(12, 8, 12, 10) }; var left = Table(Fixed(32), Rest(), Fixed(40), Fixed(42)); card.Controls.Add(left); root.Controls.Add(card, 0, 0);
        left.Controls.Add(enabled, 0, 0); left.Controls.Add(preview, 0, 1); left.Controls.Add(connection, 0, 2); left.Controls.Add(Row(editWidgets, undo), 0, 3);

        right = Table(Fixed(42), Fixed(0), Rest(), Fixed(150)); root.Controls.Add(right, 1, 0);
        var head = Table(Rest()); head.ColumnStyles.Clear(); head.ColumnCount = 2; head.ColumnStyles.Add(new(SizeType.Percent, 100)); head.ColumnStyles.Add(new(SizeType.AutoSize)); head.Controls.Add(content, 0, 0); head.Controls.Add(save, 1, 0); right.Controls.Add(head, 0, 0);
        var browse = new ThemedButton("Choose file…"); var media = Table(Rest()); media.ColumnStyles.Clear(); media.ColumnCount = 2; media.ColumnStyles.Add(new(SizeType.Percent, 100)); media.ColumnStyles.Add(new(SizeType.AutoSize)); path.Margin = new Padding(6, 8, 6, 0); media.Controls.Add(path, 0, 0); media.Controls.Add(browse, 1, 0); mediaRow = media; right.Controls.Add(media, 0, 1);
        right.Controls.Add(gallery, 0, 2);
        var options = new CardBox { Margin = new Padding(4), Padding = new Padding(8, 8, 8, 6) }; var grid = Table(Fixed(40), Fixed(50), Rest()); grid.ColumnStyles.Clear(); grid.ColumnCount = 2; grid.ColumnStyles.Add(new(SizeType.Percent, 50)); grid.ColumnStyles.Add(new(SizeType.Percent, 50)); options.Controls.Add(grid); right.Controls.Add(options, 0, 3);
        var mountRow = Row(new Label { Text = round ? "Rotation" : "Mounted", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(5, 9, 6, 0) }, mounting); grid.Controls.Add(mountRow, 0, 0); grid.SetColumnSpan(mountRow, 2); grid.Controls.Add(brightness, 0, 1); grid.Controls.Add(frames, 1, 1);
        cycleSeconds.Margin = new Padding(0, 5, 4, 0); cycle.Margin = new Padding(6, 5, 4, 4); overlay.Margin = new Padding(18, 5, 4, 4); var last = Row(cycle, cycleSeconds, new Label { Text = "s", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(0, 8, 0, 0) }, overlay); grid.Controls.Add(last, 0, 2); grid.SetColumnSpan(last, 2);

        enabled.CheckedChanged += (_, _) => Edit("enabled", d => d.Enabled = enabled.Checked); content.Picked += i => Edit("content", d => d.Content = (DisplayContent)new[] { DisplayContent.Dashboard, DisplayContent.Image, DisplayContent.Screen }[i]); overlay.CheckedChanged += (_, _) => Edit("overlay", d => d.Overlay = overlay.Checked);
        path.TextChanged += (_, _) => Edit("path", d => d.MediaPath = path.Text.Trim()); brightness.Changed += v => Edit("brightness", d => d.Brightness = (int)v); frames.Changed += v => Edit("frames", d => d.FramesPerSecond = (int)v); mounting.Picked += i => Mount(angles[i]);
        cycle.CheckedChanged += (_, _) => Edit("cycle", d => d.RotateWidgetGroups = cycle.Checked); cycleSeconds.ValueChanged += (_, _) => Edit("cycleSeconds", d => d.WidgetGroupSeconds = (int)cycleSeconds.Value);
        browse.Click += (_, _) => { using var d = new OpenFileDialog { Filter = "Images|*.jpg;*.jpeg;*.png;*.gif;*.bmp" }; if (d.ShowDialog(FindForm()) == DialogResult.OK) Edit("browse", x => { x.MediaPath = d.FileName; x.Content = DisplayContent.Image; }); };
        undo.Click += (_, _) => Undo(); save.Click += (_, _) => SaveLayout(); editWidgets.Click += (_, _) => OpenDesigner(null); preview.WidgetClicked += OpenDesigner; this.shelf.Changed += ShelfChanged; VisibleChanged += (_, _) => { if (Visible) Bind(); };
        hints.SetToolTip(enabled, "ThermalDesk draws on this LCD while live control runs. Editing is safe and works offline."); hints.SetToolTip(editWidgets, "Move, resize and restyle every part. Or click a part of the picture."); hints.SetToolTip(undo, "Take back the last change of this display.");
        hints.SetToolTip(save, "Keep the current layout under your own name. It then appears first in the gallery."); hints.SetToolTip(content, "Widgets: sensor readings. Picture or GIF: a file on this PC, never uploaded. PC screen: your primary desktop, which may show private information.");
        hints.SetToolTip(path, "Local picture or GIF, up to 25 MiB. The file stays on this PC."); hints.SetToolTip(mounting, round ? "Turn the picture clockwise until it is upright." : "Choose how the panel is mounted. The gallery offers layouts for that shape."); hints.SetToolTip(frames, "1–2 is enough for temperatures and uses less CPU and USB than 10.");
        hints.SetToolTip(brightness, "Brightness of the LCD itself. Fans are not affected."); hints.SetToolTip(overlay, "Draw the widgets over a picture or the PC screen."); hints.SetToolTip(cycle, "Widgets on page 1, 2… take turns; page 0 always stays visible. Set pages in Edit widgets."); hints.SetToolTip(cycleSeconds, "Seconds per page, 1–3600.");
        Theme.StyleInputs(this); Bind();
    }
    internal bool IsOn => design.Enabled;
    internal (string Text, bool Good) Connection => connection.Text == Offline ? ("Ready · waiting for live control", false) : (connection.Text, connection.Text.StartsWith("Connected", StringComparison.OrdinalIgnoreCase) || connection.Text.StartsWith("Live", StringComparison.OrdinalIgnoreCase));
    internal DisplayPreview PreviewForTest => preview;
    private (int Width, int Height) Canvas => WidgetLayout.Canvas(design, width, height);

    private void Edit(string gesture, Action<DisplaySettings> change)
    {
        if (binding) return; var next = design.Copy(); change(next); Accept(next, gesture);
    }
    private static string Key(DisplaySettings value) => System.Text.Json.JsonSerializer.Serialize(value, Settings.JsonOptions);
    private void Accept(DisplaySettings next, string gesture)
    {
        if (Key(next) == Key(design)) { Bind(); return; }
        // One drag of a slider, or one typed path, is one step back.
        var now = DateTime.UtcNow; bool same = gesture == lastGesture && (now - lastEdit).TotalMilliseconds < 900; lastEdit = now; lastGesture = gesture;
        if (!same || history.Count == 0) { history.Push(design.Copy()); if (history.Count > 60) { var keep = history.Take(40).Reverse().ToArray(); history.Clear(); foreach (var item in keep) history.Push(item); } }
        design = next.Copy(); Bind(); SettingsChanged?.Invoke();
    }
    internal void Undo() { if (history.Count == 0) return; design = history.Pop(); lastGesture = ""; Bind(); SettingsChanged?.Invoke(); }

    // Replacing a layout keeps work that exists nowhere else, also after a restart.
    private void UseLayout(DisplaySettings next, string gesture)
    {
        try { var kept = LayoutLibrary.KeepBeforeReplacing(shelf.Items, design, width, height); if (kept.Count != shelf.Items.Count || !kept.SequenceEqual(shelf.Items)) shelf.Replace(kept); }
        catch (ArgumentException error) { if (MessageBox.Show(FindForm(), $"Your current layout could not be kept as a copy: {error.Message}\n\nReplace it anyway? Undo works until ThermalDesk closes.", title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return; }
        // Widgets chosen for a picture stay on that picture.
        if (design.Content != DisplayContent.Dashboard) { next.Content = design.Content; next.Overlay = true; }
        Accept(next, gesture);
    }
    private void Use(LayoutTile tile)
    {
        if (tile.Preset is { } preset) UseLayout(LcdPresets.Create(design, preset.Id, width, height), "layout");
        else if (tile.Saved is { } saved) UseLayout(LayoutLibrary.Apply(design, saved, width, height), "layout");
        else { var classic = design.Copy(); classic.UseCustomLayout = false; UseLayout(classic, "layout"); }
        lastGesture = "";
    }
    private void Mount(int angle)
    {
        var next = design.Copy(); var before = Canvas; next.Rotation = angle; var after = WidgetLayout.Canvas(next, width, height);
        if (before != after)
        {
            // A supplied layout has a version for the other shape; own work is scaled.
            var twin = LcdPresets.Available(width, height).FirstOrDefault(p => design.UseCustomLayout && SameAs(p) && Twin(p.Id) is { } id && LcdPresets.Available(width, height).Any(x => x.Id == id));
            if (twin is not null) { var supplied = LcdPresets.Create(next, Twin(twin.Id)!, width, height); next.Widgets = supplied.Widgets; next.BackgroundColor = supplied.BackgroundColor; }
            else if (next.Widgets.Count > 0) WidgetLayout.Reframe(next, before.Width, before.Height, after.Width, after.Height);
        }
        Accept(next, "mount"); lastGesture = "";
    }
    private static string? Twin(string id) => id.StartsWith("wide-") ? "tall-" + id[5..] : id.StartsWith("tall-") ? "wide-" + id[5..] : null;
    private bool SameAs(LcdPreset preset) { var supplied = LcdPresets.Create(design, preset.Id, width, height); return LayoutLibrary.SameLook(design, supplied.BackgroundColor, supplied.Widgets); }
    private void OpenDesigner(string? widget)
    {
        try
        {
            using var editor = new WidgetDesignerForm(title, design, width, height, telemetry, widget);
            if (editor.ShowDialog(FindForm()) == DialogResult.OK) AcceptLayout(editor.Result);
        }
        catch (Exception error) { MessageBox.Show(FindForm(), error.Message, "Widget designer", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }
    private void AcceptLayout(DisplaySettings layout) { var next = layout.Copy(); next.UseCustomLayout = true; lastGesture = ""; Accept(next, "designer"); }
    private void SaveLayout()
    {
        int number = 1; while (shelf.Items.Any(l => l.Name.Equals("My layout " + number, StringComparison.OrdinalIgnoreCase))) number++;
        using var dialog = new NameDialog("Save layout", "My layout " + number); if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
        try { SaveLayoutAs(dialog.Value); } catch (ArgumentException error) { MessageBox.Show(FindForm(), error.Message, "Save layout", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }
    internal void SaveLayoutAs(string name)
    {
        // The same name replaces the older version of that layout.
        var next = shelf.Items.Where(l => !(l.Width == l.Height == round && l.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase))).ToList(); next.Add(LayoutLibrary.Capture(design, width, height, name)); shelf.Replace(next); SettingsChanged?.Invoke();
    }
    private void DeleteLayout(SavedLayout layout)
    {
        if (MessageBox.Show(FindForm(), $"Delete the saved layout “{layout.Name}”? This cannot be undone.", "Delete layout", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        shelf.Replace(shelf.Items.Where(l => !ReferenceEquals(l, layout)).ToList()); SettingsChanged?.Invoke();
    }
    private void ShelfChanged() { if (Visible) Bind(); }

    private void Bind()
    {
        if (binding) return; binding = true;
        try
        {
            enabled.Checked = design.Enabled; overlay.Checked = design.Overlay; cycle.Checked = design.RotateWidgetGroups; cycleSeconds.Value = design.WidgetGroupSeconds; cycleSeconds.Enabled = design.RotateWidgetGroups;
            content.Select(design.Content switch { DisplayContent.Image => 1, DisplayContent.Screen => 2, _ => 0 }); if (path.Text.Trim() != design.MediaPath) path.Text = design.MediaPath; brightness.SetValue(design.Brightness); frames.SetValue(design.FramesPerSecond); mounting.Select(Array.IndexOf(angles, design.Rotation));
            bool picture = design.Content == DisplayContent.Image; if (mediaRow.Visible != picture || right.RowStyles[1].Height > 0 != picture) { mediaRow.Visible = picture; right.RowStyles[1].Height = picture ? 42 : 0; }
            overlay.Visible = design.Content != DisplayContent.Dashboard; save.Enabled = design.UseCustomLayout && design.Widgets.Count > 0; undo.Enabled = history.Count > 0;
            if (Visible && IsHandleCreated) { FillGallery(); RefreshPreview(); }
        }
        finally { binding = false; }
    }
    private static string ShortName(LcdPreset preset) => preset.Id switch { "tall-rings" => "Gauges", "tall-clock" => "Clock", "wide-ai-log" or "tall-ai-log" or "round-ai-log" => "AI log", "wide-game-log" or "tall-game-log" or "round-game-log" => "Gaming log", "wide-power" or "tall-power" or "round-power" => "Power", _ => preset.Name.Split(" · ", 2)[^1] };
    internal void RefreshPreview() => preview.Show(design, width, height, telemetry());
    // Tiles are rebuilt only when the offer changes; a click just moves the mark.
    private void FillGallery()
    {
        var shape = Canvas; var saved = LayoutLibrary.For(shelf.Items, width, height).Reverse().OrderBy(l => l.Automatic).ToList(); string key = shape + "|" + string.Join("|", saved.Select(l => l.Name + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(l)));
        if (key != galleryKey)
        {
            galleryKey = key; var sample = SampleTelemetry.Complete(telemetry()); var old = gallery.Controls.Cast<Control>().ToArray(); var tiles = new List<Control>(); var start = new DisplaySettings { Rotation = design.Rotation };
            void Add(string name, DisplaySettings look, LcdPreset? preset, SavedLayout? own)
            {
                var size = WidgetLayout.Canvas(look, width, height); look.Rotation = 0; look.Content = DisplayContent.Dashboard; using var full = thumbnails.Render(sample, look, size.Width, size.Height);
                float scale = size.Width > size.Height ? .55f : size.Width < size.Height ? .5f : .34f; var small = new Bitmap(full, (int)(size.Width * scale), (int)(size.Height * scale)); // The original is released at once.
                var tile = new LayoutTile(name, small, new(size.Width, size.Height), preset, own); tile.Click += (_, _) => Use(tile); if (own is not null) { tile.DeleteRequested += () => DeleteLayout(own); hints.SetToolTip(tile, own.Automatic ? "Kept automatically before another layout replaced it." : "Your saved layout. Delete removes it."); } tiles.Add(tile);
            }
            bool Fits(SavedLayout l) => round || l.Height > l.Width == shape.Height > shape.Width; // The other shape goes last, so rows stay even.
            foreach (var layout in saved.Where(Fits)) Add(layout.Name, LayoutLibrary.Apply(start, layout, width, height), null, layout);
            foreach (var preset in LcdPresets.Available(width, height).Where(p => round || p.Portrait == shape.Height > shape.Width)) Add(ShortName(preset), LcdPresets.Create(start, preset.Id, width, height), preset, null);
            Add("Classic", start.Copy(), null, null);
            foreach (var layout in saved.Where(l => !Fits(l))) Add(layout.Name, LayoutLibrary.Apply(start, layout, width, height), null, layout);
            gallery.SuspendLayout(); gallery.Controls.Clear(); gallery.Controls.AddRange(tiles.ToArray()); gallery.ResumeLayout(true); foreach (var tile in old) tile.Dispose();
        }
        foreach (var tile in gallery.Controls.OfType<LayoutTile>()) tile.Selected = tile.Saved is { } own ? design.UseCustomLayout && LayoutLibrary.SameLook(design, own.BackgroundColor, own.Widgets) : tile.Preset is { } preset ? design.UseCustomLayout && SameAs(preset) : !design.UseCustomLayout;
    }
    internal IReadOnlyList<LayoutTile> TilesForTest => gallery.Controls.OfType<LayoutTile>().ToList();
    internal void MountForTest(int angle) => Mount(angle); internal void ContentForTest(DisplayContent value) => Edit("content", d => d.Content = value); internal void EditForTest(Action<DisplaySettings> change) { lastGesture = ""; Edit("test", change); }

    internal int ExercisePresetsForTest(int width, int height)
    {
        int checks = 0;
        foreach (var preset in LcdPresets.Available(width, height))
        {
            var before = Read();
            var candidate = LcdPresets.Create(before, preset.Id, width, height);
            if (Read().Rotation != before.Rotation || Read().Widgets.Count != before.Widgets.Count)
                throw new InvalidOperationException("Previewing a preset modified the display.");
            checks++;
            AcceptLayout(candidate);
            var after = Read(); WidgetLayout.Validate(after, width, height);
            if (after.Rotation != candidate.Rotation || after.Widgets[0].X != candidate.Widgets[0].X ||
                after.Widgets[0].Width != candidate.Widgets[0].Width || after.Enabled != before.Enabled ||
                after.Brightness != before.Brightness || after.FramesPerSecond != before.FramesPerSecond)
                throw new InvalidOperationException("Preset acceptance reframed widgets twice or changed device controls.");
            checks++;
        }
        for (int i = 0; i < LcdPresets.Available(width, height).Count; i++) Undo();
        if (Read().Widgets.Count != 0) throw new InvalidOperationException("Undo must return to the first layout.");
        return checks + 1;
    }
    internal void UpdateConnectionStatus(string text) { if (text.StartsWith("Disabled", StringComparison.Ordinal)) text = "Switched off"; if (connection.Text != text) connection.Text = text; }
    internal int ExerciseOfflineEditorForTest()
    {
        if (!editWidgets.Enabled || !gallery.AutoScroll) throw new InvalidOperationException("Offline LCD widget editor is hidden or disabled.");
        UpdateConnectionStatus("Not detected · reconnect the device; its layout remains editable offline");
        if (!connection.Text.Contains("editable offline")) throw new InvalidOperationException("LCD connection status was not updated.");
        return 2;
    }
    public DisplaySettings Read() => design.Copy();
    public void LoadProfile(DisplaySettings value) { design = value.Copy(); history.Clear(); lastGesture = ""; Bind(); }
    protected override void Dispose(bool disposing) { if (disposing) { shelf.Changed -= ShelfChanged; hints.Dispose(); thumbnails.Dispose(); } base.Dispose(disposing); }
}

// Both displays in one place. Only the chosen one shows its controls.
internal sealed class DisplayStudio : UserControl
{
    private readonly DisplayEditor[] editors; private readonly DisplayTab[] tabs; private readonly System.Windows.Forms.Timer clock = new() { Interval = 1000 };
    public DisplayStudio(DisplayEditor panel, DisplayEditor aio)
    {
        editors = [panel, aio]; Dock = DockStyle.Fill; BackColor = Theme.Window; ForeColor = Theme.Text; Margin = new Padding(0); tabs = [new("Side panel · 480 × 128", panel), new("Pump display · round", aio)];
        var root = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Padding = new Padding(12, 0, 12, 10) }; root.ColumnStyles.Add(new(SizeType.Percent, 50)); root.ColumnStyles.Add(new(SizeType.Percent, 50)); root.RowStyles.Add(new(SizeType.Absolute, 66)); root.RowStyles.Add(new(SizeType.Percent, 100)); Controls.Add(root);
        var stage = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) }; for (int i = 0; i < 2; i++) { int index = i; root.Controls.Add(tabs[i], i, 0); stage.Controls.Add(editors[i]); tabs[i].Click += (_, _) => Open(index); } root.Controls.Add(stage, 0, 1); root.SetColumnSpan(stage, 2);
        Open(0); clock.Tick += (_, _) => Refresh(all: true); VisibleChanged += (_, _) => { clock.Enabled = Visible; if (Visible) Refresh(all: true); };
    }
    internal void Open(int index) { for (int i = 0; i < 2; i++) { tabs[i].Selected = i == index; editors[i].Visible = i == index; } }
    private void Refresh(bool all) { if (!Visible || FindForm() is { WindowState: FormWindowState.Minimized }) return; foreach (var editor in editors) if (all || editor.Visible) editor.RefreshPreview(); }
    protected override void Dispose(bool disposing) { if (disposing) clock.Dispose(); base.Dispose(disposing); }
}
