namespace One.Core.Services;

/// <summary>One process list, indexed once for every app that is looked up in it.</summary>
public sealed class ProcessTree
{
    private readonly ILookup<string, ProcInfo> _byName;

    public ProcessTree(IReadOnlyList<ProcInfo> snapshot)
    {
        All = snapshot;
        ById = new Dictionary<int, ProcInfo>(snapshot.Count);
        foreach (var p in snapshot) ById[p.Pid] = p;
        Children = snapshot.ToLookup(p => p.ParentPid);
        _byName = snapshot.ToLookup(p => p.Name, StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<ProcInfo> All { get; }
    public Dictionary<int, ProcInfo> ById { get; }
    public ILookup<int, ProcInfo> Children { get; }

    public IEnumerable<ProcInfo> Named(string name) => _byName[name];

    /// <summary>
    /// All processes below the given ones. A process <paramref name="skip"/> says yes to is left out,
    /// together with everything below it.
    /// </summary>
    public List<ProcInfo> Descendants(IReadOnlyCollection<int> roots, Func<ProcInfo, bool>? skip = null)
    {
        var found = new HashSet<int>(roots);
        var result = new List<ProcInfo>();
        var queue = new Queue<int>(roots);
        while (queue.Count > 0)
        {
            var parent = queue.Dequeue();
            ById.TryGetValue(parent, out var parentInfo);
            foreach (var p in Children[parent])
            {
                if (found.Contains(p.Pid)) continue;
                // A process older than its "parent" got that parent id from an earlier, ended process.
                if (parentInfo != null && p.StartTime != 0 && parentInfo.StartTime != 0 && p.StartTime < parentInfo.StartTime) continue;
                if (skip?.Invoke(p) == true) continue;
                found.Add(p.Pid);
                result.Add(p);
                queue.Enqueue(p.Pid);
            }
        }
        return result;
    }
}
