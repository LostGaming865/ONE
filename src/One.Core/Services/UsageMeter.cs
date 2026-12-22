namespace One.Core.Services;

/// <summary>CPU time used so far and memory in use (private working set, like Task Manager) of one process.</summary>
public readonly record struct ProcUsage(TimeSpan Cpu, long MemoryBytes);

/// <summary>Load of one open app or sim, its child processes included.</summary>
public sealed record UsageRow(string Key, string Name, double CpuPercent, long MemoryBytes, int Processes);

/// <summary>
/// One measurement. <see cref="Ready"/> is false on the first one, because CPU load needs two
/// measurements to compare.
/// </summary>
public sealed record UsageReport(IReadOnlyList<UsageRow> Apps, IReadOnlyList<UsageRow> Sims, bool Ready)
{
    public static readonly UsageReport Empty = new(Array.Empty<UsageRow>(), Array.Empty<UsageRow>(), false);
    public double AppsCpuPercent => Apps.Sum(a => a.CpuPercent);
    public long AppsMemoryBytes => Apps.Sum(a => a.MemoryBytes);
}

/// <summary>
/// Measures how much CPU and memory the open sim racing apps (and sims) use, like Task Manager:
/// CPU in percent of the whole processor (all cores), memory as private working set.
/// </summary>
public sealed class UsageMeter
{
    private readonly Func<IReadOnlyDictionary<int, ProcUsage>> _readAll;
    private readonly int _cores;
    private readonly Func<DateTimeOffset> _now;
    private Dictionary<int, TimeSpan> _lastCpu = new();
    private DateTimeOffset? _lastTime;

    /// <param name="readAll">Reads every process at once (one call per measurement).</param>
    public UsageMeter(Func<IReadOnlyDictionary<int, ProcUsage>> readAll, int? cores = null, Func<DateTimeOffset>? clock = null)
    {
        _readAll = readAll;
        _cores = Math.Max(1, cores ?? Environment.ProcessorCount);
        _now = clock ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>Forgets the last measurement, e.g. after a pause, so no stale gap is averaged in.</summary>
    public void Reset()
    {
        _lastCpu = new();
        _lastTime = null;
    }

    /// <summary>
    /// Each process counts for the first entry it belongs to: sims first, then apps in list order.
    /// So an entry late in the list (ONE itself) only gets the child processes nobody else claims.
    /// </summary>
    public UsageReport Measure(IReadOnlyList<AppCandidate> apps, IReadOnlyList<AppCandidate> sims, IReadOnlyList<ProcInfo> snapshot,
        IReadOnlySet<string>? simNames = null)
    {
        var tree = new ProcessTree(snapshot);
        var all = _readAll();
        var now = _now();
        var seconds = _lastTime is { } last ? (now - last).TotalSeconds : 0;
        var ready = seconds > 0;
        var cpuNow = new Dictionary<int, TimeSpan>();
        var counted = new HashSet<int>(); // a process belongs to one row only

        List<UsageRow> Rows(IReadOnlyList<AppCandidate> list)
        {
            var rows = new List<UsageRow>();
            foreach (var app in list)
            {
                double cpu = 0;
                long memory = 0;
                var processes = 0;
                foreach (var pid in RunningApps.PidsOf(app, tree, simNames))
                {
                    if (!counted.Add(pid) || !all.TryGetValue(pid, out var u)) continue;
                    processes++;
                    memory += u.MemoryBytes;
                    cpuNow[pid] = u.Cpu;
                    if (ready && _lastCpu.TryGetValue(pid, out var before) && u.Cpu > before)
                        cpu += (u.Cpu - before).TotalSeconds;
                }
                if (processes == 0) continue;
                var percent = ready ? Math.Clamp(cpu / (seconds * _cores) * 100, 0, 100) : 0;
                rows.Add(new UsageRow(app.Key, app.Name, percent, memory, processes));
            }
            return rows.OrderByDescending(r => r.CpuPercent).ThenByDescending(r => r.MemoryBytes).ToList();
        }

        // Sims first: a helper the sim started itself counts for the sim, not for an app.
        var simRows = Rows(sims);
        var appRows = Rows(apps);
        _lastCpu = cpuNow;
        _lastTime = now;
        return new UsageReport(appRows, simRows, ready);
    }

    /// <summary>"512 MB", "1.3 GB".</summary>
    public static string FormatMemory(long bytes)
    {
        var mb = bytes / 1024d / 1024d;
        return mb >= 1024
            ? (mb / 1024).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " GB"
            : Math.Round(mb).ToString(System.Globalization.CultureInfo.InvariantCulture) + " MB";
    }

    /// <summary>"0.4 %", "12 %".</summary>
    public static string FormatCpu(double percent) =>
        (percent < 10 ? percent.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                      : Math.Round(percent).ToString(System.Globalization.CultureInfo.InvariantCulture)) + " %";
}
