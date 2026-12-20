using One.Core.Detection;
using One.Core.Models;
using One.Core.Services;

namespace One.Core.Tests;

internal sealed class FakeProbe : ISystemProbe
{
    public Dictionary<string, string> Files { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> Dirs { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string? SteamPath { get; set; }
    public List<InstalledProgram> Programs { get; } = new();
    public List<Shortcut> Shortcuts { get; } = new();

    public bool FileExists(string path) => Files.ContainsKey(N(path));
    public bool DirectoryExists(string path) => Dirs.Contains(N(path).TrimEnd('/'));

    public string ReadAllText(string path) => Files[N(path)];

    public IEnumerable<string> EnumerateFiles(string dir, string pattern, int maxDepth)
    {
        var root = N(dir).TrimEnd('/') + "/";
        return Files.Keys.Where(f => f.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                                     && f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                                     && f[root.Length..].Count(c => c == '/') <= maxDepth);
    }

    public string ExpandEnvironment(string path) => path
        .Replace("%ProgramFiles(x86)%", "C:/PF86")
        .Replace("%ProgramFiles%", "C:/PF")
        .Replace("%APPDATA%", "C:/Users/x/AppData/Roaming")
        .Replace("%LOCALAPPDATA%", "C:/Users/x/AppData/Local");

    public string? GetSteamPath() => SteamPath;
    public IEnumerable<InstalledProgram> GetInstalledPrograms() => Programs;
    public IEnumerable<Shortcut> GetStartMenuShortcuts() => Shortcuts;

    /// <summary>Adds a file and all its parent folders.</summary>
    public void AddFile(string path, string content = "")
    {
        var p = N(path);
        Files[p] = content;
        for (var i = p.LastIndexOf('/'); i > 0; i = p.LastIndexOf('/', i - 1)) Dirs.Add(p[..i]);
    }

    private static string N(string p) => p.Replace('\\', '/');
}

/// <summary>A fake process table. Started apps can spawn children and exit, like real launchers.</summary>
internal sealed class FakeHost : IProcessHost
{
    private int _nextPid = 1000;
    public List<ProcInfo> Procs { get; } = new();
    public List<string> Started { get; } = new();
    public List<int> Closed { get; } = new();
    /// <summary>exe name -> what happens when it starts (returns the pid of the started process).</summary>
    public Dictionary<string, Func<FakeHost, int, int>> Behaviors { get; } = new(StringComparer.OrdinalIgnoreCase);

    private long _clock = 1_000_000;

    /// <summary>Start times that grow with every new process, like on Windows.</summary>
    public long NextStartTime() => _clock += 10;

    public int Add(string name, int parent = 1)
    {
        var pid = _nextPid++;
        Procs.Add(new ProcInfo(pid, parent, name, NextStartTime()));
        return pid;
    }

    public void Kill(int pid) => Procs.RemoveAll(p => p.Pid == pid);
    public bool IsRunning(string name) => Procs.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public IReadOnlyList<ProcInfo> Snapshot() => FailSnapshot ? throw new InvalidOperationException("no process list") : Procs.ToList();

    /// <summary>When set, reading the process list fails.</summary>
    public bool FailSnapshot { get; set; }

    public int? Start(AppEntry app)
    {
        Started.Add(app.Name);
        var name = ProcessName.FromPath(app.ExePath);
        if (StartIndirectly) return null;
        var pid = Add(name, parent: 1);
        if (Behaviors.TryGetValue(name, out var behave)) behave(this, pid);
        return pid;
    }

    /// <summary>When set, Start launches nothing directly (like a Windows task) and returns no pid.</summary>
    public bool StartIndirectly { get; set; }

    /// <summary>When set, CloseAsync waits for it before closing (to test a start during a close).</summary>
    public TaskCompletionSource? CloseGate { get; set; }

    public async Task CloseAsync(AppEntry app, IReadOnlyCollection<ProcInfo> processes, TimeSpan grace, CancellationToken token)
    {
        if (CloseGate != null) await CloseGate.Task;
        foreach (var p in processes)
        {
            // Like the real host: a pid that now belongs to another process is left alone.
            if (!Procs.Any(x => x.Pid == p.Pid && (p.StartTime == 0 || x.StartTime == p.StartTime))) continue;
            Closed.Add(p.Pid);
            Kill(p.Pid);
        }
    }
}
