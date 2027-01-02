using ThermalDesk.Core;

namespace ThermalDesk.App;

internal sealed partial class MainForm
{
    internal int ExerciseAuditPresentationForTest(string directory)
    {
        int checks = 0;
        void Check(bool condition, string reason) { checks++; if (!condition) throw new InvalidOperationException("Main presentation: " + reason); }
        ShowOffscreenForTest();
        var tabs = Controls.OfType<TableLayoutPanel>().Single().Controls.OfType<TabControl>().Single();
        tabs.SelectedIndex = 1;
        foreach (var size in new[] { new Size(1180, 820), new Size(1104, 721) })
        {
            ClientSize = size; PerformLayout(); Application.DoEvents(); RefreshData();
            var actions = tabs.TabPages[1].Controls.OfType<TableLayoutPanel>().Single().Controls.Find("CoolingActions", true).Single();
            Check(actions.Controls.Cast<Control>().Where(c => c.Visible).All(c => c.Bottom <= actions.ClientSize.Height && c.Right <= actions.ClientSize.Width), "wrapped cooling actions fit their autosized row");
            Check(studio.Visible && !ports.Visible, "the visual editor is the default cooling view");
            Check(studio.CanvasForTest.Height >= 170 && studio.CanvasForTest.Width >= 420, $"the curve stays large enough to edit ({studio.CanvasForTest.Size})");
            using var image = new Bitmap(Width, Height); DrawToBitmap(image, new Rectangle(Point.Empty, Size));
            image.Save(Path.Combine(directory, $"cooling-summary-{size.Width}.png"));
        }
        advancedPorts.Checked = true;
        Check(ports.Visible && !studio.Visible && ports.Height >= 150 && ports.Columns.Cast<DataGridViewColumn>().All(c => c.Visible), "the table view shows every port column");
        advancedPorts.Checked = false;
        checks += ExerciseCoolingStudioForTest(directory);
        for (int i = 0; i < navigation.Length; i++)
        {
            navigation[i].PerformClick(); Application.DoEvents(); RefreshData();
            Check(ReferenceEquals(tabs.SelectedTab, navigation[i].Tag) && navigation.Count(b => b.Selected) == 1 && navigation[i].Selected, navigation[i].Text + " opens from the side bar");
            using var image = new Bitmap(Width, Height); DrawToBitmap(image, new Rectangle(Point.Empty, Size)); image.Save(Path.Combine(directory, $"page-{navigation[i].Text.ToLowerInvariant()}.png"));
        }
        tabs.SelectedIndex = 1;
        var sessionBefore = session.Text;
        applyHint = "Pending · Port 2: invalid curve"; applyFailed = true; RefreshData();
        Check(session.Text == sessionBefore && profileStatus.Text.Contains("Port 2"), "validation does not replace run status");
        Check(attentionOpensCooling && attention.Visible, "pending field has a visible corrective action");
        startupWarning = "Recovered profile"; RefreshData();
        Check(!attentionOpensCooling && attention.Text.Contains("diagnostics"), "recovery action matches its diagnostics destination");
        startupWarning = "";
        Directory.CreateDirectory(configPath); // An occupied destination must fail without losing the accepted in-memory profile.
        try { poll.Value = 4; ApplyPendingSettings(); }
        finally { Directory.Delete(configPath); }
        Check(!attentionOpensCooling && profileStatus.Text.Contains("NOT SAVED"), "persistence failure is distinct from an unapplied setting");
        Check(settings.PollSeconds == 4 && persistenceFailed, "failed persistence preserves the accepted in-memory configuration");
        ApplyPendingSettings();
        Check(!persistenceFailed && !applyFailed && File.Exists(configPath), "correcting the destination clears the persistence failure");
        return checks;
    }
    private int ExerciseCoolingStudioForTest(string directory)
    {
        int checks = 0; void Check(bool condition, string reason) { checks++; if (!condition) throw new InvalidOperationException("Cooling page: " + reason); }
        var original = ports.Rows.Cast<DataGridViewRow>().Select(ReadPort).ToList();
        foreach (var p in original) { var fan = p.Copy(); fan.Role = PortRole.Fan; fan.Mode = ControlMode.Curve; fan.Source = TemperatureSource.Cpu; fan.Curve = [new(30, 30), new(50, 40), new(70, 50), new(90, 70)]; fan.RgbColor = "112233"; AcceptPortEditorResult(PortRow(fan.Port), fan); }
        PortSettings Saved(int port) => ReadSettings().Ports.Single(p => p.Port == port); var canvas = studio.CanvasForTest; studio.SelectPort(1);
        var start = canvas.PointForTest(1); canvas.MouseDownForTest(start); canvas.MouseMoveForTest(new(start.X + 30, start.Y - 30), MouseButtons.Left); canvas.Capture = false;
        var moved = Saved(2).Curve[1]; Check(moved.Temperature > 50 && moved.Duty > 40 && moved.Temperature % 1 == 0 && moved.Duty % 1 == 0, "dragging a point edits the profile in whole units");
        Check(Saved(1).Curve[1] == new CurvePoint(50, 40), "only the selected fan changes"); Check(Saved(2).RgbColor == "112233", "curve edits keep lighting");
        canvas.KeyForTest(Keys.Up); Check(Saved(2).Curve[1].Duty == moved.Duty + 1, "arrow keys move the selected point by one");
        studio.EndGestureForTest(); var empty = new Point(canvas.PointForTest(2).X - 30, canvas.PointForTest(2).Y - 60); canvas.DoubleClickForTest(empty); Check(Saved(2).Curve.Count == 5, "double-click adds a point");
        Check(Saved(2).Curve.Zip(Saved(2).Curve.Skip(1)).All(p => p.Second.Temperature > p.First.Temperature), "added points stay ordered");
        canvas.MouseDownForTest(canvas.PointForTest(canvas.SelectedPoint), MouseButtons.Right); Check(Saved(2).Curve.Count == 4, "right-click removes a point");
        studio.CopyToAllForTest(); Check(ReadSettings().Ports.All(p => p.Curve.SequenceEqual(Saved(2).Curve) && p.RgbColor == "112233"), "one curve can be used for all fans");
        studio.Undo(); Check(Saved(1).Curve[1] == new CurvePoint(50, 40) && Saved(2).Curve[1].Duty == moved.Duty + 1, "undo takes back one step");
        studio.EndGestureForTest(); studio.PickModeForTest(1); Check(Saved(2).Mode == ControlMode.Fixed, "fixed speed is one click"); studio.Undo(); Check(Saved(2).Mode == ControlMode.Curve, "undo restores the mode");
        var tooClose = Saved(2); studio.SelectPort(0); var crossing = canvas.PointForTest(1); canvas.MouseDownForTest(crossing); canvas.MouseMoveForTest(new(canvas.Width, crossing.Y), MouseButtons.Left); canvas.Capture = false;
        Check(Saved(1).Curve[1].Temperature == 69, "a point cannot be dragged past its neighbour");
        studio.EditDelayForTest(9); Check(ReadSettings().Response.RiseDelaySeconds == 9, "reaction settings reach the profile"); studio.EditDelayForTest(4);
        engine.Start(ReadSettings(), false); Thread.Sleep(80); RefreshData(); studio.SelectPort(1); canvas.Select(2);
        studio.UpdateLive(port => port == 4 ? new(1811, 100, 88, 100, "Emergency cooling · CPU 89.0 °C over 88 °C") : new(900 + port * 23, 43, 43, port == 3 ? 52 : 43, port == 3 ? "Curve · 62.0 °C · filtering short peak" : "Curve · 54.0 °C"));
        Application.DoEvents(); using (var image = new Bitmap(Width, Height)) { DrawToBitmap(image, new Rectangle(Point.Empty, Size)); image.Save(Path.Combine(directory, "cooling-live.png")); }
        Task.Run(async () => await engine.Stop()).GetAwaiter().GetResult();
        foreach (var p in original) AcceptPortEditorResult(PortRow(p.Port), p); studio.ForgetHistory(); studio.SelectPort(0); return checks;
    }
}
