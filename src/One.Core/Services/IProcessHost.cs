using One.Core.Models;

namespace One.Core.Services;

/// <summary>
/// One running process: id, parent id, name (without .exe) and when it started (UTC file time,
/// 0 = unknown). Windows reuses process ids, so id and start time together name one process.
/// </summary>
public sealed record ProcInfo(int Pid, int ParentPid, string Name, long StartTime = 0);

/// <summary>Process operations used by the launcher, so tests can fake them.</summary>
public interface IProcessHost
{
    /// <summary>All running processes. Must be cheap: it runs every couple of seconds.</summary>
    IReadOnlyList<ProcInfo> Snapshot();

    /// <summary>
    /// Starts the app and returns its process id, or null when it is started indirectly
    /// (ONE then finds it by name). Throws if it cannot be started.
    /// </summary>
    int? Start(AppEntry app);

    /// <summary>
    /// Asks these processes to close (like clicking the X) and kills what is
    /// still running after the grace period. A process whose id now belongs to another
    /// process (other start time) is left alone.
    /// </summary>
    Task CloseAsync(AppEntry app, IReadOnlyCollection<ProcInfo> processes, TimeSpan grace, CancellationToken token);
}

public static class ProcessHostExtensions
{
    public static IReadOnlySet<string> NamesOf(this IReadOnlyList<ProcInfo> snapshot) =>
        snapshot.Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
}
