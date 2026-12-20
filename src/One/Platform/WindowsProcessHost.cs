using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using One.Core.Models;
using One.Core.Services;

namespace One.Platform;

public sealed class WindowsProcessHost : IProcessHost
{
    /// <summary>
    /// Reads all processes with parent id and start time in one cheap system call. It needs no access
    /// to the processes themselves, so it also sees anti-cheat protected games. If Windows refuses
    /// that call, the Toolhelp snapshot is used (without start times).
    /// </summary>
    public IReadOnlyList<ProcInfo> Snapshot()
    {
        if (SystemProcessTable.Read() is { } table)
            return table.Select(p => new ProcInfo(p.Pid, p.ParentPid, ProcessName.Normalize(p.Name), p.CreateTime)).ToList();
        return ToolhelpSnapshot();
    }

    private static IReadOnlyList<ProcInfo> ToolhelpSnapshot()
    {
        var list = new List<ProcInfo>(400);
        var snap = CreateToolhelp32Snapshot(Th32csSnapProcess, 0);
        if (snap == InvalidHandle) throw new Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            var entry = new ProcessEntry32 { dwSize = (uint)Marshal.SizeOf<ProcessEntry32>() };
            if (!Process32FirstW(snap, ref entry)) return list;
            do
            {
                list.Add(new ProcInfo((int)entry.th32ProcessID, (int)entry.th32ParentProcessID, ProcessName.Normalize(entry.szExeFile)));
            } while (Process32NextW(snap, ref entry));
        }
        finally
        {
            CloseHandle(snap);
        }
        return list;
    }

    public int? Start(AppEntry app)
    {
        if (!File.Exists(app.ExePath))
            throw new FileNotFoundException($"File not found: {app.ExePath}");
        if (app.RunElevated)
        {
            ElevatedTasks.Start(app); // no UAC prompt; ONE finds the process by name
            return null;
        }
        var psi = new ProcessStartInfo(app.ExePath, app.Arguments ?? "")
        {
            UseShellExecute = true,
            WorkingDirectory = Path.GetDirectoryName(app.ExePath) ?? "",
        };
        using var p = Process.Start(psi);
        return p?.Id;
    }

    public async Task CloseAsync(AppEntry app, IReadOnlyCollection<ProcInfo> targets, TimeSpan grace, CancellationToken token)
    {
        var processes = new List<Process>();
        foreach (var target in targets)
        {
            Process p;
            try { p = Process.GetProcessById(target.Pid); }
            catch (ArgumentException) { continue; /* already gone */ }
            // The id may belong to another process by now: only close the one that was meant.
            if (target.StartTime != 0 && SystemProcessTable.StartTimeOf(target.Pid) is { } started && started != target.StartTime)
            {
                p.Dispose();
                continue;
            }
            processes.Add(p);
        }
        try
        {
            // Ask nicely first, like clicking the X, so apps can save their data.
            foreach (var p in processes)
            {
                try { p.CloseMainWindow(); } catch (InvalidOperationException) { }
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(grace);
            try
            {
                await Task.WhenAll(processes.Select(p => p.WaitForExitAsync(timeout.Token)));
            }
            catch (OperationCanceledException) { }
            catch (Win32Exception) { }

            var failed = new List<string>();
            foreach (var p in processes)
            {
                try
                {
                    if (!p.HasExited) p.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException) { /* already gone */ }
                // AggregateException: the app itself ended, but a child process of it (e.g. one with admin rights) did not.
                catch (Exception e) when (e is Win32Exception or AggregateException) { failed.Add(SafeName(p)); }
            }
            if (failed.Count == 0) return;

            // Processes with admin rights can only be ended with admin rights: use the app's stop task.
            if (app.RunElevated)
            {
                ElevatedTasks.Stop(app);
                return;
            }
            throw new InvalidOperationException(
                $"{string.Join(", ", failed.Distinct())} could not be closed because it runs with admin rights. " +
                "Turn on \"As admin\" for the app in its sim profile, then ONE can close it too.");
        }
        finally
        {
            foreach (var p in processes) p.Dispose();
        }
    }

    private static string SafeName(Process p)
    {
        try { return p.ProcessName; } catch { return p.Id.ToString(System.Globalization.CultureInfo.InvariantCulture); }
    }

    // ---- Win32 -----------------------------------------------------------

    private const uint Th32csSnapProcess = 0x00000002;
    private static readonly IntPtr InvalidHandle = new(-1);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry32
    {
        public uint dwSize;
        public uint cntUsage;
        public uint th32ProcessID;
        public IntPtr th32DefaultHeapID;
        public uint th32ModuleID;
        public uint cntThreads;
        public uint th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool Process32FirstW(IntPtr snapshot, ref ProcessEntry32 entry);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool Process32NextW(IntPtr snapshot, ref ProcessEntry32 entry);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);
}
