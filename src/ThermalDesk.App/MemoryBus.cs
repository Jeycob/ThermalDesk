using System.Runtime.InteropServices;
using System.Security.Cryptography;
using ThermalDesk.Core;

namespace ThermalDesk.App;

// The AMD chipset's memory bus through the installed PawnIO driver and the signed
// module that ships inside LibreHardwareMonitorLib. Opening it needs administrator rights.
internal sealed class PawnMemoryBus : IMemoryBus
{
    // The layout of a block transfer depends on the module version. A changed module must be reviewed first.
    private const string ReviewedModule = "3F8B44C93EB030D59FB68C6FDC6857C61313EAB2B6AA0ED64595396D71BF3EA3";
    private const int NoDevice = unchecked((int)0x800701B1);
    private readonly Mutex gate = new(false, @"Global\Access_SMBUS.HTP.Method"); // Shared with other hardware tools.
    private readonly Execute execute; private readonly Close close; private nint library, handle;
    public PawnMemoryBus()
    {
        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PawnIO", "PawnIOLib.dll");
        if (!File.Exists(path)) throw new IOException("The PawnIO driver is not installed.");
        using var resource = typeof(LibreHardwareMonitor.Hardware.Computer).Assembly.GetManifestResourceStream("LibreHardwareMonitor.Resources.PawnIo.SmbusPIIX4.bin") ?? throw new IOException("The memory bus module is missing.");
        var module = new byte[resource.Length]; resource.ReadExactly(module);
        if (Convert.ToHexString(SHA256.HashData(module)) != ReviewedModule) throw new IOException("The memory bus module changed and was not reviewed for lighting.");
        library = NativeLibrary.Load(path);
        try
        {
            T Entry<T>(string name) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(library, name));
            execute = Entry<Execute>("pawnio_execute"); close = Entry<Close>("pawnio_close");
            Check(Entry<Open>("pawnio_open")(out handle), "Opening the PawnIO driver needs administrator rights"); Check(Entry<Load>("pawnio_load")(handle, module, module.Length), "This PC's memory bus is not supported");
        }
        catch { Dispose(); throw; }
    }
    private static void Check(int result, string what) { if (result != 0) throw new IOException($"{what} (0x{result:X8})."); }
    public bool TryRead(byte address, byte register, out byte value)
    {
        if (!CorsairMemory.Addresses.Contains(address)) throw new InvalidOperationException("Address refused.");
        var output = new ulong[1]; int result = Transfer([address, 1, register, 2, 0], output); value = (byte)output[0];
        if (result == NoDevice) return false; Check(result, "Reading the memory bus failed"); return true;
    }
    public void Write(byte address, byte register, byte value)
    {
        if (!CorsairMemory.MayWrite(address, register, [value], false)) throw new InvalidOperationException("Memory bus write refused.");
        Check(Transfer([address, 0, register, 2, value], new ulong[1]), "Writing to the memory lights failed");
    }
    public void WriteBlock(byte address, byte register, byte[] data)
    {
        if (!CorsairMemory.MayWrite(address, register, data, true)) throw new InvalidOperationException("Memory bus write refused.");
        Check(Transfer(Block(address, register, data), new ulong[1]), "Writing to the memory lights failed");
    }
    // Four header cells, then the length and the data packed eight bytes per cell.
    internal static ulong[] Block(byte address, byte register, byte[] data)
    {
        var cells = new ulong[9]; cells[0] = address; cells[2] = register; cells[3] = 5; cells[4] = (byte)data.Length;
        for (int i = 0; i < data.Length; i++) cells[4 + (i + 1) / 8] |= (ulong)data[i] << 8 * ((i + 1) % 8);
        return cells;
    }
    private int Transfer(ulong[] input, ulong[] output)
    {
        ObjectDisposedException.ThrowIf(handle == 0, this); bool mine;
        try { mine = gate.WaitOne(200); } catch (AbandonedMutexException) { mine = true; }
        if (!mine) throw new IOException("Another program is using the memory bus.");
        try
        {
            // The modules sit on port 0. Other tools may switch ports; asking changes nothing.
            var port = new ulong[1]; Check(Run("ioctl_piix4_port_sel", [ulong.MaxValue], port), "The memory bus did not answer");
            if (port[0] != 0) throw new IOException("Another program switched the memory bus to a different port.");
            return Run("ioctl_smbus_xfer", input, output);
        }
        finally { gate.ReleaseMutex(); }
    }
    private int Run(string name, ulong[] input, ulong[] output) => execute(handle, name, input, input.Length, output, output.Length, out _);
    public void Dispose()
    {
        if (handle != 0) { close(handle); handle = 0; }
        if (library != 0) { NativeLibrary.Free(library); library = 0; }
        gate.Dispose();
    }
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Open(out nint handle);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Load(nint handle, byte[] module, nint size);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Execute(nint handle, [MarshalAs(UnmanagedType.LPStr)] string name, ulong[] input, nint inputSize, [Out] ulong[] output, nint outputSize, out nint returned);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Close(nint handle);
}
