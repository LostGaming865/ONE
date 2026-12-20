using System.Runtime.InteropServices;
using System.Text;
using One.Core.Services;

namespace One.Platform;

/// <summary>The USB and HID devices plugged in right now (Windows Setup API, no admin rights needed).</summary>
public static class UsbDevices
{
    private const int DIGCF_PRESENT = 0x2, DIGCF_ALLCLASSES = 0x4;

    public static IReadOnlyCollection<UsbId> Present() => PresentWithNames().Keys;

    /// <summary>Connected devices with their Windows name (for the log).</summary>
    public static Dictionary<UsbId, string> PresentWithNames()
    {
        var result = new Dictionary<UsbId, string>();
        var set = SetupDiGetClassDevs(IntPtr.Zero, null, IntPtr.Zero, DIGCF_PRESENT | DIGCF_ALLCLASSES);
        if (set == IntPtr.Zero || set == new IntPtr(-1)) return result;
        try
        {
            var info = new SP_DEVINFO_DATA { cbSize = Marshal.SizeOf<SP_DEVINFO_DATA>() };
            var id = new StringBuilder(512);
            for (var i = 0; SetupDiEnumDeviceInfo(set, i, ref info); i++)
            {
                id.Clear();
                if (!SetupDiGetDeviceInstanceId(set, ref info, id, id.Capacity, out _)) continue;
                if (UsbId.FromInstanceId(id.ToString()) is not { } usb) continue;
                // The name the device reports itself (e.g. "Heusinkveld Sim Pedals Sprint") beats Windows' generic one.
                var name = BusReportedName(set, ref info) ?? Property(set, ref info, SPDRP_FRIENDLYNAME)
                           ?? Property(set, ref info, SPDRP_DEVICEDESC) ?? "";
                // Prefer the most telling name, e.g. "Simagic Alpha" over "HID-compliant game controller".
                if (!result.TryGetValue(usb, out var known) || IsGeneric(known)) result[usb] = name;
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }
        return result;
    }

    private const int SPDRP_DEVICEDESC = 0, SPDRP_FRIENDLYNAME = 12;

    private static bool IsGeneric(string name) =>
        name.Length == 0 || name.StartsWith("USB", StringComparison.OrdinalIgnoreCase) || name.StartsWith("HID", StringComparison.OrdinalIgnoreCase);

    private static string? Property(IntPtr set, ref SP_DEVINFO_DATA info, int property)
    {
        var buffer = new byte[1024];
        if (!SetupDiGetDeviceRegistryProperty(set, ref info, property, out _, buffer, buffer.Length, out var size) || size < 2) return null;
        var text = Encoding.Unicode.GetString(buffer, 0, size).TrimEnd('\0');
        return text.Length == 0 ? null : text;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DEVPROPKEY
    {
        public Guid fmtid;
        public int pid;
    }

    /// <summary>DEVPKEY_Device_BusReportedDeviceDesc: the product name stored in the device.</summary>
    private static readonly DEVPROPKEY BusReportedDeviceDesc =
        new() { fmtid = new Guid("540b947e-8b40-45bc-a8a2-6a0b894cbda2"), pid = 4 };

    private static string? BusReportedName(IntPtr set, ref SP_DEVINFO_DATA info)
    {
        var key = BusReportedDeviceDesc;
        var buffer = new byte[1024];
        if (!SetupDiGetDeviceProperty(set, ref info, ref key, out _, buffer, buffer.Length, out var size, 0) || size < 2) return null;
        var text = Encoding.Unicode.GetString(buffer, 0, size).TrimEnd('\0').Trim();
        return text.Length == 0 ? null : text;
    }

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "SetupDiGetDevicePropertyW")]
    private static extern bool SetupDiGetDeviceProperty(IntPtr set, ref SP_DEVINFO_DATA info, ref DEVPROPKEY key,
        out int type, byte[] buffer, int bufferSize, out int requiredSize, int flags);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceRegistryProperty(IntPtr set, ref SP_DEVINFO_DATA info, int property,
        out int regType, byte[] buffer, int bufferSize, out int requiredSize);

    [StructLayout(LayoutKind.Sequential)]
    private struct SP_DEVINFO_DATA
    {
        public int cbSize;
        public Guid ClassGuid;
        public int DevInst;
        public IntPtr Reserved;
    }

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevs(IntPtr classGuid, string? enumerator, IntPtr parent, int flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInfo(IntPtr set, int index, ref SP_DEVINFO_DATA info);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceInstanceId(IntPtr set, ref SP_DEVINFO_DATA info, StringBuilder id, int size, out int required);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
}
