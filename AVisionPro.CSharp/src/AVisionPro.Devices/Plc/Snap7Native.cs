using System.Runtime.InteropServices;

namespace AVisionPro.Devices.Plc;

internal static class Snap7Native
{
    private const string LibraryName = "snap7";

    private static readonly Lazy<Snap7Availability> AvailabilityLazy = new(ProbeAvailability);

    public static Snap7Availability Availability => AvailabilityLazy.Value;

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr Cli_Create();

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void Cli_Destroy(IntPtr client);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    public static extern int Cli_ConnectTo(IntPtr client, string address, int rack, int slot);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int Cli_Disconnect(IntPtr client);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int Cli_DBRead(IntPtr client, int dbNumber, int start, int size, byte[] buffer);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int Cli_DBWrite(IntPtr client, int dbNumber, int start, int size, byte[] buffer);

    private static Snap7Availability ProbeAvailability()
    {
        try
        {
            if (!NativeLibrary.TryLoad(LibraryName, out var handle))
            {
                return new Snap7Availability(false, "未找到 snap7 原生库（libsnap7.so / snap7.dll）");
            }

            NativeLibrary.Free(handle);
            return new Snap7Availability(true, null);
        }
        catch (Exception ex)
        {
            return new Snap7Availability(false, $"加载 snap7 原生库失败: {ex.Message}");
        }
    }
}

internal readonly record struct Snap7Availability(bool IsAvailable, string? ErrorMessage);
