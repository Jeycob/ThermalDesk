using System.Collections.Concurrent;
using ThermalDesk.Core;

namespace ThermalDesk.App;

// A pretend memory bus only. Cooling must not notice anything that happens on it.
internal static class MemoryLightChecks
{
    internal static int Run()
    {
        int checks = 0; void Check(bool condition, string name) { checks++; if (!condition) throw new InvalidOperationException("Memory lights: " + name); }
        static bool Wait(Func<bool> condition, int limit = 5000) => SpinWait.SpinUntil(condition, limit);
        var cells = PawnMemoryBus.Block(0x19, 0x31, [.. Enumerable.Range(1, 32).Select(i => (byte)i)]);
        Check(cells.Length == 9 && cells[0] == 0x19 && cells[1] == 0 && cells[2] == 0x31 && cells[3] == 5 && cells[4] == 0x0706050403020120 && cells[8] == 32 && cells[5] == 0x0F0E0D0C0B0A0908, "a block carries its length and every byte");

        var fan = new Fan(); var bus = new Bus(); string[] others = []; int opens = 0; var sample = new Telemetry(DateTimeOffset.UtcNow, 45, 45, 5, 5, 25);
        var engine = new Engine(_ => fan, () => sample with { Time = DateTimeOffset.UtcNow }, () => [], memoryBus: () => { Interlocked.Increment(ref opens); return bus; }, memorySoftware: () => others, memoryRetry: TimeSpan.FromMilliseconds(40));
        var s = new Settings { CoolingEnabled = true, CoolingWiringConfirmed = true, PollSeconds = 1 }; s.Ports[0].Role = PortRole.Fan; s.Ports[0].Mode = ControlMode.Fixed; s.Ports[0].FixedDuty = 50;
        string State() => engine.Status.GetValueOrDefault(Engine.MemoryStatusKey, "");
        engine.Start(s, true);
        try
        {
            Check(Wait(() => fan.Duties.Count > 0 && State().StartsWith("Disabled")) && opens == 0, "the bus stays closed until memory lighting is enabled");
            s.MemoryLighting = true; engine.ApplyLiveSettings(s); Check(Wait(() => engine.MemoryModules.Count == 2) && bus.Frames.IsEmpty, "found modules are shown and keep their own light");
            s.RgbEnabled = true; s.MemoryLights = [new() { Address = 0x19, Rgb = true, RgbColor = "FF0000", RgbBrightness = 100 }, new() { Address = 0x1B }]; engine.ApplyLiveSettings(s);
            Check(Wait(() => !bus.Frames.IsEmpty), "a chosen color is sent"); Thread.Sleep(700); Check(bus.Frames.Count == 1 && bus.Frames.First() is { Address: 0x19 } first && first.Data[1] == 255 && first.Data[2] == 0, "a still color is sent once, and only to the chosen module: " + bus.Frames.Count);
            s.MemoryLights[1].Rgb = true; s.MemoryLights[1].RgbEffect = RgbEffect.RainbowWave; engine.ApplyLiveSettings(s); Check(Wait(() => bus.Frames.Count(f => f.Address == 0x1B) >= 5) && bus.Frames.Count(f => f.Address == 0x19) == 1, "a moving effect does not repeat the still module");
            s.MemoryLights[1].RgbEffect = RgbEffect.Static; s.MemoryLights[1].Rgb = false; engine.ApplyLiveSettings(s); Check(Wait(() => bus.Frames.Last() is { Address: 0x1B } last && last.Data.Skip(1).Take(30).All(b => b == 0)), "giving a module back clears it once");
            int quiet = bus.Frames.Count; Thread.Sleep(600); Check(bus.Frames.Count == quiet, "a module that is not controlled gets nothing more");
            bus.Broken = true; s.MemoryLights[0].RgbColor = "00FF00"; engine.ApplyLiveSettings(s); Check(Wait(() => State().StartsWith("Stopped after repeated errors")) && engine.MemoryModules.Count == 0, "repeated errors stop memory lighting: " + State());
            int duties = fan.Reads; Check(Wait(() => fan.Reads > duties + 1) && !engine.ControllerFault && engine.Live && fan.Disposals == 0, "cooling continues as if nothing happened"); int afterFailure = opens; Thread.Sleep(500); Check(opens == afterFailure, "a broken bus is left alone");
            bus.Broken = false; s.MemoryLighting = false; engine.ApplyLiveSettings(s); Check(Wait(() => State().StartsWith("Disabled")), "the switch clears the error"); s.MemoryLighting = true; engine.ApplyLiveSettings(s); Check(Wait(() => bus.Frames.Last().Data[2] == 255 && engine.MemoryModules.Count == 2), "switching it on again recovers");
            s.MemoryLighting = false; engine.ApplyLiveSettings(s); Check(Wait(() => State().StartsWith("Disabled")) && bus.Frames.Last().Data.Skip(1).Take(30).All(b => b == 0) && bus.Disposals == opens, "switching it off clears the light and closes the bus");
            others = ["iCUE"]; int closed = opens; s.MemoryLighting = true; engine.ApplyLiveSettings(s); Thread.Sleep(100);
            Check(Wait(() => State().Contains("iCUE"), 11000) && opens == closed, "another program for memory lights is never fought over");
            Check(fan.Duties.All(d => d == 50) && !engine.ControllerFault, "fan speed never changed");
        }
        finally { Task.Run(async () => await engine.Stop()).GetAwaiter().GetResult(); }
        Check(fan.Disposals == 1 && bus.Disposals == opens, "stopping closes everything");

        var slow = new Bus { Delay = 400 }; fan = new Fan(); engine = new Engine(_ => fan, () => sample with { Time = DateTimeOffset.UtcNow }, () => [], memoryBus: () => slow, memorySoftware: () => []);
        s.RgbEnabled = true; s.MemoryLights = [new() { Address = 0x19, Rgb = true, RgbEffect = RgbEffect.RainbowWave }]; engine.Start(s, true);
        try { Check(Wait(() => fan.Reads >= 3) && !engine.ControllerFault, "a stuck memory bus does not delay cooling"); } finally { var watch = System.Diagnostics.Stopwatch.StartNew(); Task.Run(async () => await engine.Stop()).GetAwaiter().GetResult(); Check(watch.Elapsed.TotalSeconds < 5, "stopping waits for one transfer at most"); }
        return checks;
    }
    internal sealed class Bus : IMemoryBus
    {
        internal readonly ConcurrentQueue<(byte Address, byte[] Data)> Frames = new(); internal volatile bool Broken; internal int Delay, Disposals; private int position;
        private static readonly byte[] info = Identity(); private static byte[] Identity() { var i = new byte[32]; i[0] = 0x1C; i[1] = 0x1B; i[2] = 1; i[3] = 7; i[9] = 1; i[28] = 4; return i; }
        private void Work() { if (Delay > 0) Thread.Sleep(Delay); if (Broken) throw new IOException("Simulated bus error."); }
        public bool TryRead(byte address, byte register, out byte value) { Work(); value = register switch { 0x43 => 0x1B, 0x44 => 4, 0x40 => info[position++ % 32], 0x42 => CorsairMemory.Checksum(info), _ => (byte)0 }; return address is 0x19 or 0x1B; }
        public void Write(byte address, byte register, byte value) { Work(); position = 0; }
        public void WriteBlock(byte address, byte register, byte[] data) { Work(); Frames.Enqueue((address, data)); }
        public void Dispose() => Interlocked.Increment(ref Disposals);
    }
    private sealed class Fan : IFanController
    {
        internal readonly ConcurrentQueue<int> Duties = new(); internal int Reads, Disposals; private int duty;
        public void SetDuty(int port, int value) { duty = value; Duties.Enqueue(value); }
        public void SetRgbFrame(int port, IReadOnlyList<LedColor> colors) { }
        public FanReading Read(int port) { Interlocked.Increment(ref Reads); return new(port, 800, duty); }
        public void PrepareToClose(bool criticalTemperature) { }
        public void Dispose() => Interlocked.Increment(ref Disposals);
    }
}
