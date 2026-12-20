using One.Core.Models;

namespace One.Core.Services;

/// <summary>A sim that can be watched: its id, name and process names.</summary>
public sealed record WatchedSim(string Id, string Name, IReadOnlyList<string> ProcessNames);

/// <summary>
/// Polls the process list and reports when a sim starts or stops.
/// Polling every couple of seconds costs almost nothing and needs no admin rights,
/// unlike WMI process events.
/// </summary>
public sealed class SimWatcher : IDisposable
{
    private readonly IProcessHost _host;
    private readonly object _gate = new();
    private readonly HashSet<string> _running = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<WatchedSim> _sims = Array.Empty<WatchedSim>();
    private Timer? _timer;
    private int _polling;

    public SimWatcher(IProcessHost host) => _host = host;

    public event Action<WatchedSim>? SimStarted;
    public event Action<WatchedSim>? SimStopped;
    /// <summary>Raised after every poll with the process list, before start/stop events.</summary>
    public event Action<IReadOnlyList<ProcInfo>>? Polled;
    public event Action<Exception>? Error;

    public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(2);

    public IReadOnlyCollection<string> RunningSimIds
    {
        get { lock (_gate) return _running.ToList(); }
    }

    public void SetSims(IEnumerable<WatchedSim> sims)
    {
        lock (_gate) _sims = sims.ToList();
    }

    public void Start()
    {
        _timer ??= new Timer(_ => Poll(), null, TimeSpan.Zero, Interval);
    }

    /// <summary>Checks once. Public so tests (and "scan now") can call it directly.</summary>
    public void Poll()
    {
        if (Interlocked.Exchange(ref _polling, 1) == 1) return; // previous poll still busy
        try
        {
            List<WatchedSim> started = new(), stopped = new();
            IReadOnlyList<ProcInfo> snapshot;
            try
            {
                snapshot = _host.Snapshot();
                var names = snapshot.NamesOf();
                lock (_gate)
                {
                    foreach (var sim in _sims)
                    {
                        var isRunning = sim.ProcessNames.Any(p => names.Contains(ProcessName.Normalize(p)));
                        if (isRunning && _running.Add(sim.Id)) started.Add(sim);
                        else if (!isRunning && _running.Remove(sim.Id)) stopped.Add(sim);
                    }
                }
            }
            catch (Exception e)
            {
                Error?.Invoke(e);
                return;
            }
            Raise(Polled, snapshot);
            foreach (var s in started) Raise(SimStarted, s);
            foreach (var s in stopped) Raise(SimStopped, s);
        }
        finally
        {
            Interlocked.Exchange(ref _polling, 0);
        }
    }

    /// <summary>
    /// Calls every listener on its own. Poll runs on a timer thread, where an exception would end
    /// the whole app, so a failing listener is only reported and the others still run.
    /// </summary>
    private void Raise<T>(Action<T>? handlers, T arg)
    {
        if (handlers == null) return;
        foreach (var h in handlers.GetInvocationList().Cast<Action<T>>())
        {
            try { h(arg); }
            catch (Exception e)
            {
                try { Error?.Invoke(e); } catch { /* nothing left to report to */ }
            }
        }
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _timer = null;
    }
}
