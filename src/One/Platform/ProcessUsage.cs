using System.Runtime.InteropServices;
using One.Core.Services;

namespace One.Platform;

/// <summary>
/// Reads CPU time and memory of every process in one call, the way Task Manager does:
/// memory is the private working set (Task Manager's "Memory" column), not the full working set,
/// which also counts memory shared with other processes. Needs no access to the processes
/// themselves, so apps running as administrator or protected ones are read too.
/// </summary>
public static class ProcessUsage
{
    private const int SystemProcessInformation = 5;
    private const int StatusInfoLengthMismatch = unchecked((int)0xC0000004);

    // Offsets in SYSTEM_PROCESS_INFORMATION (64-bit).
    private const int OffWorkingSetPrivate = 8;
    private const int OffUserTime = 40;
    private const int OffKernelTime = 48;
    private const int OffProcessId = 80;

    private static int _size = 1024 * 1024;

    public static IReadOnlyDictionary<int, ProcUsage> ReadAll()
    {
        var result = new Dictionary<int, ProcUsage>(512);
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
                if (status < 0) return result;

                var offset = 0;
                while (true)
                {
                    var entry = buffer + offset;
                    var pid = (int)Marshal.ReadIntPtr(entry, OffProcessId);
                    if (pid != 0) // 0 = "System Idle Process"
                    {
                        var cpu = Marshal.ReadInt64(entry, OffUserTime) + Marshal.ReadInt64(entry, OffKernelTime);
                        result[pid] = new ProcUsage(TimeSpan.FromTicks(cpu), Marshal.ReadInt64(entry, OffWorkingSetPrivate));
                    }
                    var next = Marshal.ReadInt32(entry, 0);
                    if (next == 0) break;
                    offset += next;
                }
                return result;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        return result;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int infoClass, IntPtr buffer, int length, out int returnLength);
}
