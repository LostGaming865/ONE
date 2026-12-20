using One.Core.Models;

namespace One.Core.Services;

/// <summary>A sim racing app ONE knows about, and the process names that mean it is open.</summary>
public sealed record AppCandidate(string Key, string Name, string? CatalogId, string? ExePath, IReadOnlyCollection<string> ProcessNames);

/// <summary>Finds which of the known sim racing apps are open right now.</summary>
public static class RunningApps
{
    /// <summary>The process ids of an open app, its child processes included.</summary>
    public static List<int> PidsOf(AppCandidate app, IReadOnlyList<ProcInfo> snapshot) =>
        ProcessesOf(app, snapshot).Select(p => p.Pid).ToList();

    /// <summary>The processes of an open app, its child processes included.</summary>
    public static List<ProcInfo> ProcessesOf(AppCandidate app, IReadOnlyList<ProcInfo> snapshot)
    {
        var names = app.ProcessNames.Where(n => !ProcessName.IsGeneric(n)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var roots = snapshot.Where(p => names.Contains(p.Name)).ToList();
        var ids = roots.Select(p => p.Pid).ToHashSet();
        return roots.Concat(LaunchManager.Descendants(snapshot, ids)).DistinctBy(p => p.Pid).ToList();
    }

    public static List<AppCandidate> Find(IEnumerable<AppCandidate> candidates, IReadOnlyList<ProcInfo> snapshot)
    {
        var open = snapshot.Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return candidates
            .DistinctBy(c => c.Key, StringComparer.OrdinalIgnoreCase)
            .Where(c => c.ProcessNames.Any(n => !ProcessName.IsGeneric(n) && open.Contains(n)))
            .OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>All useful process names for an app: its exe, catalog names and names ONE learned.</summary>
    public static IReadOnlyCollection<string> NamesFor(string? exePath, IEnumerable<string>? more)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(exePath)) names.Add(ProcessName.FromPath(exePath));
        foreach (var n in more ?? Enumerable.Empty<string>())
            if (!string.IsNullOrWhiteSpace(n)) names.Add(ProcessName.Normalize(n));
        names.RemoveWhere(ProcessName.IsGeneric);
        return names;
    }
}
