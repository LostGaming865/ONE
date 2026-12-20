using One.Core.Services;

namespace One.Platform;

/// <summary>
/// CPU time and memory of every process, the way Task Manager shows them: memory is the private
/// working set (Task Manager's "Memory" column), not the full working set, which also counts memory
/// shared with other processes. Read in one call by <see cref="SystemProcessTable"/>.
/// </summary>
public static class ProcessUsage
{
    public static IReadOnlyDictionary<int, ProcUsage> ReadAll()
    {
        var result = new Dictionary<int, ProcUsage>(512);
        foreach (var p in SystemProcessTable.Read() ?? new List<SystemProcess>())
            result[p.Pid] = new ProcUsage(p.CpuTime, p.PrivateWorkingSet);
        return result;
    }
}
