using System.Diagnostics;
using ThermalDesk.Core;

namespace ThermalDesk.App;

// Memory lighting has its own thread and its own failures. It never touches the
// fan controller, and nothing that happens here can stop or delay cooling.
internal sealed partial class Engine
{
    internal const string MemoryStatusKey = "Memory lights";
    private static readonly string[] otherMemorySoftware = ["iCUE", "Corsair.Service", "CorsairService", "LightingService"];
    private readonly Func<IMemoryBus> openMemory; private readonly Func<string[]> memoryConflicts; private readonly TimeSpan memoryRetryDelay;
    private IReadOnlyList<MemoryModule> memoryModules = [];
    internal IReadOnlyList<MemoryModule> MemoryModules => Volatile.Read(ref memoryModules);
    private static string[] FindMemorySoftware()
    {
        var names = new List<string>();
        foreach (var name in otherMemorySoftware) { var found = Process.GetProcessesByName(name); if (found.Length > 0) names.Add(name); foreach (var p in found) p.Dispose(); }
        return [.. names];
    }
    private void MemoryLoop(CancellationToken token)
    {
        try { Thread.CurrentThread.Priority = ThreadPriority.BelowNormal; } catch (ThreadStateException) { }
        CorsairMemoryLights? lights = null; var sent = new Dictionary<int, (LedColor[] Colors, double Time)>(); var clock = Stopwatch.StartNew();
        int failures = 0; double lastFailure = 0, nextCheck = 0; bool gaveUp = false;
        void Close() { lights?.Dispose(); lights = null; sent.Clear(); Volatile.Write(ref memoryModules, []); }
        void Say(string text) { if (!Status.TryGetValue(MemoryStatusKey, out var old) || old != text) SetStatus(MemoryStatusKey, text); }
        try
        {
            while (!token.IsCancellationRequested)
            {
                var s = Volatile.Read(ref current); int wait = 250;
                try
                {
                    if (!s.MemoryLighting)
                    {
                        if (lights is not null) { foreach (int address in sent.Keys.ToArray()) lights.Send((byte)address, new LedColor[CorsairMemory.LedCount]); Close(); }
                        gaveUp = false; failures = 0; nextCheck = 0; Say("Disabled · enable in Lighting");
                    }
                    else if (!gaveUp)
                    {
                        double now = clock.Elapsed.TotalSeconds;
                        if (now >= nextCheck)
                        {
                            nextCheck = now + 10;
                            if (memoryConflicts() is { Length: > 0 } others) { Close(); nextCheck = now + 5; Say("Waiting · close " + string.Join(", ", others) + " first"); }
                            else if (lights is null)
                            {
                                Say("Looking for memory…"); lights = new(openMemory()); var found = lights.Scan(token); Volatile.Write(ref memoryModules, found);
                                if (found.Count == 0) { Close(); gaveUp = true; Say("No supported memory found · Corsair Vengeance RGB DDR5 is supported"); }
                                else Note($"Memory lights: {found.Count} × {found[0].Model}, firmware {found[0].Firmware}.");
                            }
                            else foreach (var module in MemoryModules) if (!lights.Answers(module.Address)) throw new IOException("A memory module stopped answering.");
                        }
                        if (lights is not null) { wait = SendMemoryFrames(lights, s, sent, clock.Elapsed.TotalSeconds, token) ? 100 : 250; Say(DescribeMemory(s)); }
                        if (failures > 0 && now - lastFailure > 60) failures = 0;
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { break; }
                catch (Exception error) when (error is not OutOfMemoryException)
                {
                    Close(); failures++; lastFailure = clock.Elapsed.TotalSeconds; nextCheck = 0; wait = (int)memoryRetryDelay.TotalMilliseconds; gaveUp = failures >= 3;
                    Say((gaveUp ? "Stopped after repeated errors · cooling is not affected · " : "Retrying · ") + error.Message); Note("Memory lights: " + error.Message);
                }
                token.WaitHandle.WaitOne(wait);
            }
        }
        finally { Close(); }
    }
    // True while something moves. A still picture is only repeated every ten seconds.
    private bool SendMemoryFrames(CorsairMemoryLights lights, Settings s, Dictionary<int, (LedColor[] Colors, double Time)> sent, double now, CancellationToken token)
    {
        bool moving = false; var schedule = RgbSchedule.At(s, DateTime.Now);
        foreach (var module in MemoryModules)
        {
            if (token.IsCancellationRequested) return false;
            var look = s.MemoryLights.FirstOrDefault(m => m.Address == module.Address)?.ToPort(0);
            if (!s.RgbEnabled || look is null || !Lighting.IsManaged(look))
            {
                if (sent.ContainsKey(module.Address)) { lights.Send(module.Address, new LedColor[CorsairMemory.LedCount]); sent.Remove(module.Address); }
                continue;
            }
            var colors = Lighting.OutputFrame(look, s.RgbColor, now, Latest, schedule); moving |= look.Rgb && Lighting.UsesPeriod(look.RgbEffect);
            if (sent.TryGetValue(module.Address, out var last) && now - last.Time < 10 && last.Colors.AsSpan().SequenceEqual(colors)) continue;
            lights.Send(module.Address, colors); sent[module.Address] = (colors, now);
        }
        return moving;
    }
    private string DescribeMemory(Settings s)
    {
        int lit = MemoryModules.Count(m => s.RgbEnabled && s.MemoryLights.Any(x => x.Address == m.Address && (x.Rgb || x.RgbOffRequested)));
        return $"{MemoryModules.Count} modules found · {lit} controlled (commanded)";
    }
}
