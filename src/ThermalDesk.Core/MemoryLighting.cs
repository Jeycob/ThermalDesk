namespace ThermalDesk.Core;

// Lighting of one memory module. Modules are named by their place on the memory bus.
public sealed class MemoryLight
{
    public int Address { get; set; }
    public bool Rgb { get; set; }
    public bool RgbOffRequested { get; set; }
    public RgbEffect RgbEffect { get; set; } = RgbEffect.Static;
    public string RgbColor { get; set; } = "";
    public int RgbBrightness { get; set; } = 70;
    public double RgbPeriodSeconds { get; set; } = 4;
    public RgbDirection RgbDirection { get; set; } = RgbDirection.Forward;
    public List<string> RgbPalette { get; set; } = [];

    // The lighting page and the effects work with ports. A module's number is its
    // bus address, so it can never be mistaken for fan ports 1-5.
    public PortSettings ToPort(int index) => new()
    {
        Port = Address, Name = $"RAM {index + 1}", LedCount = CorsairMemory.LedCount, Rgb = Rgb, RgbOffRequested = RgbOffRequested, RgbEffect = RgbEffect, RgbColor = RgbColor,
        RgbBrightness = RgbBrightness, RgbPeriodSeconds = RgbPeriodSeconds, RgbDirection = RgbDirection, RgbPalette = RgbPalette?.ToList() ?? []
    };
    public static MemoryLight From(PortSettings p) => new()
    {
        Address = p.Port, Rgb = p.Rgb, RgbOffRequested = p.RgbOffRequested, RgbEffect = p.RgbEffect, RgbColor = p.RgbColor,
        RgbBrightness = p.RgbBrightness, RgbPeriodSeconds = p.RgbPeriodSeconds, RgbDirection = p.RgbDirection, RgbPalette = p.RgbPalette.ToList()
    };
    public static bool IsMemory(PortSettings p) => CorsairMemory.Addresses.Contains((byte)Math.Clamp(p.Port, 0, 255));
    public static void Validate(IReadOnlyList<MemoryLight> lights)
    {
        if (lights.Count > 8 || lights.Any(m => m is null || m.Address is < 0 or > 255 || !CorsairMemory.Addresses.Contains((byte)m.Address)) || lights.Select(m => m.Address).Distinct().Count() != lights.Count)
            throw new ArgumentException("Memory lighting needs at most eight different supported module addresses.");
        foreach (var m in lights)
        {
            if (!Enum.IsDefined(m.RgbEffect) || m.RgbBrightness is < 0 or > 100 || !double.IsFinite(m.RgbPeriodSeconds) || m.RgbPeriodSeconds is < 1 or > 60 || m.RgbColor is null || !WidgetLayout.IsColor(m.RgbColor, true) || m.RgbPalette is null)
                throw new ArgumentException("Memory lighting: invalid effect, color, brightness (0–100%) or period (1–60 seconds).");
            Lighting.ValidatePalette(m.ToPort(0));
        }
    }
}

public sealed record MemoryModule(byte Address, string Model, string Firmware);

// One transfer each. Implementations must refuse every write CorsairMemory.MayWrite refuses.
public interface IMemoryBus : IDisposable
{
    // False: nothing answers at this address. Any other problem throws.
    bool TryRead(byte address, byte register, out byte value);
    void Write(byte address, byte register, byte value);
    void WriteBlock(byte address, byte register, byte[] data);
}

// Protocol facts of Corsair's memory LED controller, as documented by the OpenRGB project (GPL-2.0-or-later).
public static class CorsairMemory
{
    public const int LedCount = 10;
    internal const byte ModelRegister = 0x43, RevisionRegister = 0x44, SelectInfo = 0x61, StartReading = 0x21, NextByte = 0x40, ChecksumRegister = 0x42, Colors = 0x31;
    // Never 0x48-0x57: power controllers and the SPD chips that hold the memory's identity live there.
    public static readonly IReadOnlyList<byte> Addresses = [0x18, 0x19, 0x1A, 0x1B, 0x1C, 0x1D, 0x1E, 0x1F, 0x58, 0x59, 0x5A, 0x5B, 0x5C, 0x5D, 0x5E, 0x5F];

    public static byte Checksum(ReadOnlySpan<byte> data)
    {
        byte crc = 0;
        foreach (byte b in data) { crc ^= b; for (int i = 0; i < 8; i++) crc = (byte)((crc & 0x80) != 0 ? crc << 1 ^ 0x07 : crc << 1); }
        return crc;
    }
    // The only writes this program ever sends to the memory bus: two that select
    // the identity for reading, and one temporary colour frame. None is stored.
    public static bool MayWrite(byte address, byte register, ReadOnlySpan<byte> data, bool block) => Addresses.Contains(address) && (block
        ? register == Colors && data.Length == LedCount * 3 + 2 && data[0] == LedCount && Checksum(data[..^1]) == data[^1]
        : register is SelectInfo or StartReading && data.Length == 1 && data[0] == 0);
    public static byte[] Frame(IReadOnlyList<LedColor> colors)
    {
        if (colors.Count != LedCount) throw new ArgumentException($"A memory module has {LedCount} LEDs.");
        var data = new byte[LedCount * 3 + 2]; data[0] = LedCount;
        // Effects count from the bottom so that heat and comets rise; the module counts from the top.
        for (int i = 0; i < LedCount; i++) { var c = colors[LedCount - 1 - i]; data[1 + i * 3] = c.Red; data[2 + i * 3] = c.Green; data[3 + i * 3] = c.Blue; }
        data[^1] = Checksum(data.AsSpan(0, data.Length - 1)); return data;
    }
    internal static bool HasSignature(byte model, byte revision) => model is 0x1A or 0x1B or 0x1C && revision is 1 or 3 or 4;
    internal static MemoryModule? Identify(byte address, ReadOnlySpan<byte> info, byte checksum)
    {
        if (info.Length != 32 || Checksum(info) != checksum) return null;
        int vendor = info[0] | info[1] << 8, product = info[2] | info[3] << 8;
        // Ten LEDs in one frame and protocol 4. Other models differ and were never tried.
        if (vendor != 0x1B1C || product is not (0x0700 or 0x0701 or 0x0900 or 0x0901 or 0x0910 or 0x0911) || info[28] != 4) return null;
        return new(address, "Corsair Vengeance RGB DDR5", $"{info[9]}.{info[8]}.{info[10] | info[11] << 8}");
    }
}

// Sends colours only to modules that proved what they are in this very session.
public sealed class CorsairMemoryLights(IMemoryBus bus) : IDisposable
{
    private readonly HashSet<byte> confirmed = [];
    public IReadOnlyList<MemoryModule> Scan(CancellationToken token = default)
    {
        confirmed.Clear(); var found = new List<MemoryModule>();
        foreach (byte address in CorsairMemory.Addresses)
        {
            token.ThrowIfCancellationRequested();
            if (!Answers(address)) continue;
            bus.Write(address, CorsairMemory.SelectInfo, 0); bus.Write(address, CorsairMemory.StartReading, 0);
            var info = new byte[32]; for (int i = 0; i < info.Length; i++) { token.ThrowIfCancellationRequested(); if (!bus.TryRead(address, CorsairMemory.NextByte, out info[i])) throw new IOException("A memory module stopped answering."); }
            if (bus.TryRead(address, CorsairMemory.ChecksumRegister, out byte checksum) && CorsairMemory.Identify(address, info, checksum) is { } module) { confirmed.Add(address); found.Add(module); }
        }
        return found;
    }
    public bool Answers(byte address) => bus.TryRead(address, CorsairMemory.ModelRegister, out byte model) && bus.TryRead(address, CorsairMemory.RevisionRegister, out byte revision) && CorsairMemory.HasSignature(model, revision);
    public void Send(byte address, IReadOnlyList<LedColor> colors)
    {
        if (!confirmed.Contains(address)) throw new InvalidOperationException("This memory module was not identified; nothing was sent.");
        bus.WriteBlock(address, CorsairMemory.Colors, CorsairMemory.Frame(colors));
    }
    public void Dispose() { confirmed.Clear(); bus.Dispose(); }
}
