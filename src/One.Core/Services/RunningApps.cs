using One.Core.Models;

namespace One.Core.Services;

/// <summary>A sim racing app ONE knows about, and the process names that mean it is open.</summary>
public sealed record AppCandidate(string Key, string Name, string? CatalogId, string? ExePath, IReadOnlyCollection<string> ProcessNames);

/// <summary>Finds which of the known sim racing apps are open right now.</summary>
public static class RunningApps
{
    /// <summary>The process ids of an open app, its child processes included.</summary>
    public static List<int> PidsOf(AppCandidate app, ProcessTree tree, IReadOnlySet<string>? simNames = null) =>
        ProcessesOf(app, tree, simNames).Select(p => p.Pid).ToList();

    /// <summary>
    /// The processes of an open app, its child processes included. Sims and the user's own programs
    /// (a browser the app opened) are not part of it.
    /// </summary>
    public static List<ProcInfo> ProcessesOf(AppCandidate app, ProcessTree tree, IReadOnlySet<string>? simNames = null)
    {
        var roots = app.ProcessNames.Where(n => !ProcessName.IsGeneric(n))
            .Distinct(StringComparer.OrdinalIgnoreCase).SelectMany(tree.Named).ToList();
        if (roots.Count == 0) return roots;
        roots.AddRange(tree.Descendants(roots.Select(p => p.Pid).ToHashSet(),
            p => ProcessName.IsForeign(app.ExePath, p.Name, simNames)));
        return roots;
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
    public static IReadOnlyCollection<string> NamesFor(string? exePath, IEnumerable<string>? more, IReadOnlySet<string>? simNames = null)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(exePath)) names.Add(ProcessName.FromPath(exePath));
        foreach (var n in more ?? Enumerable.Empty<string>())
            if (!string.IsNullOrWhiteSpace(n)) names.Add(ProcessName.Normalize(n));
        names.RemoveWhere(n => ProcessName.IsGeneric(n) || (exePath != null && ProcessName.IsForeign(exePath, n, simNames)));
        return names;
    }
}
