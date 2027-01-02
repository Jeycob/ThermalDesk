using System.Buffers.Binary;
using System.Text;
using ThermalDesk.Core;

try
{
if (args.Contains("--verify-error-reporting")) throw new InvalidOperationException("Intentional test-runner error-reporting check.");
int tests = 0;
void Check(bool value, string name) { tests++; if (!value) throw new Exception("FAILED: " + name); }
void Throws(Action a, string name) { try { a(); } catch (ArgumentException) { Check(true, name); return; } throw new Exception("FAILED: " + name); }
var now = DateTimeOffset.UtcNow;
Telemetry Tele(double? c = 50, double? g = 40) => new(now, c, g, 10, 5, 30);
var port = new PortSettings { Port = 1, Mode = ControlMode.Curve, Role = PortRole.Fan };
var safety = new FanSafety();
Check(safety.Evaluate(port, Tele(), now, 2).Duty == 50, "curve interpolation");
Check(safety.Evaluate(port, Tele(96), now, 2).Duty == 100, "CPU critical immediate");
Check(safety.Evaluate(port, Tele(40, 96), now, 2).Duty == 100, "GPU critical immediate");
Check(safety.Evaluate(port, Tele(null), now, 2).Duty is null, "missing CPU releases control, not forced 100%");
Check(safety.Evaluate(port, Tele(double.NaN), now, 2).Duty is null, "NaN CPU releases control");
Check(safety.Evaluate(port, Tele(0), now, 2).Duty is null, "zero CPU sensor sentinel");
Check(safety.Evaluate(port, Tele(-5), now, 2).Duty is null, "implausible CPU sensor");
Check(safety.Evaluate(port, Tele(40, double.PositiveInfinity), now, 2).Duty is null, "invalid max-source GPU");
Check(safety.Evaluate(port, Tele() with { Time = now.AddSeconds(-6) }, now, 2).Duty is null, "stale data releases without a full-speed command");
Check(safety.Evaluate(port, Tele() with { Time = now.AddSeconds(10) }, now, 2).Duty is null, "future data rejected");
Check(!FanSafety.IsCritical(Tele(150), now), "implausible sentinel cannot force emergency duty on close");
Check(!FanSafety.IsCritical(Tele(96) with { Time = now.AddSeconds(-6) }, now), "stale hot sample cannot force emergency duty on close");
Check(!FanSafety.IsCritical(Tele(96) with { Time = now.AddSeconds(2) }, now), "future hot sample cannot force emergency duty on close");
Check(FanSafety.IsCritical(Tele(null, 96), now), "valid fresh GPU overheat is a real emergency even if CPU is unavailable");
port.Mode = ControlMode.Fixed; port.FixedDuty = 30; port.Role = PortRole.Pump; safety.Reset();
Check(safety.Evaluate(port, Tele(), now, 2).Duty == 60, "pump hard minimum");
Check(safety.Evaluate(port, Tele(null), now, 2).Duty is null, "fixed-mode CPU missing releases control");
port.Role = PortRole.Fan; port.FixedDuty = 70; safety.Reset();
Check(safety.Evaluate(port, Tele(), now, 2).Duty == 70, "fixed duty");
port.FixedDuty = 40;
var ramp = safety.Evaluate(port, Tele(), now, 2);
Check(ramp.Duty == 64, "slow downward ramp");
Check(ramp.TargetDuty == 40, "final requested target remains visible during the downward ramp");
Check(new FanSafety().Evaluate(port, Tele(96), now, 2).TargetDuty == 100, "real critical response exposes the emergency target");
Check(new FanSafety().Evaluate(port, Tele(null), now, 2).TargetDuty is null, "missing sensor does not invent a target");
port.FixedDuty = 90;
Check(safety.Evaluate(port, Tele(), now, 2).Duty == 90, "immediate upward response");
port.Mode = ControlMode.Preserve; port.Role = PortRole.Unknown;
Check(safety.Evaluate(port, Tele(100), now, 2).Duty is null, "preserve never writes even at critical temperature");
port = new() { Port = 1, Role = PortRole.Fan, Mode = ControlMode.Curve, Source = TemperatureSource.Cpu };
safety.Reset(); var initial = safety.Evaluate(port, Tele(60), now, 2).Duty;
Check(safety.Evaluate(port, Tele(59), now, 2).Duty == initial, "2 degree downward hysteresis");
Check(safety.Evaluate(port, Tele(50), now, 2).Duty < initial, "hysteresis release");
// Replay temperature spikes and sustained load for every selectable source.
foreach (var source in Enum.GetValues<TemperatureSource>())
{
    var quietPort = new PortSettings { Port = 1, Role = PortRole.Fan, Mode = ControlMode.Curve, Source = source, MinimumDuty = 30, Curve = [new(40, 30), new(80, 90)] };
    var quiet = new FanSafety();
    FanDecision At(double cpu, double gpu, double second, double interval = 2) => quiet.Evaluate(quietPort, Tele(cpu, gpu) with { Time = now.AddSeconds(second) }, now.AddSeconds(second), interval);
    double hotCpu = source == TemperatureSource.Gpu ? 40 : 80;
    double hotGpu = source == TemperatureSource.Cpu ? 40 : 80;
    Check(At(40, 40, 0).Duty == 30, source + " initial curve duty");
    Check(At(hotCpu, hotGpu, 2).Duty == 30, source + " first high sample does not accelerate fans");
    Check(At(hotCpu, hotGpu, 4).Duty == 30, source + " two-second peak stays quiet");
    Check(At(40, 40, 5, 1).Duty == 30, source + " three-second peak ends without a duty increase");
    Check(At(hotCpu, hotGpu, 6, 1).Duty == 30, source + " separate peaks do not accumulate delay credit");
    Check(At(hotCpu, hotGpu, 10).Duty == 30, source + " four-second hold before ramp");
    var rising = At(hotCpu, hotGpu, 12);
    Check(rising.Duty == 36 && rising.TargetDuty == 90, source + " sustained heat ramps six points in two seconds while target stays visible");
    Check(At(hotCpu, hotGpu, 14).Duty == 42, source + " sustained heat continues a bounded gradual ramp");
    Check(At(40, 40, 16).Duty == 36, source + " peak ending during ramp starts the normal slow reduction");
    Check(At(hotCpu, hotGpu, 18).Duty == 36, source + " new spike starts a fresh hold");
    Check(At(96, 40, 19, 1).Duty == 100, source + " CPU critical bypasses peak filter immediately");
    quiet.Reset(); At(40, 40, 20); At(hotCpu, hotGpu, 22);
    Check(At(40, 96, 23, 1).Duty == 100, source + " GPU critical bypasses peak filter immediately");
    quiet.Reset(); At(40, 40, 24);
    quietPort.MinimumDuty = 60;
    Check(At(40, 40, 26).Duty == 60, source + " raising the configured minimum is never delayed below the floor");
    quietPort.MinimumDuty = 30; quietPort.Role = PortRole.Pump; quiet.Reset(); At(40, 40, 28);
    Check(At(hotCpu, hotGpu, 30).Duty == 90, source + " pump cooling increases are never delayed");
}
// A brief boost spike must not walk the curve target up in one sample: the
// bounded held climb plus the short-peak hold keep the duty quiet, sustained
// heat still ramps, and the duty settles back after the spike. The replay uses
// the real control cadence (one evaluation every two seconds).
var spike = new FanSafety();
var spikePort = new PortSettings { Port = 1, Role = PortRole.Fan, Mode = ControlMode.Curve, Source = TemperatureSource.Cpu, MinimumDuty = 30, Curve = [new(40, 30), new(80, 90)] };
FanDecision SpikeAt(double cpu, double second) => spike.Evaluate(spikePort, Tele(cpu) with { Time = now.AddSeconds(second) }, now.AddSeconds(second), 2);
var spikeOnset = SpikeAt(45, 0);
Check(spikeOnset.Duty == 38 && spikeOnset.TargetDuty == 38, "spike replay starts at the quiet baseline");
var spiked = SpikeAt(75, 2);
Check(spiked.TargetDuty == 83, "the raw spike stays visible as the target while the command stays at baseline");
Check(spiked.Duty == 38, "the bounded rise still waits behind the short-peak hold");
Check(SpikeAt(45, 4).Duty == 38 && SpikeAt(45, 6).Duty == 38 && SpikeAt(45, 8).Duty == 38, "the spike decays back while the hold limits the duty");
Check(SpikeAt(75, 10).Duty == 38 && SpikeAt(75, 12).Duty == 38, "a second peak restarts the hold instead of adding credit");
Check(SpikeAt(75, 14).Duty == 38 && SpikeAt(75, 16).Duty == 44, "sustained heat ramps on the bounded schedule");
Check(SpikeAt(75, 18).Duty == 50 && SpikeAt(75, 20).Duty == 56, "the bounded climb keeps feeding the command upwards");
Check(SpikeAt(75, 22).Duty == 62 && SpikeAt(75, 24).Duty == 68, "the commanded duty keeps following the bounded climb");
Check(SpikeAt(75, 26).Duty == 74, "sustained heat keeps climbing while the held temperature catches up");
for (double second = 28; second <= 48; second += 2) SpikeAt(45, second);
Check(SpikeAt(45, 50).Duty == 38, "post-spike duty settles back to baseline");
var corePeak = new FanSafety();
corePeak.Evaluate(port, Tele(40), now, 2);
Check(corePeak.Evaluate(port, Tele(60) with { CpuMaximumTemperature = 96 }, now, 2).Duty == 100, "hot CPU core bypasses peak filtering even if aggregate CPU is cooler");
var settings = new Settings(); settings.Validate(); Check(!settings.CoolingEnabled && !settings.Panel.Enabled && !settings.Aio.Enabled, "all writes default off");
Throws(settings.ValidateLiveSelection, "empty live session rejected");
settings.Aio.Enabled = true; settings.ValidateLiveSelection(); Check(true, "explicit LCD is a valid live selection"); settings.Aio.Enabled = false;
settings.CoolingEnabled = true; Throws(settings.Validate, "arming requires wiring and configured port");
settings.CoolingWiringConfirmed = true; settings.Ports[0].Mode = ControlMode.Curve; Throws(settings.Validate, "unknown port role rejected");
settings.Ports[0].Role = PortRole.Fan; settings.Validate(); Check(true, "valid armed profile");
settings.Ports[0].Curve = [new(50, 50), new(40, 60)]; Throws(settings.Validate, "unsorted curve rejected");
settings = new(); settings.Ports[0].Curve = [new(20, 30), new(30, 30), new(40, 33), new(50, 30), new(60, 30), new(70, 42), new(80, 59), new(90, 100), new(100, 100)]; settings.Validate(); Check(true, "TT custom dip preserved without sorting duty values");
settings = new(); settings.Ports[1].Port = 1; Throws(settings.Validate, "duplicate port rejected");
settings = new(); settings.PollSeconds = 11; Throws(settings.Validate, "bounded polling");
settings = new(); settings.Panel.Rotation = 42; Throws(settings.Validate, "invalid rotation rejected");
settings = new(); settings.Panel.FramesPerSecond = 50; Throws(settings.Validate, "unbounded FPS rejected");
settings = new(); settings.RgbEnabled = true; Throws(settings.Validate, "RGB requires explicit selected port");
settings = new(); var copy = settings.Copy(); copy.Ports[0].MinimumDuty = 80; Check(settings.Ports[0].MinimumDuty == 35, "deep copy isolates session settings");
var path = Path.Combine(Path.GetTempPath(), "thermaldesk-tests-" + Guid.NewGuid().ToString("N"), "profile.json");
try { SettingsStore.Save(path, settings); var read = SettingsStore.Load(path); Check(read.Ports.Count == 5 && !read.CoolingEnabled, "atomic profile roundtrip"); }
finally { File.Delete(path); Directory.Delete(Path.GetDirectoryName(path)!); }
var random = new Random(9042);
foreach (int length in new[] { 4, 1016, 1017, 1020, 1021, 5000, 200000 })
{
    var jpeg = new byte[length]; random.NextBytes(jpeg); jpeg[0] = 255; jpeg[1] = 216; jpeg[^2] = 255; jpeg[^1] = 217;
    var panel = Protocols.PanelJpeg(jpeg);
    Check(panel.All(p => p.Length == 1025 && p[0] == 0 && p[1] == 8), $"panel lengths {length}");
    Check(panel[0][2] == panel.Count && panel[0][4] == 128, $"panel first header {length}");
    Check(panel.SelectMany(p => p.Skip(5)).Take(length).SequenceEqual(jpeg), $"panel reconstruction {length}");
    var aio = Protocols.AioJpeg(jpeg);
    Check(aio.All(p => p.Length == 1024 && p[0] == 2 && p[1] == 9), $"AX lengths {length}");
    Check(aio[^1][3] == 1 && aio.Take(aio.Count - 1).All(p => p[3] == 0), $"AX last flag {length}");
    Check(aio.SelectMany(p => p.Skip(8).Take(BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(4)))).SequenceEqual(jpeg), $"AX reconstruction {length}");
    Check(aio.Select((p, i) => BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(6)) == i).All(x => x), $"AX sequence {length}");
}
Throws(() => Protocols.PanelJpeg([0, 0, 0, 0]), "bad JPEG rejected");
var oversized = new byte[260101]; oversized[0] = 255; oversized[1] = 216; oversized[^2] = 255; oversized[^1] = 217;
Throws(() => Protocols.PanelJpeg(oversized), "panel packet count overflow rejected");
var fw = new byte[64]; fw[0] = 10; Encoding.ASCII.GetBytes("1.0.5.4").CopyTo(fw, 6);
Check(Protocols.IsAxFirmware(fw), "known AX firmware shape"); fw[0] = 11; Check(!Protocols.IsAxFirmware(fw), "unknown firmware refused");
var info = new byte[64]; info[0] = 7; BinaryPrimitives.WriteUInt16LittleEndian(info.AsSpan(7), 480); BinaryPrimitives.WriteUInt16LittleEndian(info.AsSpan(9), 480);
Check(Protocols.AxSize(info) == (480, 480), "AX resolution decoded");
var rgb = Protocols.Rgb(5, 62, "123456"); Check(rgb.Length == 193 && rgb[3] == 5 && rgb[4] == 0x24 && rgb[5] == 0x34 && rgb[6] == 0x12 && rgb[7] == 0x56, "RGB packet / GRB order");
Throws(() => Protocols.Rgb(1, 63, "FFFFFF"), "RGB overflow rejected");
Throws(() => Protocols.SetDuty(1, 0), "zero duty cannot be sent");
Throws(() => Protocols.SetDuty(6, 100), "invalid port rejected");
var duty = Protocols.SetDuty(2, 80); Check(duty[1] == 0x32 && duty[2] == 0x51 && duty[3] == 2 && duty[4] == 1 && duty[5] == 80, "duty command");
var reply = new byte[] { 0, 0x33, 0x51, 2, 0, 80, 0x34, 0x12 }; Check(Protocols.ParseFan(reply, 2).Rpm == 0x1234, "RPM little endian");
Throws(() => Protocols.ParseFan(reply, 3), "cross-port reply refused"); reply[1] = 0; Throws(() => Protocols.ParseFan(reply, 2), "unrelated reply refused");
foreach (var physical in new[] { (480, 128), (480, 480) })
foreach (int rotation in new[] { 0, 90, 180, 270 })
{
    var display = new DisplaySettings { UseCustomLayout = true, Rotation = rotation };
    var size = WidgetLayout.Canvas(display, physical.Item1, physical.Item2);
    display.Widgets = WidgetLayout.Defaults(size.Width, size.Height);
    WidgetLayout.Validate(display, physical.Item1, physical.Item2); Check(true, $"valid widget template {physical} rotation {rotation}");
    var saved = display.Copy(); saved.Widgets[0].TextTemplate = "changed";
    Check(display.Widgets[0].TextTemplate != "changed", "widget deep copy");
}
var widgets = new DisplaySettings { UseCustomLayout = true, Widgets = WidgetLayout.Defaults(480, 480) };
var widget = widgets.Widgets[2]; widget.ValueFormat = "0.0";
Check(WidgetLayout.Format(widget, Tele(52.25)) == "52.3 °C", "numeric widget format uses invariant culture");
Check(WidgetLayout.Format(widget, Tele(null)) == "— °C", "missing sensor placeholder");
Check(WidgetLayout.Format(widget, Tele(double.NaN)) == "— °C", "NaN never displayed as a reading");
widget.Source = WidgetSource.FanRpm; widget.Port = 2; widget.TextTemplate = "Fan {value}"; widget.ValueFormat = "0";
Check(WidgetLayout.Format(widget, Tele() with { Fans = [new(2, 1234, 60)] }) == "Fan 1234", "fan port source binding");
Check(WidgetLayout.Format(widget, Tele()) == "Fan —", "missing fan placeholder");
widget.Source = WidgetSource.GpuHotSpotTemperature;
Check(WidgetLayout.Format(widget, Tele() with { GpuHotSpotTemperature = 83 }) == "Fan 83", "hotspot is a separate display source");
widget.Source = WidgetSource.Text; widget.TextTemplate = "literal {value}";
Check(WidgetLayout.Format(widget, Tele()) == "literal {value}", "text source never evaluates placeholders");
widget.Source = WidgetSource.Clock; widget.TextTemplate = "{value}"; widget.ValueFormat = "HH:mm:ss";
Check(WidgetLayout.Format(widget, Tele()) == now.LocalDateTime.ToString("HH:mm:ss"), "clock uses snapshot time");
widget.Width = 481; Throws(() => WidgetLayout.Validate(widgets, 480, 480), "off-canvas geometry rejected"); widget.Width = 360;
widget.Foreground = "not-a-color"; Throws(() => WidgetLayout.Validate(widgets, 480, 480), "bad widget color rejected"); widget.Foreground = "FFFFFF";
widget.FontSize = float.PositiveInfinity; Throws(() => WidgetLayout.Validate(widgets, 480, 480), "infinite font rejected"); widget.FontSize = 36;
widget.Port = 6; Throws(() => WidgetLayout.Validate(widgets, 480, 480), "invalid source port rejected"); widget.Port = 1;
widget.ValueFormat = "%"; Throws(() => WidgetLayout.Validate(widgets, 480, 480), "invalid clock format rejected"); widget.ValueFormat = "HH:mm:ss";
widgets.Widgets[1].Id = widget.Id; Throws(() => WidgetLayout.Validate(widgets, 480, 480), "duplicate widget ID rejected"); widgets.Widgets[1].Id = Guid.NewGuid().ToString("N");
widgets.Widgets = Enumerable.Range(0, 41).Select(_ => new LcdWidget()).ToList(); Throws(() => WidgetLayout.Validate(widgets, 480, 480), "widget count bounded");
var rotated = new DisplaySettings { Widgets = WidgetLayout.Defaults(480, 128), Rotation = 90 };
WidgetLayout.Reframe(rotated, 480, 128, 128, 480); WidgetLayout.Validate(rotated, 480, 128); Check(true, "rotation reframes widgets into portrait canvas");
settings = new(); settings.Aio = new() { UseCustomLayout = true, Widgets = WidgetLayout.Defaults(480, 480) };
try
{
    SettingsStore.Save(path, settings); var roundtrip = SettingsStore.Load(path);
    Check(roundtrip.Aio.Widgets.Count == 7 && roundtrip.Aio.UseCustomLayout && roundtrip.Panel.Widgets.Count == 0, "independent LCD widget profile roundtrip");
    roundtrip.Aio.Widgets[0].Foreground = "112233";
    Check(settings.Aio.Widgets[0].Foreground != "112233", "roundtrip isolates widget edits");
}
finally { File.Delete(path); Directory.Delete(Path.GetDirectoryName(path)!); }
var lightPort = new PortSettings { Port = 1, LedCount = 12, RgbBrightness = 100, RgbColor = "FF0000" };
Check(Lighting.Frame(lightPort, "FFFFFF", 0, Tele()).All(c => c == new LedColor(255, 0, 0)), "static RGB frame");
lightPort.RgbBrightness = 50; Check(Lighting.Frame(lightPort, "FFFFFF", 0, Tele())[0].Red == 128, "brightness scaling"); lightPort.RgbBrightness = 100;
lightPort.RgbEffect = RgbEffect.Blink; Check(Lighting.Frame(lightPort, "FFFFFF", 3, Tele()).All(c => c == new LedColor(0, 0, 0)), "blink off phase");
lightPort.RgbEffect = RgbEffect.Breathing; Check(Lighting.Frame(lightPort, "FFFFFF", 0, Tele())[0].Red < Lighting.Frame(lightPort, "FFFFFF", 2, Tele())[0].Red, "breathing waveform");
lightPort.RgbEffect = RgbEffect.RainbowWave; Check(Lighting.Frame(lightPort, "FFFFFF", 0, Tele()).Distinct().Count() > 6, "rainbow addresses individual LEDs");
lightPort.RgbEffect = RgbEffect.Temperature; lightPort.Source = TemperatureSource.Cpu;
Check(Lighting.Frame(lightPort, "FFFFFF", 0, Tele(85))[0] == new LedColor(255, 0, 0), "critical RGB indication");
Check(Lighting.Frame(lightPort, "FFFFFF", 0, Tele(null))[0] == new LedColor(255, 160, 0), "missing sensor lighting is amber");
lightPort.RgbEffect = RgbEffect.PaletteWave; lightPort.LedCount = 4; lightPort.RgbPalette = ["FF0000", "0000FF"];
var gradient = Lighting.Frame(lightPort, "FFFFFF", 0, Tele());
Check(gradient.SequenceEqual(new LedColor[] { new(255, 0, 0), new(128, 0, 128), new(0, 0, 255), new(128, 0, 128) }), "palette interpolates and closes the LED ring smoothly");
var forward = Lighting.Frame(lightPort, "FFFFFF", 1, Tele());
lightPort.RgbDirection = RgbDirection.Reverse;
Check(forward.SequenceEqual(Lighting.Frame(lightPort, "FFFFFF", -1, Tele())), "reverse direction mirrors animation time");
Check(!forward.SequenceEqual(Lighting.Frame(lightPort, "FFFFFF", 1, Tele())), "wave direction changes movement");
Check(gradient.SequenceEqual(Lighting.Frame(lightPort, "FFFFFF", 4, Tele())), "palette wave is periodic");
lightPort.RgbBrightness = 0; Check(Lighting.Frame(lightPort, "FFFFFF", 1, Tele()).All(c => c == new LedColor(0, 0, 0)), "palette obeys zero brightness");
lightPort.RgbBrightness = 100; lightPort.LedCount = 12;
var paletteCopy = lightPort.Copy(); paletteCopy.RgbPalette[0] = "00FF00";
Check(lightPort.RgbPalette[0] == "FF0000", "copied palettes are independent");
foreach (var invalidPalette in new List<string>[] { [], ["FFFFFF"], ["nothex", "FFFFFF"], ["", "FFFFFF"], Enumerable.Repeat("FFFFFF", 9).ToList() })
{
    var invalid = lightPort.Copy(); invalid.RgbPalette = invalidPalette;
    Throws(() => Lighting.Frame(invalid, "FFFFFF", 0, Tele()), "invalid palette rejected before RGB frame");
    var invalidSettings = new Settings(); invalidSettings.Ports[0] = invalid;
    Throws(invalidSettings.Validate, "invalid palette profile rejected");
}
var invalidDirection = lightPort.Copy(); invalidDirection.RgbDirection = (RgbDirection)42;
Throws(() => Lighting.Frame(invalidDirection, "FFFFFF", 0, Tele()), "invalid direction rejected");
var legacyPort = System.Text.Json.JsonSerializer.Deserialize<PortSettings>("{\"Port\":1,\"RgbEffect\":\"Static\"}", Settings.JsonOptions)!;
Check(legacyPort.RgbPalette.Count == 0 && legacyPort.RgbDirection == RgbDirection.Forward, "old profiles keep legacy default lighting");
foreach (var effect in Enum.GetValues<RgbEffect>())
{
    lightPort.RgbEffect = effect;
    for (int i = 0; i < 50; i++)
    {
        var colors = Lighting.Frame(lightPort, "FFFFFF", i * .2, Tele());
        Check(colors.Length == 12, $"bounded RGB frame {effect}");
        var packet = Protocols.RgbFrame(1, colors); Check(packet.Length == 193 && packet[4] == 0x24 && packet[5] == colors[0].Green && packet[6] == colors[0].Red, "RGB protocol GRB order");
    }
}
lightPort.RgbPeriodSeconds = 0; Throws(() => Lighting.Frame(lightPort, "FFFFFF", 0, Tele()), "zero RGB period rejected");
Throws(() => Protocols.RgbFrame(0, [new(1, 2, 3)]), "RGB port zero rejected");
settings = new(); settings.Ports[0].RgbPeriodSeconds = double.NaN; Throws(settings.Validate, "NaN RGB profile rejected");
settings = new(); settings.Ports[0].RgbColor = "GGGGGG"; Throws(settings.Validate, "invalid RGB profile color rejected");
settings = new(); settings.StartLiveAtSignIn = true; settings.Validate(); Check(true, "idle profile preserves startup intent");
Throws(settings.ValidateLiveSelection, "empty profile cannot start hardware control");
settings.Aio.Enabled = true; settings.Validate(); Check(true, "explicit saved LCD startup profile validates without enabling fans");
var portCopy = settings.Ports[0].Copy(); portCopy.RgbEffect = RgbEffect.RainbowWave; portCopy.Curve[0] = new(20, 30); Check(settings.Ports[0].Curve[0].Temperature == 30 && settings.Ports[0].RgbEffect == RgbEffect.Static, "port editor works on independent data");
var backlog = new Queue<byte[]>();
for (int i = 0; i < 40; i++) backlog.Enqueue([0, 0x32, i % 2 == 0 ? (byte)0x52 : (byte)0x51, 1, 0, 90]);
backlog.Enqueue([0, 0x33, 0x51, 2, 0, 40, 10, 0]); // Wrong port is not a match.
backlog.Enqueue([0, 0x33, 0x51, 1, 0, 101, 10, 0]); // Invalid duty is not telemetry.
backlog.Enqueue([0, 0x33, 0x51, 1, 0, 60, 0x34, 0x12]);
int skipped = 0;
var freshFan = FanResponseReader.Read(_ => backlog.Dequeue(), 1, n => skipped = n);
Check(freshFan.Rpm == 0x1234 && skipped == 42 && backlog.Count == 0, "RGB/SET acknowledgement backlog is skipped until the complete telemetry header matches");
int noiseReads = 0; bool noiseBounded = false;
try { FanResponseReader.Read(_ => { noiseReads++; return [0, 0x32, 0x52, 1]; }, 1); }
catch (IOException) { noiseBounded = true; }
Check(noiseBounded && noiseReads == 128, "noisy endpoint has a hard packet budget");
bool timeoutReported = false;
try { FanResponseReader.Read(_ => throw new TimeoutException(), 1); }
catch (IOException e) { timeoutReported = e.Message.Contains("port 1"); }
Check(timeoutReported, "timeout becomes an actionable fault, never fake zero telemetry");
var presetPort = new PortSettings { Port = 1, Role = PortRole.Fan, MinimumDuty = 40 };
FanPresets.Apply(presetPort, FanPreset.Silent); Check(FanPresets.Identify(presetPort) == FanPreset.Silent && presetPort.MinimumDuty == 40, "Silent retains user safety minimum");
FanPresets.Apply(presetPort, FanPreset.Full); Check(presetPort.Mode == ControlMode.Fixed && presetPort.FixedDuty == 100, "Full requests 100%");
FanPresets.Apply(presetPort, FanPreset.Custom); Check(presetPort.Mode == ControlMode.Curve, "Custom exposes curve");
Check(presetPort.Curve.SequenceEqual(new PortSettings().Curve), "Custom restores the original curve after Silent and Full");
Throws(() => FanPresets.Apply(new PortSettings(), FanPreset.Silent), "preset cannot infer unknown wiring");
presetPort.Role = PortRole.Pump; FanPresets.Apply(presetPort, FanPreset.Silent); Check(presetPort.MinimumDuty >= 60, "Silent never bypasses pump floor");
var gaugeDisplay = new DisplaySettings { Widgets = WidgetLayout.Defaults(480, 480) };
var importedCurve = TtCurveImporter.Parse("30,30,33,30,30,42,59,100,100");
Check(importedCurve.Count == 9 && importedCurve[2] == new CurvePoint(40,33) && importedCurve[3] == new CurvePoint(50,30) && importedCurve[^1] == new CurvePoint(100,100), "TT nine points preserve temperature grid and dip exactly");
Throws(() => TtCurveImporter.Parse("1,2"), "incomplete TT curve rejected");
Throws(() => TtCurveImporter.Parse("30,30,30,30,30,30,30,30,NaN"), "nonfinite TT duty rejected");
Throws(() => TtCurveImporter.Parse("0,30,30,30,30,30,30,30,100"), "import cannot bypass minimum duty");
var gauge = gaugeDisplay.Widgets.Single(w => w.Kind == WidgetKind.RadialGauge);
Check(WidgetLayout.GaugeFraction(gauge, Tele(60)) == .6, "gauge maps temperature to progress");
Check(WidgetLayout.GaugeFraction(gauge, Tele(null)) == null, "missing gauge value is not a real zero reading");
Check(WidgetLayout.GaugeFraction(gauge, Tele(150)) == 1 && WidgetLayout.GaugeFraction(gauge, Tele(-5)) == 0, "gauge progress clamped");
gauge.GaugeMaximum = 0; Throws(() => WidgetLayout.Validate(gaugeDisplay, 480, 480), "zero gauge range rejected"); gauge.GaugeMaximum = 100;
gauge.Source = WidgetSource.Clock; Throws(() => WidgetLayout.Validate(gaugeDisplay, 480, 480), "non-numeric gauge source rejected"); gauge.Source = WidgetSource.CpuTemperature;
gauge.GaugeThickness = float.NaN; Throws(() => WidgetLayout.Validate(gaugeDisplay, 480, 480), "nonfinite gauge geometry rejected");
var sensorDevices = new HardwareSnapshot[]
{
    new("cpu", "Ryzen", DeviceCategory.Cpu, [new("Core (Tctl/Tdie)", SensorMetric.Temperature, 60), new("CPU CCD1 (Tdie)", SensorMetric.Temperature, 90), new("Distance to TjMax", SensorMetric.Temperature, 100), new("CPU Total", SensorMetric.Load, 12), new("CPU Core #1", SensorMetric.Load, 98)]),
    new("igpu", "Integrated AMD", DeviceCategory.AmdGpu, [new("GPU Core", SensorMetric.Temperature, 94), new("GPU Hot Spot", SensorMetric.Temperature, 110), new("GPU Memory", SensorMetric.Temperature, 105), new("GPU Core", SensorMetric.Load, 88)]) { AdapterKind = GpuAdapterKind.Integrated },
    new("rtx", "NVIDIA RTX 4080", DeviceCategory.NvidiaGpu, [new("GPU Core", SensorMetric.Temperature, 43), new("GPU Hot Spot", SensorMetric.Temperature, 72), new("GPU Memory Junction", SensorMetric.Temperature, 82), new("GPU Core", SensorMetric.Load, 20), new("GPU Memory Controller", SensorMetric.Load, 99)]),
    new("ram", "RAM", DeviceCategory.Memory, [new("Memory", SensorMetric.Load, 35), new("Virtual Memory", SensorMetric.Load, 90)])
};
var sensorProjected = SensorProjection.Project(sensorDevices, now);
Check(sensorProjected.GpuDeviceId == "rtx" && sensorProjected.GpuDeviceName.Contains("4080"), "automatic GPU chooses a non-integrated adapter, not hotter integrated graphics");
Check(sensorProjected.GpuTemperature == 43 && sensorProjected.GpuLoad == 20, "GPU core temperature and load stay on the selected device");
Check(sensorProjected.GpuHotSpotTemperature == 72 && sensorProjected.GpuMemoryTemperature == 82, "hotspot and VRAM are not borrowed from a different GPU");
Check(sensorProjected.CpuTemperature == 60 && sensorProjected.CpuTemperatureSource == "Core (Tctl/Tdie)", "CPU package is named explicitly rather than hottest unnamed sensor");
Check(sensorProjected.CpuMaximumTemperature == 90 && sensorProjected.CpuMaximumTemperatureSource == "CPU CCD1 (Tdie)", "actual CPU maximum retained separately; thermal distance is not a temperature");
Check(FanSafety.IsOverLimit(sensorProjected, now, new()) && !FanSafety.IsCritical(sensorProjected, now), "hot CPU CCD counts towards sustained heat but is not an instant emergency");
Check(FanSafety.IsCritical(sensorProjected with { CpuMaximumTemperature = 96 }, now), "extreme CPU CCD heat still triggers critical protection");
Check(!FanSafety.IsOverLimit(sensorProjected with { CpuMaximumTemperature = 60 }, now, new()), "hot integrated GPU does not masquerade as selected GPU temperature");
Check(sensorProjected.CpuLoad == 12 && sensorProjected.MemoryUsedPercent == 35 && sensorProjected.MemoryLoadSource == "Memory", "total CPU and physical RAM loads, not busiest core or virtual memory");
Check(sensorProjected.GpuDevices.Count == 2 && sensorProjected.GpuDevices[0].Id == "rtx", "available GPU list is stable and selectable");
var sensorPinned = SensorProjection.Project(sensorDevices, now, "igpu");
Check(sensorPinned.GpuTemperature == 94 && sensorPinned.GpuLoad == 88 && sensorPinned.GpuHotSpotTemperature == 110, "explicit GPU selection controls every GPU metric");
var sensorMissing = SensorProjection.Project(sensorDevices, now, "disconnected");
Check(sensorMissing.GpuTemperature is null && sensorMissing.GpuLoad is null && sensorMissing.GpuDeviceId == "disconnected" && sensorMissing.Warning.Contains("no other GPU"), "missing pinned GPU does not silently fall back");
var noNvidiaCore = sensorDevices.Select(d => d.Id == "rtx" ? d with { Sensors = d.Sensors.Where(s => s.Metric != SensorMetric.Temperature || !s.Name.Contains("Core")).ToArray() } : d).ToArray();
var sensorNoCore = SensorProjection.Project(noNvidiaCore, now);
Check(sensorNoCore.GpuTemperature is null && sensorNoCore.GpuHotSpotTemperature == 72 && sensorNoCore.GpuMemoryTemperature == 82 && sensorNoCore.GpuDeviceId == "rtx", "missing core is unavailable, not hotspot or integrated GPU fallback");
Check(!FanSafety.IsOverLimit(sensorNoCore with { CpuMaximumTemperature = 60 }, now, new()), "GPU hotspot is not mistaken for the core critical threshold");
var sensorInvalid = SensorProjection.Project([new("cpu", "CPU", DeviceCategory.Cpu, [new("CPU Package", SensorMetric.Temperature, 0), new("CPU Total", SensorMetric.Load, 101)]), new("gpu", "GPU", DeviceCategory.NvidiaGpu, [new("GPU Core", SensorMetric.Temperature, double.NaN), new("GPU Core", SensorMetric.Load, -1)])], now);
Check(sensorInvalid.CpuTemperature is null && sensorInvalid.GpuTemperature is null && sensorInvalid.CpuLoad is null && sensorInvalid.GpuLoad is null, "sentinel temperatures and out-of-range loads are unavailable");
Check(sensorInvalid.Warning.Contains("Missing data alone never forces 100%"), "missing-sensor explanation distinguishes data loss from genuinely critical heat");
Check(SensorProjection.Project(sensorDevices.Where(d => d.Category != DeviceCategory.NvidiaGpu).ToArray(), now).GpuDeviceId == "igpu", "automatic uses the only available adapter regardless of vendor");
Check(WidgetLayout.NumericValue(new LcdWidget { Source = WidgetSource.CpuMaximumTemperature }, sensorProjected) == 90, "maximum CPU sensor can be selected as an LCD widget");
Check(!FanSafety.IsCritical(Tele() with { CpuMaximumTemperature = 150 }, now), "implausible maximum CPU sentinel cannot synthesize critical duty");
settings = new(); settings.PreferredGpuId = "rtx"; Check(settings.Copy().PreferredGpuId == "rtx", "preferred GPU survives profile copy");
settings.PreferredGpuId = "bad\nidentifier"; Throws(settings.Validate, "GPU identifier rejects control characters");
string recoveryFolder = Path.Combine(Path.GetTempPath(), "thermaldesk-recovery-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(recoveryFolder); string recoveryPath = Path.Combine(recoveryFolder, "settings.json");
try
{
    var emptyStartup = SettingsStore.LoadForStartup(recoveryPath);
    Check(!emptyStartup.Recovered && !emptyStartup.Settings.CoolingEnabled && !File.Exists(recoveryPath), "missing startup profile remains a normal no-write default");
    var armedProfile = new Settings { PollSeconds = 3, CoolingEnabled = true, CoolingWiringConfirmed = true, RgbEnabled = true, MonitorFanController = true, StartLiveAtSignIn = true, Aio = new() { Enabled = true }, Panel = new() { Enabled = true } };
    armedProfile.Ports[0].Role = PortRole.Fan; armedProfile.Ports[0].Mode = ControlMode.Fixed; armedProfile.Ports[0].Rgb = true;
    SettingsStore.Save(recoveryPath, armedProfile);
    Check(!SettingsStore.LoadForStartup(recoveryPath).Recovered && SettingsStore.Load(recoveryPath).StartLiveAtSignIn, "valid startup profile keeps explicit arming");
    var laterProfile = armedProfile.Copy(); laterProfile.PollSeconds = 4; SettingsStore.Save(recoveryPath, laterProfile);
    string previousBytes = File.ReadAllText(recoveryPath + ".previous");
    Check(SettingsStore.Load(recoveryPath + ".previous").PollSeconds == 3 && SettingsStore.Load(recoveryPath).PollSeconds == 4, "atomic save retains the preceding validated profile");
    const string damaged = "{broken profile"; File.WriteAllText(recoveryPath, damaged);
    var recoveredProfile = SettingsStore.LoadForStartup(recoveryPath);
    Check(recoveredProfile.Recovered && recoveredProfile.Settings.PollSeconds == 3, "damaged JSON recovers the prior profile for editing");
    Check(!recoveredProfile.Settings.CoolingEnabled && !recoveredProfile.Settings.CoolingWiringConfirmed && !recoveredProfile.Settings.RgbEnabled && !recoveredProfile.Settings.MonitorFanController && !recoveredProfile.Settings.StartLiveAtSignIn && !recoveredProfile.Settings.Aio.Enabled && !recoveredProfile.Settings.Panel.Enabled, "recovery de-arms every live channel and sign-in flag");
    Check(recoveredProfile.PreservedPath is not null && File.ReadAllText(recoveredProfile.PreservedPath) == damaged && File.ReadAllText(recoveryPath) == damaged, "damaged original is copied, never moved or overwritten during startup");
    Check(File.ReadAllText(recoveryPath + ".previous") == previousBytes && recoveredProfile.Warning.Contains("Preview only"), "recovery does not rewrite the last good profile and clearly explains preview");
    SettingsStore.Save(recoveryPath, recoveredProfile.Settings);
    Check(!SettingsStore.LoadForStartup(recoveryPath).Recovered && !SettingsStore.Load(recoveryPath).StartLiveAtSignIn, "reviewed preview profile can be saved without rearming");
    Check(File.ReadAllText(recoveryPath + ".previous") == previousBytes, "saving over corruption cannot poison the valid backup");
    foreach (string corrupt in new[] { "null", "{\"PollSeconds\":99}", "{\"Ports\":null}", "{\"Panel\":null}", "{\"Aio\":null}", "{\"RgbColor\":null}", "{\"ControllerSerial\":null}", "{\"Ports\":[null,null,null,null,null]}" })
    {
        File.WriteAllText(recoveryPath, corrupt); var broken = SettingsStore.LoadForStartup(recoveryPath);
        Check(broken.Recovered && !broken.Settings.StartLiveAtSignIn && !broken.Settings.CoolingEnabled, "invalid profile shape recovers without enabling hardware");
    }
    var invalidCurveProfile = new Settings(); invalidCurveProfile.Ports[0].Curve = null!;
    File.WriteAllText(recoveryPath, System.Text.Json.JsonSerializer.Serialize(invalidCurveProfile, Settings.JsonOptions));
    Check(SettingsStore.LoadForStartup(recoveryPath).Recovered, "null curve shape cannot crash startup");
    File.WriteAllText(recoveryPath, damaged); File.WriteAllText(recoveryPath + ".previous", damaged);
    var noGoodBackup = SettingsStore.LoadForStartup(recoveryPath);
    Check(noGoodBackup.Recovered && noGoodBackup.Settings.PollSeconds == 2 && !noGoodBackup.Settings.CoolingEnabled, "invalid backup falls back to unarmed defaults");
    File.WriteAllText(recoveryPath, new string('x', SettingsStore.MaximumProfileBytes + 1));
    var largeProfile = SettingsStore.LoadForStartup(recoveryPath);
    Check(largeProfile.Recovered && largeProfile.PreservedPath is null && new FileInfo(recoveryPath).Length == SettingsStore.MaximumProfileBytes + 1, "oversized profile stays in place, not copied into another large file");
    bool refusedLargeOverwrite = false; try { SettingsStore.Save(recoveryPath, new Settings()); } catch (InvalidDataException) { refusedLargeOverwrite = true; }
    Check(refusedLargeOverwrite && new FileInfo(recoveryPath).Length == SettingsStore.MaximumProfileBytes + 1, "oversized original cannot be overwritten implicitly");
}
finally
{
    // This exact GUID directory was created above and contains only test fixtures.
    foreach (string file in Directory.GetFiles(recoveryFolder)) File.Delete(file);
    Directory.Delete(recoveryFolder);
}
foreach (var shape in new[] { (Width: 480, Height: 480), (Width: 480, Height: 128) })
{
    var editable = new DisplaySettings { UseCustomLayout = true, Widgets = WidgetLayout.Defaults(shape.Width, shape.Height) };
    string selection = editable.Widgets[0].Id; string originalText = editable.Widgets[0].TextTemplate;
    var editHistory = new WidgetHistory(editable, shape.Width, shape.Height, selection);
    Check(!editHistory.CanUndo && !editHistory.CanRedo && editHistory.Count == 1, "history starts with isolated initial layout");
    Check(editHistory.Undo() is null && editHistory.Redo() is null, "history boundaries do not invent states");
    editable.Widgets[0].TextTemplate = "Edited {value}"; editHistory.Record(editable, selection);
    editable.Widgets[0].TextTemplate = "Unrecorded mutation";
    var undoneEdit = editHistory.Undo()!;
    Check(undoneEdit.Layout.Widgets[0].TextTemplate == originalText && undoneEdit.SelectedId == selection, "Undo restores original content and selection");
    undoneEdit.Layout.Widgets[0].TextTemplate = "Returned mutation";
    var redoneEdit = editHistory.Redo()!;
    Check(redoneEdit.Layout.Widgets[0].TextTemplate == "Edited {value}", "Recorded state does not alias caller-owned input");
    Check(!editHistory.Record(redoneEdit.Layout, selection) && editHistory.Count == 2, "unchanged commit does not consume history");
    Check(editHistory.Undo()!.Layout.Widgets[0].TextTemplate == originalText, "returned state cannot mutate older snapshots");
    var branch = editable.Copy(); branch.Widgets[0].TextTemplate = "New branch"; editHistory.Record(branch, selection);
    Check(!editHistory.CanRedo && editHistory.Redo() is null, "new edit invalidates abandoned redo branch");
    var brokenEdit = branch.Copy(); brokenEdit.Widgets[0].Width = shape.Width + 1;
    bool invalidRejected = false; try { editHistory.Record(brokenEdit, selection); } catch (ArgumentException) { invalidRejected = true; }
    Check(invalidRejected && editHistory.Count == 2, "invalid edit cannot replace valid undo history");
    for (int i = 0; i < WidgetHistory.MaximumStates + 10; i++) { branch.Widgets[0].TextTemplate = "Version " + i; editHistory.Record(branch, selection); }
    Check(editHistory.Count == WidgetHistory.MaximumStates, "edit history is memory bounded");
    int undoCount = 0; while (editHistory.Undo() is not null) undoCount++;
    Check(undoCount == WidgetHistory.MaximumStates - 1 && !editHistory.CanUndo, "bounded history evicts only oldest states");
    while (editHistory.Redo() is not null) { }
    Check(!editHistory.CanRedo && editHistory.Undo() is not null, "history stays usable after traversing all retained states");
}
foreach (var shape in new[] { (480, 480), (480, 128), (128, 480) })
    Check(WidgetLayout.Defaults(shape.Item1, shape.Item2).Where(w => w.Source is WidgetSource.CpuTemperature or WidgetSource.GpuTemperature).All(w => w.TextTemplate.Contains("°C")), "every default temperature widget explicitly identifies Celsius in every orientation");
foreach (var shape in new[] { (Width: 480, Height: 128), (Width: 480, Height: 480) })
{
    var presets = LcdPresets.Available(shape.Width, shape.Height);
    Check(presets.Select(p => p.Id).Distinct().Count() == presets.Count, "preset IDs are unique per display");
    Check(presets.Count == (shape.Height == 128 ? 20 : 10), "display has orientation-specific modern, thermal, AI, gaming and power template choices");
    foreach (var preset in presets)
    foreach (int rotation in new[] { 0, 90, 180, 270 })
    {
        var original = new DisplaySettings { Enabled = true, Rotation = rotation, Brightness = 43, FramesPerSecond = 3, MediaPath = "keep-my-media.png", Content = DisplayContent.Image };
        original.Widgets = WidgetLayout.Defaults(WidgetLayout.Canvas(original, shape.Width, shape.Height).Width, WidgetLayout.Canvas(original, shape.Width, shape.Height).Height);
        string before = System.Text.Json.JsonSerializer.Serialize(original, Settings.JsonOptions);
        var candidate = LcdPresets.Create(original, preset.Id, shape.Width, shape.Height);
        WidgetLayout.Validate(candidate, shape.Width, shape.Height);
        int expected = shape.Width == shape.Height || (rotation is 90 or 270) == preset.Portrait ? rotation : preset.Portrait ? 90 : 0;
        Check(candidate.Rotation == expected, "preset supplies mounting orientation and preserves matching inverted orientation");
        Check(candidate.Enabled && candidate.Brightness == 43 && candidate.FramesPerSecond == 3 && candidate.MediaPath == "keep-my-media.png", "preset preserves device enable, brightness, frame rate and media selection");
        Check(candidate.Content == DisplayContent.Dashboard && candidate.UseCustomLayout && candidate.Overlay, "preset produces an editable visible dashboard");
        Check(before == System.Text.Json.JsonSerializer.Serialize(original, Settings.JsonOptions), "preview does not modify the source profile");
        var second = LcdPresets.Create(original, preset.Id, shape.Width, shape.Height);
        Check(!candidate.Widgets.Select(w => w.Id).Intersect(second.Widgets.Select(w => w.Id)).Any(), "separate template instances have independent widget IDs");
        candidate.Widgets[0].TextTemplate = "Edited";
        Check(second.Widgets[0].TextTemplate != "Edited", "template instances do not share editable widgets");
    }
    Throws(() => LcdPresets.Create(new(), "not-a-preset", shape.Width, shape.Height), "unknown preset is rejected");
}
Throws(() => LcdPresets.Available(128, 480), "use physical, not rotated, display dimensions for the catalog");
Throws(() => LcdPresets.Create(new DisplaySettings { Rotation = 45 }, "round-clock", 480, 480), "preset rejects an unsupported mounting angle");
WidgetSourceGaugeTests.Run(Check);
RgbIntentTests.Run(Check);
ProfileImportTests.Run(Check);
ProcessActivityTests.Run(Check);
LogExcerptTests.Run(Check);
UniversalTelemetryTests.Run(Check);
LogMetricsTests.Run(Check);
PowerAndGraphTests.Run(Check);
DailyEnergyTests.Run(Check);
RollingEnergyTests.Run(Check);
PresentationTests.Run(Check);
HeatProtectionTests.Run(Check, Throws);
StudioTests.Run(Check);
MemoryLightTests.Run(Check);
if (args.Length == 1)
{
    var supplied = SettingsStore.LoadForImport(Path.GetFullPath(args[0]), false);
    Check(supplied.Ports.Count == 5 && !supplied.StartLiveAtSignIn, "supplied recovery profile validates without enabling automatic live startup");
}
Console.WriteLine($"PASS: {tests} assertions. Hardware-independent tests; no USB device was opened.");
}
catch (Exception error)
{
    Console.Error.WriteLine("FAIL: " + error);
    Environment.ExitCode = 1;
}
