using System.Runtime.InteropServices;

namespace One.Platform;

/// <summary>One row of Windows' process table.</summary>
public readonly record struct SystemProcess(int Pid, int ParentPid, string Name, long CreateTime, TimeSpan CpuTime, long PrivateWorkingSet);

/// <summary>
/// Reads every process in one call (NtQuerySystemInformation), the way Task Manager does:
/// id, parent id, name, start time, CPU time and private working set. Needs no access to the
/// processes themselves, so apps running as administrator and anti-cheat protected games are read too.
/// </summary>
public static class SystemProcessTable
{
    private const int SystemProcessInformation = 5;
    private const int StatusInfoLengthMismatch = unchecked((int)0xC0000004);

    // Offsets in SYSTEM_PROCESS_INFORMATION (64-bit).
    private const int OffWorkingSetPrivate = 8;
    private const int OffCreateTime = 32;
    private const int OffUserTime = 40;
    private const int OffKernelTime = 48;
    private const int OffImageNameLength = 56; // UNICODE_STRING.Length, in bytes
    private const int OffImageNameBuffer = 64; // UNICODE_STRING.Buffer
    private const int OffProcessId = 80;
    private const int OffParentProcessId = 88; // InheritedFromUniqueProcessId

    private static int _size = 1024 * 1024;

    /// <summary>All processes except the idle process. Null when Windows refused the call.</summary>
    public static List<SystemProcess>? Read()
    {
        if (!Environment.Is64BitProcess) return null; // the offsets above are for 64-bit
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var size = _size;
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                var status = NtQuerySystemInformation(SystemProcessInformation, buffer, size, out var needed);
                if (status == StatusInfoLengthMismatch)
                {
                    _size = Math.Max(size * 2, needed + 256 * 1024);
                    continue;
                }
                if (status < 0) return null;

                var list = new List<SystemProcess>(512);
                var offset = 0;
                while (true)
                {
                    var entry = buffer + offset;
                    var pid = (int)Marshal.ReadIntPtr(entry, OffProcessId);
                    if (pid != 0) // 0 = "System Idle Process"
                    {
                        var nameBytes = (ushort)Marshal.ReadInt16(entry, OffImageNameLength);
                        var namePtr = Marshal.ReadIntPtr(entry, OffImageNameBuffer);
                        var name = nameBytes > 0 && namePtr != IntPtr.Zero ? Marshal.PtrToStringUni(namePtr, nameBytes / 2) : "";
                        var cpu = Marshal.ReadInt64(entry, OffUserTime) + Marshal.ReadInt64(entry, OffKernelTime);
                        list.Add(new SystemProcess(pid, (int)Marshal.ReadIntPtr(entry, OffParentProcessId), name,
                            Marshal.ReadInt64(entry, OffCreateTime), TimeSpan.FromTicks(cpu), Marshal.ReadInt64(entry, OffWorkingSetPrivate)));
                    }
                    var next = Marshal.ReadInt32(entry, 0);
                    if (next == 0) break;
                    offset += next;
                }
                return list;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        return null;
    }

    /// <summary>When the process with this id started (UTC file time), or null if it can't be read.</summary>
    public static long? StartTimeOf(int pid)
    {
        var handle = OpenProcess(ProcessQueryLimitedInformation, false, pid);
        if (handle == IntPtr.Zero) return null;
        try
        {
            return GetProcessTimes(handle, out var created, out _, out _, out _) ? created : null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    private const uint ProcessQueryLimitedInformation = 0x1000;

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int infoClass, IntPtr buffer, int length, out int returnLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessTimes(IntPtr process, out long creation, out long exit, out long kernel, out long user);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);
}
