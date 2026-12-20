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
/// (launchers, updaters, Electron helpers), and closes those when the sim ends. A process is
/// known by its id and its start time, so a process id Windows hands to another program later
/// is never mistaken for ours. A profile app that was already running when the sim started is
/// closed too when "close already running" is on, otherwise it stays open. Other programs are
/// never touched.
/// </para>
/// <para>
/// An app shared by several profiles runs while any of their sims runs, also while one of them
/// still waits for its start delay. It is closed after the last of them ends, unless one of the
/// profiles that used it says "keep open". Profile changes apply from the next session: each
/// session works on a copy of its profile.
/// </para>
/// </summary>
public sealed class LaunchManager
{
    private static IReadOnlySet<string> GenericNames => ProcessName.Generic;

    /// <summary>How long ended processes are remembered, so children that show up late are still found.</summary>
    private static readonly TimeSpan ParentMemory = TimeSpan.FromSeconds(30);

    /// <summary>A process ONE knows: its name and start time (0 = start time unknown).</summary>
    private readonly record struct Known(string Name, long StartTime);

    private sealed class Instance
    {
        public required AppEntry App { get; init; }
        public required DateTime Created { get; init; }
        public HashSet<string> Owners { get; } = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>One of the profiles that used it wants it to stay open.</summary>
        public bool KeepOpen { get; set; }
        /// <summary>Processes that belong to this app.</summary>
        public Dictionary<int, Known> Pids { get; } = new();
        /// <summary>Processes of this app that have ended, kept a while so their children are still found.</summary>
        public Dictionary<int, DateTime> Ended { get; } = new();
        /// <summary>Processes that existed before the start (pid -> start time); never ours.</summary>
        public Dictionary<int, long> Before { get; init; } = new();
        public HashSet<string> Names { get; } = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>
        /// Set when its last sim ended but the process list could not be read: the app is closed at
        /// the next successful check, unless a sim needs it again before that.
        /// </summary>
        public string? CloseFor { get; set; }
    }

    /// <summary>The process list of one check, indexed once for every app.</summary>
    private sealed class Index
    {
        public Index(IReadOnlyList<ProcInfo> snapshot)
        {
            All = snapshot;
            ById = new Dictionary<int, ProcInfo>(snapshot.Count);
            foreach (var p in snapshot) ById[p.Pid] = p;
            Children = snapshot.ToLookup(p => p.ParentPid);
        }

        public IReadOnlyList<ProcInfo> All { get; }
        public Dictionary<int, ProcInfo> ById { get; }
        public ILookup<int, ProcInfo> Children { get; }
    }

    private readonly IProcessHost _host;
    private readonly Func<string, IReadOnlyList<AppEntry>> _profile;
    private readonly Func<TimeSpan> _grace;
    private readonly Func<DateTime> _now;
    private readonly Func<bool> _closeAlreadyRunning;
    private readonly object _gate = new();
    private readonly Dictionary<string, Instance> _instances = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, CancellationTokenSource> _active = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Sims waiting for their start delay, per app: app key -> sim id -> the sim's profile entry.</summary>
    private readonly Dictionary<string, Dictionary<string, AppEntry>> _waiting = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Apps being closed right now: a new start waits for that to finish.</summary>
    private readonly Dictionary<string, Task> _closing = new(StringComparer.OrdinalIgnoreCase);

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

        // A copy, so changes to the profile during the session can't change what this session does.
        var apps = _profile(sim.Id)
            .Where(a => a.Enabled && !string.IsNullOrWhiteSpace(a.ExePath))
            .Select(a => a.Copy())
            .ToList();
        return Task.WhenAll(apps.Select(a => StartOneAsync(sim, a, cts.Token)));
    }

    private async Task StartOneAsync(WatchedSim sim, AppEntry app, CancellationToken token)
    {
        var key = KeyOf(app);
        lock (_gate)
        {
            if (token.IsCancellationRequested) return;
            // Already running for another sim: this sim needs it from now on, no matter its delay.
            if (LiveInstance(key) is { } running)
            {
                Join(running, sim.Id, app);
                return;
            }
            if (!_waiting.TryGetValue(key, out var waiting)) _waiting[key] = waiting = new(StringComparer.OrdinalIgnoreCase);
            waiting[sim.Id] = app;
        }

        try
        {
            if (app.DelaySeconds > 0) await Task.Delay(TimeSpan.FromSeconds(app.DelaySeconds), token);
        }
        catch (OperationCanceledException)
        {
            lock (_gate) StopWaiting(key, sim.Id);
            return;
        }

        while (true)
        {
            Task closing;
            lock (_gate)
            {
                if (token.IsCancellationRequested)
                {
                    StopWaiting(key, sim.Id);
                    return;
                }
                if (!_closing.TryGetValue(key, out closing!))
                {
                    StartLocked(sim, app, key);
                    StopWaiting(key, sim.Id);
                    return;
                }
            }
            // The app is being closed for a sim that just ended: start it again once that is done.
            try { await closing; } catch { /* reported by the close */ }
        }
    }

    private void StartLocked(WatchedSim sim, AppEntry app, string key)
    {
        if (LiveInstance(key) is { } running)
        {
            Join(running, sim.Id, app); // started meanwhile for another sim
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
            var adopted = NewInstance(key, app, snapshot.Where(p => !already.Contains(p.Pid)));
            foreach (var p in snapshot.Where(p => already.Contains(p.Pid))) adopted.Pids[p.Pid] = new Known(p.Name, p.StartTime);
            foreach (var p in Descendants(snapshot, already))
            {
                adopted.Pids[p.Pid] = new Known(p.Name, p.StartTime);
                adopted.Before.Remove(p.Pid);
            }
            Join(adopted, sim.Id, app);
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

        var inst = NewInstance(key, app, snapshot);
        if (pid is int id)
        {
            // Its start time is read at the next check; until then the name identifies it.
            inst.Pids[id] = new Known(ProcessName.FromPath(app.ExePath), 0);
            inst.Before.Remove(id);
        }
        Join(inst, sim.Id, app);
        Raise(new LaunchEvent(LaunchEventKind.Started, sim.Name, app.Name));
    }

    private Instance NewInstance(string key, AppEntry app, IEnumerable<ProcInfo> before)
    {
        var inst = new Instance { App = app, Created = _now() };
        foreach (var p in before) inst.Before[p.Pid] = p.StartTime;
        // Sims still waiting for their start delay need this app too: it must not close while they wait.
        if (_waiting.TryGetValue(key, out var waiting))
            foreach (var (simId, entry) in waiting) Join(inst, simId, entry);
        _instances[key] = inst;
        return inst;
    }

    private static void Join(Instance inst, string simId, AppEntry entry)
    {
        inst.Owners.Add(simId);
        if (!entry.CloseOnExit) inst.KeepOpen = true;
        inst.CloseFor = null; // needed again: forget a close that could not happen yet
    }

    private void StopWaiting(string key, string simId)
    {
        if (_waiting.TryGetValue(key, out var waiting) && waiting.Remove(simId) && waiting.Count == 0) _waiting.Remove(key);
    }

    /// <summary>
    /// The app's instance, if its processes still run. An instance whose processes have all ended
    /// (the user closed the app) is dropped, so the app is started again. Must hold the gate.
    /// </summary>
    private Instance? LiveInstance(string key)
    {
        if (!_instances.TryGetValue(key, out var inst)) return null;
        // Just started through a Windows task: its process may not show yet.
        if (inst.Pids.Count == 0 && _now() - inst.Created < ParentMemory) return inst;
        IReadOnlyList<ProcInfo> snapshot;
        try { snapshot = _host.Snapshot(); }
        catch { return inst; } // can't tell: keep it
        var index = new Index(snapshot);
        RefreshOne(inst, index, new List<LearnedNames>());
        if (AlivePids(inst, index).Count > 0) return inst;
        _instances.Remove(key);
        return null;
    }

    /// <summary>
    /// Follows the started apps' child processes. Call with every new process snapshot
    /// (the watcher does this every couple of seconds). Also closes apps whose close had to wait
    /// because the process list could not be read when their sim ended.
    /// </summary>
    public void Refresh(IReadOnlyList<ProcInfo> snapshot)
    {
        var learned = new List<LearnedNames>();
        var closeNow = new List<(string SimName, Instance Inst, List<ProcInfo> Procs, TaskCompletionSource Done)>();
        lock (_gate)
        {
            var index = new Index(snapshot);
            foreach (var inst in _instances.Values) RefreshOne(inst, index, learned);

            foreach (var (key, inst) in _instances.Where(kv => kv.Value.CloseFor != null && kv.Value.Owners.Count == 0).ToList())
            {
                _instances.Remove(key);
                if (PrepareClose(key, inst, inst.CloseFor!, index) is { } c) closeNow.Add((inst.CloseFor!, inst, c.Procs, c.Done));
            }
        }
        foreach (var l in learned)
        {
            try { Learned?.Invoke(l); } catch { /* listener errors must not stop tracking */ }
        }
        foreach (var c in closeNow) _ = CloseAsync(c.SimName, KeyOf(c.Inst.App), c.Inst, c.Procs, c.Done);
    }

    private void RefreshOne(Instance inst, Index index, List<LearnedNames> learned)
    {
        var now = _now();

        // Check every known process first: a pid that now belongs to a different process (same id,
        // other start time or name) was reused by Windows. Its old process has ended.
        var reused = new Dictionary<int, ProcInfo>();
        foreach (var (pid, known) in inst.Pids.ToList())
        {
            if (!index.ById.TryGetValue(pid, out var p))
            {
                inst.Ended.TryAdd(pid, now);
                continue;
            }
            if (Same(known, p))
            {
                inst.Ended.Remove(pid);
                if (known.StartTime == 0 && p.StartTime != 0) inst.Pids[pid] = known with { StartTime = p.StartTime };
                continue;
            }
            reused[pid] = p;
            inst.Ended.TryAdd(pid, now);
        }

        // Add children (and their children) of every known process, alive or recently ended.
        var queue = new Queue<int>(inst.Pids.Keys);
        while (queue.Count > 0)
        {
            var parent = queue.Dequeue();
            foreach (var child in index.Children[parent])
            {
                if (inst.Pids.ContainsKey(child.Pid) || IsBefore(inst, child)) continue;
                // The parent's pid now belongs to another program: only a child that is older than that
                // program can still be one of ours.
                if (reused.TryGetValue(parent, out var stranger) &&
                    (child.StartTime == 0 || stranger.StartTime == 0 || child.StartTime >= stranger.StartTime)) continue;
                var parentKnown = inst.Pids[parent];
                if (child.StartTime != 0 && parentKnown.StartTime != 0 && child.StartTime < parentKnown.StartTime) continue; // older than its "parent"
                inst.Pids[child.Pid] = new Known(child.Name, child.StartTime);
                queue.Enqueue(child.Pid);
            }
        }

        // Adopt new processes with the app's own name: needed when the app was started
        // indirectly (e.g. as administrator through a Windows task) and is not our child.
        var ownNames = OwnNames(inst.App);
        foreach (var p in index.All)
        {
            if (!inst.Pids.ContainsKey(p.Pid) && !IsBefore(inst, p) && ownNames.Contains(p.Name))
                inst.Pids[p.Pid] = new Known(p.Name, p.StartTime);
        }

        // Forget ended processes after a while.
        foreach (var (pid, since) in inst.Ended.ToList())
        {
            if (now - since <= ParentMemory) continue;
            inst.Ended.Remove(pid);
            inst.Pids.Remove(pid);
        }

        var newNames = inst.Pids
            .Where(kv => !inst.Ended.ContainsKey(kv.Key))
            .Select(kv => kv.Value.Name)
            .Where(n => !GenericNames.Contains(n) && inst.Names.Add(n))
            .ToList();
        if (newNames.Count > 0) learned.Add(new LearnedNames(inst.App.ExePath, inst.Names.ToList()));
    }

    /// <summary>Same process: same name, and the same start time where both are known.</summary>
    private static bool Same(Known known, ProcInfo p) =>
        p.Name.Equals(known.Name, StringComparison.OrdinalIgnoreCase) &&
        (known.StartTime == 0 || p.StartTime == 0 || known.StartTime == p.StartTime);

    private static bool IsBefore(Instance inst, ProcInfo p) =>
        inst.Before.TryGetValue(p.Pid, out var start) && (start == 0 || p.StartTime == 0 || start == p.StartTime);

    /// <summary>The app's processes that run right now, as they are in this check.</summary>
    private static List<ProcInfo> AlivePids(Instance inst, Index index) =>
        inst.Pids
            .Where(kv => !inst.Ended.ContainsKey(kv.Key) && index.ById.TryGetValue(kv.Key, out var p) && Same(kv.Value, p))
            .Select(kv => index.ById[kv.Key])
            .ToList();

    public async Task OnSimStoppedAsync(WatchedSim sim)
    {
        var toClose = new List<(string Key, Instance Inst, List<ProcInfo> Procs, TaskCompletionSource Done)>();
        lock (_gate)
        {
            if (_active.Remove(sim.Id, out var cts))
            {
                cts.Cancel();
                cts.Dispose();
            }
            foreach (var key in _waiting.Keys.ToList()) StopWaiting(key, sim.Id);

            // Free the sim's apps first, so a failure below can't leave them tied to it.
            var last = new List<(string Key, Instance Inst)>();
            foreach (var (key, inst) in _instances.ToList())
            {
                if (!inst.Owners.Remove(sim.Id) || inst.Owners.Count > 0) continue;
                if (inst.KeepOpen)
                {
                    _instances.Remove(key);
                    Raise(new LaunchEvent(LaunchEventKind.KeptOpen, sim.Name, inst.App.Name));
                }
                else last.Add((key, inst));
            }
            if (last.Count == 0) goto close;

            Index index;
            try { index = new Index(_host.Snapshot()); }
            catch (Exception e)
            {
                // Without a current process list ONE can't tell which processes are still the app's:
                // close them at the next successful check instead (see Refresh).
                foreach (var (_, inst) in last)
                {
                    inst.CloseFor = sim.Name;
                    Raise(new LaunchEvent(LaunchEventKind.Failed, sim.Name, inst.App.Name,
                        $"Could not read the process list ({e.Message}). ONE closes it at the next check."));
                }
                goto close;
            }

            foreach (var (key, inst) in last)
            {
                _instances.Remove(key);
                if (PrepareClose(key, inst, sim.Name, index) is { } c) toClose.Add((key, inst, c.Procs, c.Done));
            }
        }

        close:
        await Task.WhenAll(toClose.Select(t => CloseAsync(sim.Name, t.Key, t.Inst, t.Procs, t.Done)));
    }

    /// <summary>Finds the app's processes and marks it as closing. Null when nothing runs any more. Must hold the gate.</summary>
    private (List<ProcInfo> Procs, TaskCompletionSource Done)? PrepareClose(string key, Instance inst, string simName, Index index)
    {
        RefreshOne(inst, index, new List<LearnedNames>());
        var procs = AlivePids(inst, index);
        if (procs.Count == 0)
        {
            Raise(new LaunchEvent(LaunchEventKind.AlreadyClosed, simName, inst.App.Name));
            return null;
        }
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _closing[key] = done.Task;
        return (procs, done);
    }

    private async Task CloseAsync(string simName, string key, Instance inst, List<ProcInfo> procs, TaskCompletionSource done)
    {
        try
        {
            await _host.CloseAsync(inst.App, procs, _grace(), CancellationToken.None);
            Raise(new LaunchEvent(LaunchEventKind.Closed, simName, inst.App.Name));
        }
        catch (Exception e)
        {
            Raise(new LaunchEvent(LaunchEventKind.Failed, simName, inst.App.Name, e.Message));
        }
        finally
        {
            lock (_gate)
            {
                if (_closing.TryGetValue(key, out var t) && t == done.Task) _closing.Remove(key);
            }
            done.TrySetResult();
        }
    }

    private static HashSet<string> OwnNames(AppEntry app) =>
        app.EffectiveProcessNames.Where(n => n.Length > 0 && !GenericNames.Contains(n)).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>All processes below the given ones in the process tree.</summary>
    internal static List<ProcInfo> Descendants(IReadOnlyList<ProcInfo> snapshot, HashSet<int> roots)
    {
        var children = snapshot.ToLookup(p => p.ParentPid);
        var byId = snapshot.GroupBy(p => p.Pid).ToDictionary(g => g.Key, g => g.First());
        var found = new HashSet<int>(roots);
        var result = new List<ProcInfo>();
        var queue = new Queue<int>(roots);
        while (queue.Count > 0)
        {
            var parent = queue.Dequeue();
            byId.TryGetValue(parent, out var parentInfo);
            foreach (var p in children[parent])
            {
                if (!found.Add(p.Pid)) continue;
                // A process older than its "parent" got that parent id from an earlier, ended process.
                if (parentInfo != null && p.StartTime != 0 && parentInfo.StartTime != 0 && p.StartTime < parentInfo.StartTime) continue;
                result.Add(p);
                queue.Enqueue(p.Pid);
            }
        }
        return result;
    }

    private void Raise(LaunchEvent e)
    {
        try { Event?.Invoke(e); } catch { /* a UI handler must not break launching */ }
    }
}
