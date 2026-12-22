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
        var table = SystemProcessTable.Read();
        _lastTable = table;
        if (table != null)
            return table.Select(p => new ProcInfo(p.Pid, p.ParentPid, ProcessName.Normalize(p.Name), p.CreateTime)).ToList();
        return ToolhelpSnapshot();
    }

    private volatile IReadOnlyList<SystemProcess>? _lastTable;

    /// <summary>
    /// CPU time and memory of every process, the way Task Manager shows them: memory is the private
    /// working set (Task Manager's "Memory" column), not the full working set, which also counts memory
    /// shared with other processes. Taken from the last <see cref="Snapshot"/>, which reads both at once.
    /// </summary>
    public IReadOnlyDictionary<int, ProcUsage> LastUsage()
    {
        var table = _lastTable ?? Array.Empty<SystemProcess>();
        var result = new Dictionary<int, ProcUsage>(table.Count);
        foreach (var p in table) result[p.Pid] = new ProcUsage(p.CpuTime, p.PrivateWorkingSet);
        return result;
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

    /// <summary>Process names of all known sims: closing an app never closes a sim it started.</summary>
    public IReadOnlySet<string> SimNames { get; set; } = new HashSet<string>();

    public async Task CloseAsync(AppEntry app, IReadOnlyCollection<ProcInfo> targets, TimeSpan grace, CancellationToken token)
    {
        // Ask nicely first, like clicking the X, so apps can save their data.
        var processes = targets.Select(Open).OfType<Process>().ToList();
        try
        {
            foreach (var p in processes)
            {
                try { p.CloseMainWindow(); }
                catch (Exception e) when (e is InvalidOperationException or Win32Exception) { }
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(grace);
            try
            {
                await Task.WhenAll(processes.Select(p => p.WaitForExitAsync(timeout.Token)));
            }
            catch (OperationCanceledException) { }
            catch (Win32Exception) { }
        }
        finally
        {
            foreach (var p in processes) p.Dispose();
        }

        // End what is left, and helpers it started meanwhile. Each process on its own instead of the whole
        // tree at once: a sim or a browser the app started is below it in the tree, but not part of it.
        var tree = new ProcessTree(Snapshot());
        var left = StillRunning(targets, tree);
        if (left.Count == 0) return;
        left.AddRange(tree.Descendants(left.Select(p => p.Pid).ToHashSet(), c => ProcessName.IsForeign(app.ExePath, c.Name, SimNames))
            .Where(c => left.All(p => p.Pid != c.Pid)));

        var denied = new List<ProcInfo>();
        foreach (var target in left)
        {
            using var p = Open(target);
            try { p?.Kill(); }
            catch (InvalidOperationException) { /* already gone */ }
            catch (Win32Exception) { denied.Add(target); } // needs admin rights, or is just ending
        }

        left = await WaitUntilGone(left, TimeSpan.FromSeconds(denied.Count > 0 ? 0.5 : 3));
        if (left.Count == 0) return;

        // Processes with admin rights can only be ended with admin rights: use the app's stop task.
        if (app.RunElevated)
        {
            ElevatedTasks.Stop(app);
            left = await WaitUntilGone(left, TimeSpan.FromSeconds(8));
            if (left.Count == 0) return;
            throw new InvalidOperationException(
                $"{NamesOf(left)} is still running. Turn \"As admin\" off and on again for the app, so ONE can close it too.");
        }
        if (left.Any(p => denied.Any(d => d.Pid == p.Pid)))
            throw new InvalidOperationException(
                $"{NamesOf(left)} could not be closed because it runs with admin rights. " +
                "Turn on \"As admin\" for the app in its sim profile, then ONE can close it too.");
        throw new InvalidOperationException($"{NamesOf(left)} is still running.");
    }

    /// <summary>The process, or null when it is gone or its id belongs to another process by now.</summary>
    private static Process? Open(ProcInfo target)
    {
        Process p;
        try { p = Process.GetProcessById(target.Pid); }
        catch (ArgumentException) { return null; }
        if (target.StartTime == 0 || SystemProcessTable.StartTimeOf(target.Pid) is not { } started || started == target.StartTime) return p;
        p.Dispose();
        return null;
    }

    private static List<ProcInfo> StillRunning(IEnumerable<ProcInfo> targets, ProcessTree tree) =>
        targets.Where(t => tree.ById.TryGetValue(t.Pid, out var now) && now.Name.Equals(t.Name, StringComparison.OrdinalIgnoreCase)
                           && (t.StartTime == 0 || now.StartTime == 0 || now.StartTime == t.StartTime)).ToList();

    /// <summary>Waits until the processes have ended. Returns the ones that still run after the time is up.</summary>
    private async Task<List<ProcInfo>> WaitUntilGone(List<ProcInfo> processes, TimeSpan limit)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            processes = StillRunning(processes, new ProcessTree(Snapshot()));
            if (processes.Count == 0 || clock.Elapsed >= limit) return processes;
            await Task.Delay(150);
        }
    }

    private static string NamesOf(IEnumerable<ProcInfo> processes) =>
        string.Join(", ", processes.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase));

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
