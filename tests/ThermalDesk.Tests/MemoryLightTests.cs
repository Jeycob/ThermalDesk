using System.Text.Json;
using ThermalDesk.Core;

internal static class MemoryLightTests
{
    // Behaves like the LED controllers of two modules; remembers every write.
    private sealed class Bus : IMemoryBus
    {
        internal readonly Dictionary<byte, byte[]> Info = []; internal readonly List<(byte Address, byte Register, byte[] Data)> Writes = []; internal readonly HashSet<byte> Foreign = []; internal bool WrongChecksum; private readonly Dictionary<byte, int> position = [];
        public bool TryRead(byte address, byte register, out byte value)
        {
            value = 0; if (Foreign.Contains(address)) { value = 0x77; return true; }
            if (!Info.TryGetValue(address, out var info)) return false;
            value = register switch { 0x43 => 0x1B, 0x44 => 4, 0x40 => info[position[address]++ % 32], 0x42 => (byte)(CorsairMemory.Checksum(info) ^ (WrongChecksum ? 1 : 0)), _ => 0 }; return true;
        }
        public void Write(byte address, byte register, byte value) { if (!CorsairMemory.MayWrite(address, register, [value], false)) throw new InvalidOperationException(); Writes.Add((address, register, [value])); position[address] = 0; }
        public void WriteBlock(byte address, byte register, byte[] data) { if (!CorsairMemory.MayWrite(address, register, data, true)) throw new InvalidOperationException(); Writes.Add((address, register, data)); }
        public void Dispose() { }
    }
    private static byte[] Module(int product = 0x0701, int vendor = 0x1B1C, byte protocol = 4) { var info = new byte[32]; info[0] = (byte)vendor; info[1] = (byte)(vendor >> 8); info[2] = (byte)product; info[3] = (byte)(product >> 8); info[8] = 2; info[9] = 1; info[10] = 9; info[28] = protocol; return info; }
    private static bool Throws<T>(Action action) where T : Exception { try { action(); return false; } catch (T) { return true; } }
    public static void Run(Action<bool, string> check)
    {
        check(CorsairMemory.Checksum("123456789"u8) == 0xF4, "memory checksum matches the published CRC-8 test value");
        var colors = Enumerable.Range(1, 10).Select(i => new LedColor((byte)i, (byte)(i + 20), (byte)(i + 40))).ToArray(); var frame = CorsairMemory.Frame(colors);
        check(frame.Length == 32 && frame[0] == 10 && frame[1] == 10 && frame[2] == 30 && frame[3] == 50 && frame[28] == 1 && frame[30] == 41 && frame[31] == CorsairMemory.Checksum(frame.AsSpan(0, 31)), "a frame counts from the bottom and the module from the top");
        check(Throws<ArgumentException>(() => CorsairMemory.Frame(new LedColor[9])), "a frame needs exactly ten colors");
        for (int a = 0; a < 256; a++)
        {
            bool place = a is >= 0x18 and <= 0x1F or >= 0x58 and <= 0x5F;
            check(CorsairMemory.MayWrite((byte)a, 0x31, frame, true) == place, $"color frames are allowed only for LED controllers ({a:X2})");
            check(CorsairMemory.MayWrite(0x19, (byte)a, [0], false) == a is 0x61 or 0x21, $"only two selecting registers can be written ({a:X2})");
            check(CorsairMemory.MayWrite(0x19, (byte)a, frame, true) == (a == 0x31), $"only the temporary color register takes a frame ({a:X2})");
        }
        var broken = frame.ToArray(); broken[5] ^= 1; check(!CorsairMemory.MayWrite(0x19, 0x31, broken, true) && !CorsairMemory.MayWrite(0x19, 0x31, frame[..31], true) && !CorsairMemory.MayWrite(0x19, 0x61, [1], false), "damaged or short data is refused");

        var bus = new Bus(); bus.Info[0x19] = Module(); bus.Info[0x1B] = Module(0x0911); bus.Foreign.Add(0x5A); var lights = new CorsairMemoryLights(bus);
        check(Throws<InvalidOperationException>(() => lights.Send(0x19, colors)) && bus.Writes.Count == 0, "nothing is sent before a module is identified");
        var found = lights.Scan(); check(found.Count == 2 && found[0] is { Address: 0x19, Firmware: "1.2.9" } && found[1].Address == 0x1B, "both modules are found");
        check(bus.Writes.All(w => w.Address is 0x19 or 0x1B) && bus.Writes.Count == 4, "a device that is not a Corsair LED controller is never written to");
        lights.Send(0x1B, colors); check(bus.Writes[^1] is { Address: 0x1B, Register: 0x31 } && bus.Writes[^1].Data.SequenceEqual(frame), "colors reach the chosen module"); check(Throws<InvalidOperationException>(() => lights.Send(0x5A, colors)) && Throws<InvalidOperationException>(() => lights.Send(0x1A, colors)), "unknown addresses are refused");
        foreach (var (name, info, wrong) in new[] { ("another model", Module(0x0801), false), ("another vendor", Module(vendor: 0x1234), false), ("another protocol", Module(protocol: 3), false), ("a damaged identity", Module(), true) })
        { var other = new Bus { WrongChecksum = wrong }; other.Info[0x19] = info; var guard = new CorsairMemoryLights(other); check(guard.Scan().Count == 0 && Throws<InvalidOperationException>(() => guard.Send(0x19, colors)), name + " gets no colors"); }

        var s = new Settings(); check(!s.MemoryLighting && s.MemoryLights.Count == 0 && !s.HasUsbSelection, "memory lighting is off until asked for");
        s.MemoryLighting = true; s.MemoryLights = [new() { Address = 0x19, Rgb = true, RgbEffect = RgbEffect.PaletteWave, RgbPalette = ["FF0000", "0000FF"] }, new() { Address = 0x1B }]; s.RgbEnabled = true; s.Validate(); check(s.HasUsbSelection, "memory alone is a live selection"); s.MemoryLighting = false; s.Validate(); check(!s.HasUsbSelection, "memory can be switched off when it was the only light"); s.MemoryLighting = true;
        var copy = s.Copy(); check(copy.MemoryLights.Count == 2 && copy.MemoryLights[0].RgbPalette.SequenceEqual(s.MemoryLights[0].RgbPalette) && JsonSerializer.Serialize(copy, Settings.JsonOptions) == JsonSerializer.Serialize(s, Settings.JsonOptions), "memory looks survive the profile");
        var port = s.MemoryLights[0].ToPort(0); check(port is { Port: 0x19, Name: "RAM 1", LedCount: 10 } && MemoryLight.IsMemory(port) && !MemoryLight.IsMemory(new() { Port = 5 }) && JsonSerializer.Serialize(MemoryLight.From(port)) == JsonSerializer.Serialize(s.MemoryLights[0]), "a module becomes a port for the page and back without loss");
        foreach (var bad in new Action<Settings>[] { x => x.MemoryLights[0].Address = 0x50, x => x.MemoryLights[0].Address = 0x1B, x => x.MemoryLights[0].RgbColor = "red", x => x.MemoryLights[0].RgbBrightness = 101, x => x.MemoryLights[0].RgbPalette = ["FF0000"], x => x.MemoryLights = null!, x => x.MemoryLights[0] = null! })
        { var x = s.Copy(); bad(x); check(Throws<ArgumentException>(x.Validate), "an invalid memory look is rejected"); }
    }
}
