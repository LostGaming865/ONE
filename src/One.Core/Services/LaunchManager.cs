using One.Core.Models;

namespace One.Core.Services;

public enum LaunchEventKind { Started, AlreadyRunning, Adopted, Failed, Closed, KeptOpen, AlreadyClosed }

public sealed record LaunchEvent(LaunchEventKind Kind, string SimName, string AppName, string? Detail = null);

/// <summary>Process names ONE learned for an app, e.g. the agent a launcher starts.</summary>
public sealed record LearnedNames(string ExePath, IReadOnlyList<string> Names);

/// <summary>
/// Starts a sim's companion apps when the sim starts and closes them when it ends.
/// <para>
/// ONE remembers the process it started and every process that one starts in turn
/// (launchers, updaters, Electron helpers), and closes those when the sim ends. A profile app
/// that was already running when the sim started is closed too when "close already running"
/// is on, otherwise it stays open. Other programs are never touched. An app shared by two
/// profiles is closed only when no sim that uses it is running.
/// </para>
/// </summary>
public sealed class LaunchManager
{
    private static IReadOnlySet<string> GenericNames => ProcessName.Generic;

    private static readonly TimeSpan ParentMemory = TimeSpan.FromSeconds(30);

    private sealed class Instance
    {
        public required AppEntry App { get; init; }
        public HashSet<string> Owners { get; } = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>Processes that belong to this app: pid -> name.</summary>
        public Dictionary<int, string> Pids { get; } = new();
        /// <summary>Processes of this app that have ended, kept a while so their children are still found.</summary>
        public Dictionary<int, DateTime> Ended { get; } = new();
        /// <summary>Processes that existed before the start; never ours.</summary>
        public HashSet<int> Before { get; init; } = new();
        public HashSet<string> Names { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private readonly IProcessHost _host;
    private readonly Func<string, IReadOnlyList<AppEntry>> _profile;
    private readonly Func<TimeSpan> _grace;
    private readonly Func<DateTime> _now;
    private readonly Func<bool> _closeAlreadyRunning;
    private readonly object _gate = new();
    private readonly Dictionary<string, Instance> _instances = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, CancellationTokenSource> _active = new(StringComparer.OrdinalIgnoreCase);

    public LaunchManager(IProcessHost host, Func<string, IReadOnlyList<AppEntry>> profile, Func<TimeSpan> grace,
        Func<DateTime>? now = null, Func<bool>? closeAlreadyRunning = null)
    {
        _closeAlreadyRunning = closeAlreadyRunning ?? (() => false);
        _host = host;
        _profile = profile;
        _grace = grace;
        _now = now ?? (() => DateTime.UtcNow);
    }

    public event Action<LaunchEvent>? Event;
    public event Action<LearnedNames>? Learned;

    private static string KeyOf(AppEntry app) => app.ExePath.Trim();

    public bool IsActive(string simId)
    {
        lock (_gate) return _active.ContainsKey(simId);
    }

    public Task OnSimStartedAsync(WatchedSim sim)
    {
        CancellationTokenSource cts;
        lock (_gate)
        {
            if (_active.ContainsKey(sim.Id)) return Task.CompletedTask;
            cts = new CancellationTokenSource();
            _active[sim.Id] = cts;
        }

        var apps = _profile(sim.Id).Where(a => a.Enabled && !string.IsNullOrWhiteSpace(a.ExePath)).ToList();
        return Task.WhenAll(apps.Select(a => StartOneAsync(sim, a, cts.Token)));
    }

    private async Task StartOneAsync(WatchedSim sim, AppEntry app, CancellationToken token)
    {
        try
        {
            if (app.DelaySeconds > 0) await Task.Delay(TimeSpan.FromSeconds(app.DelaySeconds), token);
        }
        catch (OperationCanceledException) { return; }

        lock (_gate)
        {
            if (token.IsCancellationRequested) return;
            var key = KeyOf(app);
            if (_instances.TryGetValue(key, out var existing))
            {
                existing.Owners.Add(sim.Id); // already started by ONE for another sim
                return;
            }

            IReadOnlyList<ProcInfo> snapshot;
            try { snapshot = _host.Snapshot(); }
            catch (Exception e)
            {
                Raise(new LaunchEvent(LaunchEventKind.Failed, sim.Name, app.Name, e.Message));
                return;
            }
            var ownNames = OwnNames(app);
            var already = snapshot.Where(p => ownNames.Contains(p.Name)).Select(p => p.Pid).ToHashSet();
            if (already.Count > 0)
            {
                if (!_closeAlreadyRunning())
                {
                    Raise(new LaunchEvent(LaunchEventKind.AlreadyRunning, sim.Name, app.Name));
                    return;
                }
                // Take over the running app (and what it started), so it is closed with the sim.
                var adopted = new Instance { App = app, Before = snapshot.Select(p => p.Pid).Where(p => !already.Contains(p)).ToHashSet() };
                adopted.Owners.Add(sim.Id);
                foreach (var p in snapshot.Where(p => already.Contains(p.Pid))) adopted.Pids[p.Pid] = p.Name;
                foreach (var p in Descendants(snapshot, already)) { adopted.Pids[p.Pid] = p.Name; adopted.Before.Remove(p.Pid); }
                _instances[key] = adopted;
                Raise(new LaunchEvent(LaunchEventKind.Adopted, sim.Name, app.Name));
                return;
            }

            int? pid;
            try { pid = _host.Start(app); }
            catch (Exception e)
            {
                Raise(new LaunchEvent(LaunchEventKind.Failed, sim.Name, app.Name, e.Message));
                return;
            }

            var inst = new Instance { App = app, Before = snapshot.Select(p => p.Pid).ToHashSet() };
            inst.Owners.Add(sim.Id);
            if (pid is int id)
            {
                inst.Pids[id] = ProcessName.FromPath(app.ExePath);
                inst.Before.Remove(id);
            }
            _instances[key] = inst;
            Raise(new LaunchEvent(LaunchEventKind.Started, sim.Name, app.Name));
        }
    }

    /// <summary>
    /// Follows the started apps' child processes. Call with every new process snapshot
    /// (the watcher does this every couple of seconds).
    /// </summary>
    public void Refresh(IReadOnlyList<ProcInfo> snapshot)
    {
        var learned = new List<LearnedNames>();
        lock (_gate)
        {
            foreach (var inst in _instances.Values) RefreshOne(inst, snapshot, learned);
        }
        foreach (var l in learned)
        {
            try { Learned?.Invoke(l); } catch { /* listener errors must not stop tracking */ }
        }
    }

    private void RefreshOne(Instance inst, IReadOnlyList<ProcInfo> snapshot, List<LearnedNames> learned)
    {
        var now = _now();
        var alive = snapshot.ToDictionary(p => p.Pid);

        // Add children (and their children) of every known process, alive or recently ended.
        bool added;
        do
        {
            added = false;
            foreach (var p in snapshot)
            {
                if (inst.Pids.ContainsKey(p.Pid) || inst.Before.Contains(p.Pid)) continue;
                if (inst.Pids.ContainsKey(p.ParentPid))
                {
                    inst.Pids[p.Pid] = p.Name;
                    added = true;
                }
            }
        } while (added);

        // Adopt new processes with the app's own name: needed when the app was started
        // indirectly (e.g. as administrator through a Windows task) and is not our child.
        var ownNames = OwnNames(inst.App);
        foreach (var p in snapshot)
        {
            if (!inst.Pids.ContainsKey(p.Pid) && !inst.Before.Contains(p.Pid) && ownNames.Contains(p.Name))
                inst.Pids[p.Pid] = p.Name;
        }

        // Note ended processes; forget them after a while so a reused pid is never mistaken for ours.
        foreach (var (pid, name) in inst.Pids.ToList())
        {
            var isSame = alive.TryGetValue(pid, out var p) && p.Name.Equals(name, StringComparison.OrdinalIgnoreCase);
            if (isSame) { inst.Ended.Remove(pid); continue; }
            if (!inst.Ended.TryGetValue(pid, out var since)) inst.Ended[pid] = now;
            else if (now - since > ParentMemory)
            {
                inst.Ended.Remove(pid);
                inst.Pids.Remove(pid);
            }
        }

        var newNames = inst.Pids
            .Where(kv => !inst.Ended.ContainsKey(kv.Key))
            .Select(kv => kv.Value)
            .Where(n => !GenericNames.Contains(n) && inst.Names.Add(n))
            .ToList();
        if (newNames.Count > 0) learned.Add(new LearnedNames(inst.App.ExePath, inst.Names.ToList()));
    }

    public async Task OnSimStoppedAsync(WatchedSim sim)
    {
        var toClose = new List<(Instance Inst, List<int> Pids)>();
        lock (_gate)
        {
            if (_active.Remove(sim.Id, out var cts))
            {
                cts.Cancel();
                cts.Dispose();
            }

            var snapshot = _host.Snapshot();
            var alive = snapshot.ToDictionary(p => p.Pid);
            foreach (var (key, inst) in _instances.ToList())
            {
                if (!inst.Owners.Remove(sim.Id) || inst.Owners.Count > 0) continue;
                _instances.Remove(key);

                if (!inst.App.CloseOnExit)
                {
                    Raise(new LaunchEvent(LaunchEventKind.KeptOpen, sim.Name, inst.App.Name));
                    continue;
                }
                RefreshOne(inst, snapshot, new List<LearnedNames>());
                var pids = inst.Pids
                    .Where(kv => alive.TryGetValue(kv.Key, out var p) && p.Name.Equals(kv.Value, StringComparison.OrdinalIgnoreCase))
                    .Select(kv => kv.Key)
                    .ToList();
                if (pids.Count == 0) Raise(new LaunchEvent(LaunchEventKind.AlreadyClosed, sim.Name, inst.App.Name));
                else toClose.Add((inst, pids));
            }
        }

        var grace = _grace();
        await Task.WhenAll(toClose.Select(async t =>
        {
            try
            {
                await _host.CloseAsync(t.Inst.App, t.Pids, grace, CancellationToken.None);
                Raise(new LaunchEvent(LaunchEventKind.Closed, sim.Name, t.Inst.App.Name));
            }
            catch (Exception e)
            {
                Raise(new LaunchEvent(LaunchEventKind.Failed, sim.Name, t.Inst.App.Name, e.Message));
            }
        }));
    }

    private static HashSet<string> OwnNames(AppEntry app) =>
        app.EffectiveProcessNames.Where(n => n.Length > 0 && !GenericNames.Contains(n)).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>All processes below the given ones in the process tree.</summary>
    internal static List<ProcInfo> Descendants(IReadOnlyList<ProcInfo> snapshot, HashSet<int> roots)
    {
        var found = new HashSet<int>(roots);
        var result = new List<ProcInfo>();
        bool added;
        do
        {
            added = false;
            foreach (var p in snapshot)
            {
                if (found.Contains(p.Pid) || !found.Contains(p.ParentPid)) continue;
                found.Add(p.Pid);
                result.Add(p);
                added = true;
            }
        } while (added);
        return result;
    }

    private void Raise(LaunchEvent e)
    {
        try { Event?.Invoke(e); } catch { /* a UI handler must not break launching */ }
    }
}
