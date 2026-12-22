using System.Collections.ObjectModel;
using System.Windows;
using One.Core.Detection;
using One.Core.Models;
using One.Core.Services;
using One.Platform;

namespace One;

public partial class App : Application
{
    private const string MutexName = "ONE-SimRacing-Launcher-SingleInstance";
    private Mutex? _singleInstance;
    private bool _ownsMutex;
    private const string ShowEventName = "ONE-SimRacing-Launcher-Show";
    private EventWaitHandle? _showRequest;
    private RegisteredWaitHandle? _showWait;
    private TrayIcon? _tray;
    private MainWindow? _window;
    private readonly object _settingsLock = new();

    public static new App Current => (App)Application.Current;

    public Catalog Catalog { get; private set; } = new();
    /// <summary>Logos from the apps' and sims' websites.</summary>
    public WebIconService WebIcons { get; } = new();
    public SettingsStore Store { get; } = new();
    public Settings Settings { get; private set; } = new();
    public WindowsProcessHost Host { get; } = new();
    public SimWatcher Watcher { get; private set; } = null!;
    public PlayTimeTracker PlayTime { get; private set; } = null!;

    /// <summary>Public GitHub repository whose releases carry new versions (ONE-Setup.exe).</summary>
    public const string UpdateRepo = "LostGaming865/ONE";
    public Updater Updater { get; } = new(UpdateRepo);
    public UpdateState Update { get; } = new();
    public static Version CurrentVersion { get; } =
        Updater.Normalize(System.Reflection.Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0));
    private Timer? _updateTimer;
    public LaunchManager Launcher { get; private set; } = null!;

    public ObservableCollection<SimItem> Sims { get; } = new();
    public ObservableCollection<DetectedAppItem> DetectedApps { get; } = new();
    public ObservableCollection<DownloadItem> Downloads { get; } = new();
    public ObservableCollection<LogLine> Log { get; } = new();
    /// <summary>The per-app "Start with Windows" switches on the Detected apps page.</summary>
    public StartupApps AppAutostart { get; } = new(new StartupRegistry());

    public bool IsScanning { get; private set; }

    /// <summary>Raised (on the UI thread) whenever something the window shows may have changed.</summary>
    public event Action? StateChanged;

    public void NotifyStateChanged()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(NotifyStateChanged); return; }
        StateChanged?.Invoke();
    }

    public object SettingsLock => _settingsLock;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _singleInstance = new Mutex(true, MutexName, out var isFirst);
        _ownsMutex = isFirst;
        if (!isFirst)
        {
            // ONE already runs next to the clock: open its window instead of starting a second one.
            if (!e.Args.Contains("--minimized")) ShowOtherInstance();
            Shutdown();
            return;
        }
        _showRequest = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        _showWait = ThreadPool.RegisterWaitForSingleObject(_showRequest,
            (_, _) => Dispatcher.BeginInvoke(ShowMainWindow), null, Timeout.Infinite, executeOnlyOnce: false);

        DispatcherUnhandledException += (_, ex) =>
        {
            AddLog("Error: " + ex.Exception);
            ex.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => WriteLogFile(new LogLine(DateTime.Now, "Crash: " + ex.ExceptionObject));

        Theme.Refresh();
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, args) =>
        {
            if (args.Category != Microsoft.Win32.UserPreferenceCategory.General) return;
            Dispatcher.BeginInvoke(() =>
            {
                if (!Theme.Refresh()) return;
                _window?.OnThemeChanged();
            });
        };

        Catalog = Catalog.LoadBuiltIn();
        Settings = Store.Load();
        foreach (var app in Catalog.Apps) Downloads.Add(new DownloadItem { App = app });

        PlayTime = new PlayTimeTracker();
        PlayTime.Error += ex => AddLog("Could not save the play time: " + ex.Message);
        Watcher = new SimWatcher(Host);
        Launcher = new LaunchManager(Host, ProfileSnapshot, () => TimeSpan.FromSeconds(Settings.CloseGraceSeconds),
            closeAlreadyRunning: () => Settings.CloseAlreadyRunning, simNames: () => Host.SimNames);
        Host.SimNames = Catalog.Sims.SelectMany(s => s.ProcessNames).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Watcher.SimStarted += OnSimStarted;
        Watcher.SimStopped += OnSimStopped;
        Watcher.Error += OnWatcherError;
        Watcher.Polled += Launcher.Refresh;
        Watcher.Polled += _ => { if (PlayTime.Tick()) NotifyStateChanged(); };
        Watcher.Polled += MeasureUsage;
        Watcher.Polled += UpdateRunningApps;
        Launcher.Event += OnLaunchEvent;
        Launcher.Learned += OnLearned;

        _tray = new TrayIcon(ShowMainWindow, () => _ = RescanAsync(), ExitApp);

        try { Autostart.Apply(Settings.StartWithWindows); }
        catch (Exception ex) { AddLog("Could not set autostart: " + ex.Message); }

        var minimized = e.Args.Contains("--minimized") && Settings.StartMinimized;
        if (!minimized) ShowMainWindow();

        _ = RescanAsync();
        AddLog($"ONE {CurrentVersion.ToString(3)} started.");
        var updated = e.Args.Contains("--updated");
        if (updated) AddLog($"Update installed: this is ONE {CurrentVersion.ToString(3)}.");
        _ = LoadCurrentNotesAsync(updated);
        _updateTimer = new Timer(_ => _ = CheckForUpdateAsync(manual: false), null, TimeSpan.FromSeconds(20), TimeSpan.FromHours(6));
        _ = Task.Run(() => WebIcons.FillAsync(Catalog, NotifyStateChanged, AddLog, CancellationToken.None));
    }

    private IReadOnlyList<AppEntry> ProfileSnapshot(string simId)
    {
        // Copies, made under the lock: the session keeps its own values while the profile is edited.
        lock (_settingsLock) return Settings.ProfileFor(simId).Select(a => a.Copy()).ToList();
    }

    private string? _lastWatcherError;
    private DateTime _lastWatcherErrorAt;

    /// <summary>ONE checks every 2 seconds, so a lasting error would fill the log: the same one only every 10 minutes.</summary>
    private void OnWatcherError(Exception e)
    {
        if (e.Message == _lastWatcherError && DateTime.UtcNow - _lastWatcherErrorAt < TimeSpan.FromMinutes(10)) return;
        _lastWatcherError = e.Message;
        _lastWatcherErrorAt = DateTime.UtcNow;
        AddLog("Process monitoring: " + e.Message);
    }

    public void SaveSettings()
    {
        _candidates = null; // the profiles changed
        lock (_settingsLock) Store.Save(Settings);
        NotifyStateChanged();
    }

    public void ReplaceProfile(string simId, IEnumerable<AppEntry> entries)
    {
        lock (_settingsLock) Settings.Profiles[simId] = entries.ToList();
        SaveSettings();
    }

    /// <summary>Sim racing apps that are open right now (for the bar on the right).</summary>
    public IReadOnlyList<AppCandidate> RunningApps { get; private set; } = Array.Empty<AppCandidate>();

    /// <summary>The apps to look for. Built on the UI thread when the scan or a profile changed; null = build again.</summary>
    private volatile IReadOnlyList<AppCandidate>? _candidates;

    /// <summary>Runs on the poll thread and only wakes the window's thread when an app was opened or closed.</summary>
    private void UpdateRunningApps(IReadOnlyList<ProcInfo> snapshot)
    {
        if (_candidates is { } known && SameApps(One.Core.Services.RunningApps.Find(known, snapshot))) return;
        Dispatcher.BeginInvoke(() =>
        {
            var now = One.Core.Services.RunningApps.Find(_candidates ??= BuildCandidates(), snapshot);
            if (SameApps(now)) return;
            RunningApps = now;
            NotifyStateChanged();
        });
    }

    private bool SameApps(List<AppCandidate> now) => now.SequenceEqual(RunningApps);

    private List<AppCandidate> BuildCandidates()
    {
        var candidates = new List<AppCandidate>();
        List<AppEntry> profileApps;
        lock (_settingsLock) profileApps = Settings.Profiles.Values.SelectMany(p => p).ToList();

        foreach (var d in DetectedApps)
        {
            var def = Catalog.Apps.FirstOrDefault(a => a.Id == d.CatalogId);
            var learned = profileApps.Where(a => a.ExePath.Equals(d.ExePath, StringComparison.OrdinalIgnoreCase)).SelectMany(a => a.ProcessNames);
            var more = d.ProcessNames.Concat(def?.ExeNames ?? new()).Concat(def?.ProcessNames ?? new()).Concat(learned);
            candidates.Add(new AppCandidate(d.CatalogId, d.Name, d.CatalogId, d.ExePath, One.Core.Services.RunningApps.NamesFor(d.ExePath, more, Host.SimNames)));
        }
        // Apps the user added by hand.
        foreach (var a in profileApps.Where(a => !DetectedApps.Any(d => d.ExePath.Equals(a.ExePath, StringComparison.OrdinalIgnoreCase))))
            candidates.Add(new AppCandidate(a.CatalogId ?? a.ExePath.ToLowerInvariant(), a.Name, a.CatalogId, a.ExePath,
                One.Core.Services.RunningApps.NamesFor(a.ExePath, a.ProcessNames, Host.SimNames)));
        return candidates;
    }

    private UsageMeter? _usage;
    private volatile IReadOnlyList<AppCandidate> _simCandidates = Array.Empty<AppCandidate>();
    private volatile bool _windowVisible;

    /// <summary>ONE itself, with its web view processes (msedgewebview2), for the title bar load.</summary>
    private static readonly AppCandidate Self = new("one", "ONE", null, Environment.ProcessPath,
        new[] { ProcessName.FromPath(Environment.ProcessPath ?? "ONE.exe") });

    /// <summary>
    /// CPU and memory of the open sim racing apps, for the title bar. Runs on the poll thread and
    /// only while the window can be seen, so ONE costs nothing extra while you race with it closed or minimized.
    /// </summary>
    private void MeasureUsage(IReadOnlyList<ProcInfo> snapshot)
    {
        _usage ??= new UsageMeter(Host.LastUsage);
        if (!_windowVisible)
        {
            _usage.Reset();
            return;
        }
        // ONE last: apps it started are its child processes, but they count for themselves.
        var report = _usage.Measure(RunningApps.Append(Self).ToList(), _simCandidates, snapshot, Host.SimNames);
        Dispatcher.BeginInvoke(() => _window?.ShowUsage(report));
    }

    // ---- Updates ------------------------------------------------------------

    /// <summary>Asks GitHub for a newer ONE. Quiet on its own schedule, logs errors when asked by hand.</summary>
    public async Task CheckForUpdateAsync(bool manual)
    {
        if (!manual && !Settings.CheckForUpdates) return;
        if (Update.Status is UpdateStatus.Checking or UpdateStatus.Downloading or UpdateStatus.Installing) return;
        var before = Update.Info;
        Update.Status = UpdateStatus.Checking;
        Update.Error = null;
        NotifyStateChanged();
        try
        {
            var info = await Updater.CheckAsync(CurrentVersion, CancellationToken.None);
            Update.LastChecked = DateTimeOffset.Now;
            if (info != null && info.Version == LastAttemptedUpdate())
            {
                // Installed once already, but ONE still has its old version: the setup in that
                // release is an older build. Offering it again would only loop.
                Update.Info = null;
                Update.Status = UpdateStatus.Failed;
                Update.Error = $"Release {info.Tag} contains an older ONE-Setup.exe (this is {CurrentVersion.ToString(3)}). Upload the setup of version {info.Version.ToString(3)} to that release.";
                if (manual || before?.Version != info.Version) AddLog(Update.Error);
                NotifyStateChanged();
                return;
            }
            Update.Info = info;
            Update.Status = info == null ? UpdateStatus.UpToDate : UpdateStatus.Available;
            if (info != null && info.Version != before?.Version)
            {
                AddLog($"ONE {info.Version.ToString(3)} is available.");
                if (Settings.ShowNotifications)
                    _tray?.Notify("ONE update", $"ONE {info.Version.ToString(3)} is ready. Open ONE and click Update now.");
            }
            else if (info == null && manual) AddLog($"ONE {CurrentVersion.ToString(3)} is up to date.");
        }
        catch (Exception e)
        {
            Update.LastChecked = DateTimeOffset.Now;
            Update.Status = Update.Info != null ? UpdateStatus.Available : UpdateStatus.Failed;
            Update.Error = "Could not check for updates: " + e.Message;
            if (manual) AddLog(Update.Error);
        }
        NotifyStateChanged();
    }

    /// <summary>Gets the notes of the running version, so Settings (and the first start after an update) can show them.</summary>
    private async Task LoadCurrentNotesAsync(bool justUpdated)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(justUpdated ? 1 : 10));
            Update.CurrentNotes = await Updater.NotesForAsync(CurrentVersion, CancellationToken.None) ?? "";
            Update.ShowWhatsNew = justUpdated;
            NotifyStateChanged();
        }
        catch (Exception e)
        {
            if (justUpdated) AddLog("Could not load the release notes: " + e.Message);
        }
    }

    /// <summary>Downloads the new setup, checks it, runs it silently and quits; the setup starts the new ONE.</summary>
    public async Task InstallUpdateAsync()
    {
        if (Update.Info is not { } info || Update.Status is UpdateStatus.Downloading or UpdateStatus.Installing) return;
        Update.Status = UpdateStatus.Downloading;
        Update.Progress = 0;
        Update.Error = null;
        NotifyStateChanged();
        AddLog($"Downloading ONE {info.Version.ToString(3)} …");
        try
        {
            var lastShown = -1;
            var progress = new SyncProgress(f =>
            {
                Update.Progress = f;
                var percent = (int)(f * 100);
                if (percent / 5 == lastShown / 5) return; // refresh the UI in 5 % steps
                lastShown = percent;
                NotifyStateChanged();
            });
            var setup = await Updater.DownloadAsync(info, progress, CancellationToken.None);
            Update.Status = UpdateStatus.Installing;
            NotifyStateChanged();
            try { File.WriteAllText(AttemptFile, info.Version.ToString(3)); } catch (IOException) { }
            AddLog($"Installing ONE {info.Version.ToString(3)}. ONE restarts in a moment.");
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(setup, "/S /SHOW") { UseShellExecute = true });
            await Task.Delay(500);
            await Dispatcher.InvokeAsync(ExitApp);
        }
        catch (Exception e)
        {
            Update.Status = UpdateStatus.Available;
            Update.Error = "The update failed: " + e.Message;
            AddLog(Update.Error);
            NotifyStateChanged();
        }
    }

    private static readonly string AttemptFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ONE", "updates", "attempted.txt");

    /// <summary>The version ONE last tried to install, if that did not make ONE that version.</summary>
    private static Version? LastAttemptedUpdate()
    {
        try
        {
            var v = File.Exists(AttemptFile) ? Updater.ParseVersion(File.ReadAllText(AttemptFile)) : null;
            return v != null && v > CurrentVersion ? v : null;
        }
        catch (IOException) { return null; }
    }

    /// <summary>IProgress that reports on the calling thread (Progress&lt;T&gt; would post to the UI thread late).</summary>
    private sealed class SyncProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }

    /// <summary>Starts a sim: through Steam for Steam games, else its launcher or exe.</summary>
    public void LaunchSim(string simId)
    {
        var sim = Sims.FirstOrDefault(s => s.Id == simId) ?? throw new InvalidOperationException("Unknown sim.");
        if (sim.IsRunning && WindowFocus.BringToFront(sim.ProcessNames)) return;
        var def = Catalog.Sims.FirstOrDefault(s => s.Id == simId);

        string target;
        if (def?.LaunchPath is { Length: > 0 } lp && File.Exists(Environment.ExpandEnvironmentVariables(lp)))
            target = Environment.ExpandEnvironmentVariables(lp);
        else if (def?.SteamAppId is int appId && sim.Source == "Steam")
            target = $"steam://rungameid/{appId}";
        else if (sim.ExePath is { Length: > 0 } exe && File.Exists(exe))
            target = exe;
        else
            throw new InvalidOperationException($"ONE doesn't know how to start {sim.Name}.");

        var psi = new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true };
        if (File.Exists(target)) psi.WorkingDirectory = Path.GetDirectoryName(target) ?? "";
        System.Diagnostics.Process.Start(psi)?.Dispose();
        AddLog($"Launching {sim.Name} …");
    }

    /// <summary>Brings an open app to the front; starts it again when it has no window (tray apps then usually show it).</summary>
    public void OpenApp(string key)
    {
        var app = RunningApps.FirstOrDefault(a => a.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (app == null) return;
        if (WindowFocus.BringToFront(app.ProcessNames)) return;
        if (app.ExePath is not { Length: > 0 } exe || !File.Exists(exe)) return;

        AppEntry? entry;
        lock (_settingsLock)
            entry = Settings.Profiles.Values.SelectMany(p => p).FirstOrDefault(a => a.ExePath.Equals(exe, StringComparison.OrdinalIgnoreCase));
        var detected = DetectedApps.FirstOrDefault(d => d.ExePath.Equals(exe, StringComparison.OrdinalIgnoreCase));
        Host.Start(new AppEntry
        {
            Name = app.Name,
            ExePath = exe,
            Arguments = entry?.Arguments ?? detected?.Arguments ?? "",
            RunElevated = entry?.RunElevated ?? false,
        });
    }

    /// <summary>Closes an open app from the right bar (like clicking its X, killed after the grace time).</summary>
    public async Task CloseApp(string key)
    {
        var app = RunningApps.FirstOrDefault(a => a.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (app == null) return;
        var processes = One.Core.Services.RunningApps.ProcessesOf(app, new ProcessTree(Host.Snapshot()), Host.SimNames);
        if (processes.Count == 0) return;

        AppEntry? entry = null;
        if (app.ExePath is { Length: > 0 } exe)
            lock (_settingsLock)
                entry = Settings.Profiles.Values.SelectMany(p => p).FirstOrDefault(a => a.ExePath.Equals(exe, StringComparison.OrdinalIgnoreCase));
        entry ??= new AppEntry { Name = app.Name, ExePath = app.ExePath ?? "", ProcessNames = app.ProcessNames.ToList() };

        AddLog($"Closing {app.Name} …");
        await Host.CloseAsync(entry, processes, TimeSpan.FromSeconds(Math.Max(1, Settings.CloseGraceSeconds)), CancellationToken.None);
    }

    /// <summary>Closes every open sim racing app at once ("Kill all" in the right bar). Sims stay open.</summary>
    public async Task CloseAllApps()
    {
        var open = RunningApps.ToList();
        if (open.Count == 0) return;
        AddLog($"Kill all: closing {open.Count} app(s) …");
        await Task.WhenAll(open.Select(a => CloseApp(a.Key)));
    }

    private Task? _scan;
    private bool _scanAgain;

    /// <summary>
    /// Scans for sims and apps in the background, then updates the lists. Only one scan runs at a
    /// time (all callers are on the UI thread); a request during a scan runs one more scan after it.
    /// </summary>
    public Task RescanAsync()
    {
        if (_scan is { IsCompleted: false })
        {
            _scanAgain = true;
            return _scan;
        }
        return _scan = ScanUntilCurrentAsync();
    }

    private async Task ScanUntilCurrentAsync()
    {
        do
        {
            _scanAgain = false;
            await ScanOnceAsync();
        } while (_scanAgain);
    }

    private async Task ScanOnceAsync()
    {
        AddLog("Looking for sims and apps …");
        IsScanning = true;
        NotifyStateChanged();
        try
        {
            await ScanCoreAsync();
        }
        catch (Exception e)
        {
            AddLog("The scan failed: " + e.Message);
        }
        finally
        {
            WatchSims();
            Watcher.Start();
            IsScanning = false;
            NotifyStateChanged();
        }
    }

    /// <summary>Watches exactly the sims in the list. Call when the list changed.</summary>
    private void WatchSims()
    {
        Host.SimNames = Sims.SelectMany(s => s.ProcessNames).Select(ProcessName.Normalize)
            .Where(n => !ProcessName.IsGeneric(n)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _candidates = null; // the detected apps or the sim names changed
        Watcher.SetSims(Sims.Select(s => new WatchedSim(s.Id, s.Name, s.ProcessNames)));
        _simCandidates = Sims.Select(s => new AppCandidate(s.Id, s.Name, null, s.ExePath,
            One.Core.Services.RunningApps.NamesFor(null, s.ProcessNames))).ToList();
    }

    /// <summary>Removes a game the user added by hand, with its profile. The game itself stays on the PC.</summary>
    public void RemoveCustomSim(string simId)
    {
        var sim = Sims.FirstOrDefault(s => s.Id == simId && s.IsCustom) ?? throw new InvalidOperationException("Unknown game.");
        if (sim.IsRunning || Launcher.IsActive(simId))
            throw new InvalidOperationException($"Close {sim.Name} first, then you can remove it.");
        lock (_settingsLock)
        {
            Settings.CustomSims.RemoveAll(c => c.Id == simId);
            Settings.Profiles.Remove(simId);
        }
        Sims.Remove(sim);
        WatchSims();
        SaveSettings();
        AddLog($"{sim.Name} removed from ONE.");
    }

    private async Task ScanCoreAsync()
    {
        var scanner = new Scanner(Catalog, new WindowsProbe());
        var (sims, apps) = await Task.Run(() => (scanner.FindSims(), scanner.FindApps()));
        await Task.Run(RefreshStartup);

        var running = Watcher.RunningSimIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        Sims.Clear();
        var found = sims.DistinctBy(s => s.Definition.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(s => s.Definition.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var def in Catalog.Sims.OrderByDescending(s => found.ContainsKey(s.Id)).ThenBy(s => s.Name))
        {
            found.TryGetValue(def.Id, out var hit);
            Sims.Add(new SimItem
            {
                Id = def.Id,
                Name = def.Name,
                ProcessNames = hit?.EffectiveProcessNames ?? def.ProcessNames,
                ExePath = hit?.ExePath,
                IsInstalled = hit != null,
                Source = hit?.Source ?? "",
                IsRunning = running.Contains(def.Id),
            });
        }
        foreach (var c in Settings.CustomSims)
        {
            Sims.Add(new SimItem
            {
                Id = c.Id,
                Name = c.Name,
                ProcessNames = new[] { ProcessName.FromPath(c.ExePath) },
                ExePath = c.ExePath,
                IsCustom = true,
                IsInstalled = File.Exists(c.ExePath),
                IsRunning = running.Contains(c.Id),
            });
        }

        DetectedApps.Clear();
        foreach (var a in apps.OrderBy(a => a.Definition.Name))
        {
            DetectedApps.Add(new DetectedAppItem
            {
                CatalogId = a.Definition.Id,
                Name = a.Definition.Name,
                Category = a.Definition.Category,
                ExePath = a.ExePath,
                Arguments = a.Arguments,
                ProcessNames = a.ProcessNames,
                Source = a.Source,
                DefaultCloseOnExit = a.Definition.DefaultCloseOnExit,
            });
        }
        var installedIds = apps.Select(a => a.Definition.Id).ToHashSet();
        var installedPaths = apps.DistinctBy(a => a.Definition.Id).ToDictionary(a => a.Definition.Id, a => a.ExePath);
        var recommended = await Task.Run(FindHardwareApps);
        foreach (var d in Downloads)
        {
            d.IsInstalled = installedIds.Contains(d.App.Id);
            d.ExePath = installedPaths.GetValueOrDefault(d.App.Id);
            d.Recommended = recommended.GetValueOrDefault(d.App.Id);
        }
        AddLog($"Found {sims.Count} sim{(sims.Count == 1 ? "" : "s")} and {apps.Count} sim racing app{(apps.Count == 1 ? "" : "s")}.");
    }

    /// <summary>Reads the Windows autostart entries again. Never fails: the switches just show "off".</summary>
    public void RefreshStartup()
    {
        try { AppAutostart.Refresh(); }
        catch (Exception e) { AddLog("Could not read the Windows autostart entries: " + e.Message); }
    }

    /// <summary>Hardware apps that fit the wheel and pedals plugged in right now.</summary>
    private Dictionary<string, string> FindHardwareApps()
    {
        try
        {
            var devices = UsbDevices.PresentWithNames();
            AddLog($"USB devices ({devices.Count}): " +
                   string.Join("; ", devices.OrderBy(d => d.Key.ToString()).Select(d => $"{d.Key} {d.Value}".Trim())));
            var result = HardwareMatcher.Recommend(Catalog.Apps, devices);
            foreach (var reason in result.Values.Distinct()) AddLog(reason + ".");
            if (result.Count == 0) AddLog("No known wheel or pedals found.");
            return result;
        }
        catch (Exception e)
        {
            AddLog("Could not read the connected devices: " + e.Message);
            return new();
        }
    }

    private void OnSimStarted(WatchedSim sim)
    {
        PlayTime.Started(sim.Id);
        var count = ProfileSnapshot(sim.Id).Count(a => a.Enabled);
        Dispatcher.BeginInvoke(() =>
        {
            SetRunning(sim.Id, true);
            AddLog(count == 0
                ? $"{sim.Name} detected. Its profile has no apps."
                : $"{sim.Name} detected. Starting {count} app(s) …");
            if (Settings.ShowNotifications && count > 0)
                _tray?.Notify("ONE", $"{sim.Name} detected, starting {count} app(s).");
        });
        Observe(Launcher.OnSimStartedAsync(sim), $"Starting the apps of {sim.Name}");
    }

    /// <summary>Logs the error of a task nobody waits for, instead of losing it.</summary>
    private void Observe(Task task, string what) =>
        task.ContinueWith(t => AddLog($"{what} failed: {t.Exception?.GetBaseException().Message}"),
            CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);

    /// <summary>Starts a sim's apps by hand, to try a profile without starting the sim.</summary>
    public Task TestStartAsync(SimItem sim)
    {
        AddLog($"Test: starting the apps of {sim.Name}.");
        return Launcher.OnSimStartedAsync(new WatchedSim(sim.Id, sim.Name, sim.ProcessNames));
    }

    public Task TestStopAsync(SimItem sim)
    {
        AddLog($"Test: closing the apps of {sim.Name}.");
        return Launcher.OnSimStoppedAsync(new WatchedSim(sim.Id, sim.Name, sim.ProcessNames));
    }

    /// <summary>Remembers which processes an app really runs as, e.g. the agent behind a launcher.</summary>
    private void OnLearned(LearnedNames learned)
    {
        Dispatcher.BeginInvoke(() =>
        {
            var changed = false;
            lock (_settingsLock)
            {
                foreach (var entry in Settings.Profiles.Values.SelectMany(p => p)
                             .Where(e => string.Equals(e.ExePath.Trim(), learned.ExePath, StringComparison.OrdinalIgnoreCase)))
                {
                    if (entry.ProcessNames.Count == 0)
                    {
                        var own = ProcessName.FromPath(entry.ExePath);
                        if (!own.Equals("Update", StringComparison.OrdinalIgnoreCase)) entry.ProcessNames.Add(own);
                    }
                    foreach (var n in learned.Names.Where(n => !entry.ProcessNames.Contains(n, StringComparer.OrdinalIgnoreCase)))
                    {
                        entry.ProcessNames.Add(n);
                        changed = true;
                    }
                }
            }
            if (changed) SaveSettings();
        });
    }

    private void OnSimStopped(WatchedSim sim)
    {
        var session = PlayTime.Stopped(sim.Id);
        Dispatcher.BeginInvoke(() =>
        {
            SetRunning(sim.Id, false);
            AddLog(session is { } t ? $"{sim.Name} closed after {Duration(t)}." : $"{sim.Name} closed.");
        });
        Observe(Launcher.OnSimStoppedAsync(sim), $"Closing the apps of {sim.Name}");
    }

    private static string Duration(TimeSpan t) =>
        t.TotalHours >= 1 ? $"{(int)t.TotalHours} h {t.Minutes} min" : $"{Math.Max(1, (int)Math.Round(t.TotalMinutes))} min";

    private void SetRunning(string id, bool running)
    {
        foreach (var s in Sims.Where(s => s.Id == id)) s.IsRunning = running;
        NotifyStateChanged();
    }

    private void OnLaunchEvent(LaunchEvent e)
    {
        var text = e.Kind switch
        {
            LaunchEventKind.Started => $"{e.AppName} started (for {e.SimName}).",
            LaunchEventKind.AlreadyRunning => $"{e.AppName} was already running, so ONE leaves it open.",
            LaunchEventKind.Adopted => $"{e.AppName} was already running and will close with {e.SimName}.",
            LaunchEventKind.Closed => $"{e.AppName} closed.",
            LaunchEventKind.KeptOpen => $"{e.AppName} stays open (as set in the profile).",
            LaunchEventKind.AlreadyClosed => $"{e.AppName} was already closed.",
            _ => $"{e.AppName}: {e.Detail}",
        };
        Dispatcher.BeginInvoke(() =>
        {
            AddLog(text);
            if (Settings.ShowNotifications && e.Kind is LaunchEventKind.Started or LaunchEventKind.Failed)
                _tray?.Notify(e.Kind == LaunchEventKind.Failed ? "App could not start" : "ONE", text);
        });
    }

    public void AddLog(string text)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => AddLog(text));
            return;
        }
        var line = new LogLine(DateTime.Now, text);
        Log.Insert(0, line);
        while (Log.Count > 500) Log.RemoveAt(Log.Count - 1);
        WriteLogFile(line);
        NotifyStateChanged();
    }

    /// <summary>Also keeps the log in %AppData%\ONE\one.log, so problems can be looked at later.</summary>
    private void WriteLogFile(LogLine line)
    {
        try
        {
            var path = Path.Combine(Path.GetDirectoryName(Store.FilePath)!, "one.log");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var info = new FileInfo(path);
            if (info.Exists && info.Length > 1_000_000) File.Move(path, path + ".old", overwrite: true);
            File.AppendAllText(path, string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"{line.Time:yyyy-MM-dd HH:mm:ss}  {line.Text}{Environment.NewLine}"));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public void ShowMainWindow()
    {
        try
        {
            _window ??= new MainWindow();
        }
        catch (Exception e)
        {
            AddLog("Window could not be opened: " + e);
            MessageBox.Show("ONE's window could not be opened:\n" + e.Message +
                            "\n\nDetails are in %AppData%\\ONE\\one.log.", "ONE");
            return;
        }
        _window.Closed -= Window_Closed;
        _window.Closed += Window_Closed;
        _window.Show();
        _windowVisible = true;
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    /// <summary>The window is really closed (not hidden) so its web view frees its memory; ONE keeps running.</summary>
    private void Window_Closed(object? sender, EventArgs e)
    {
        _window = null;
        _windowVisible = false;
    }

    public void SetWindowVisible(bool visible) => _windowVisible = visible;

    /// <summary>Asks the ONE that already runs to show its window.</summary>
    private static void ShowOtherInstance()
    {
        try
        {
            AllowSetForegroundWindow(-1); // the running ONE may come to the front
            using var request = EventWaitHandle.OpenExisting(ShowEventName);
            request.Set();
        }
        catch (Exception e) when (e is WaitHandleCannotBeOpenedException or UnauthorizedAccessException)
        {
            MessageBox.Show("ONE is already running. You'll find it in the notification area next to the clock.", "ONE");
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    public void ExitApp()
    {
        _window?.AllowClose();
        Shutdown();
    }

    /// <summary>Runs on every way out: "Quit" in the tray menu, but also when Windows logs off or shuts down.</summary>
    protected override void OnExit(ExitEventArgs e)
    {
        _showWait?.Unregister(null);
        _showRequest?.Dispose();
        Watcher?.Dispose();
        _updateTimer?.Dispose();
        PlayTime?.StopAll();
        _tray?.Dispose();
        _tray = null;
        if (_ownsMutex)
        {
            try { _singleInstance?.ReleaseMutex(); } catch (ApplicationException) { /* not owned by this thread */ }
        }
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
