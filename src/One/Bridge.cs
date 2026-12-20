using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using One.Core.Models;
using One.Core.Services;
using One.Platform;

namespace One;

/// <summary>
/// Connects the web UI with ONE's C# side.
/// The UI sends { id, method, params } and gets { id, result } or { id, error } back.
/// ONE pushes { event: "state", data } whenever something changed (see src/One.Web/src/lib/types.ts).
/// </summary>
public sealed class Bridge
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    private static readonly string Version =
        Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0";

    private readonly App _app;
    private readonly Window _owner;
    private readonly Downloader _downloader = new(KnownFolders.Downloads());
    private readonly DispatcherTimer _debounce;
    private Action<string>? _post;

    public Bridge(App app, Window owner)
    {
        _app = app;
        _owner = owner;
        _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
        _debounce.Tick += (_, _) =>
        {
            _debounce.Stop();
            PushState();
        };
    }

    public void Attach(Action<string> post)
    {
        _post = post;
        _app.StateChanged += Schedulepush;
        _app.Sims.CollectionChanged += OnCollectionChanged;
        _app.DetectedApps.CollectionChanged += OnCollectionChanged;
        foreach (var d in _app.Downloads) d.PropertyChanged += OnItemChanged;
        PushState();
    }

    public void Detach()
    {
        _post = null;
        _app.StateChanged -= Schedulepush;
        _app.Sims.CollectionChanged -= OnCollectionChanged;
        _app.DetectedApps.CollectionChanged -= OnCollectionChanged;
        foreach (var d in _app.Downloads) d.PropertyChanged -= OnItemChanged;
        _debounce.Stop();
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => Schedulepush();
    private void OnItemChanged(object? sender, PropertyChangedEventArgs e) => Schedulepush();

    private void Schedulepush()
    {
        if (_post == null) return;
        _debounce.Stop();
        _debounce.Start();
    }

    public void PushNow() => PushState();

    private void PushState()
    {
        if (_post == null) return;
        try
        {
            _post(JsonSerializer.Serialize(new { @event = "state", data = BuildState() }, Json));
        }
        catch (Exception e)
        {
            _app.AddLog("Could not update the window: " + e);
        }
    }

    // ---- State ---------------------------------------------------------

    private object PlayTimeOf(string simId)
    {
        var p = _app.PlayTime.StatsFor(simId);
        return new
        {
            Seconds = (long)p.Total.TotalSeconds,
            LastTwoWeeksSeconds = (long)p.LastTwoWeeks.TotalSeconds,
            p.Sessions,
            LastPlayed = p.LastPlayed?.ToString("o", System.Globalization.CultureInfo.InvariantCulture),
            PlayingSince = p.PlayingSince?.ToString("o", System.Globalization.CultureInfo.InvariantCulture),
        };
    }

    private object AutostartOf(DetectedAppItem d)
    {
        var st = _app.AppAutostart.StatusFor(d.ExePath, d.ProcessNames);
        return new
        {
            st.Enabled,
            Found = st.Entries.Count > 0,
            st.NeedsAdmin,
            st.AddedByOne,
            Where = st.Entries.Select(e => e.Location switch
            {
                StartupLocation.UserRun => StartupApps.IsOwn(e) ? "added by ONE" : "Run key (this user)",
                StartupLocation.MachineRun or StartupLocation.MachineRun32 => "Run key (all users)",
                StartupLocation.UserStartupFolder => "Startup folder (this user)",
                _ => "Startup folder (all users)",
            }).Distinct().ToArray(),
        };
    }

    private object BuildState()
    {
        Dictionary<string, object[]> profiles;
        lock (_app.SettingsLock)
        {
            profiles = _app.Settings.Profiles.ToDictionary(kv => kv.Key, kv => kv.Value.Select(a => (object)new
            {
                a.CatalogId,
                a.Name,
                a.ExePath,
                a.Arguments,
                a.DelaySeconds,
                a.CloseOnExit,
                a.Enabled,
                a.RunElevated,
                Icon = _app.WebIcons.Url(a.CatalogId) ?? IconCache.DataUrl(a.ExePath),
            }).ToArray());
        }
        var s = _app.Settings;
        return new
        {
            Version,
            Scanning = _app.IsScanning,
            Sims = _app.Sims.Select(x => new
            {
                x.Id,
                x.Name,
                x.Source,
                x.IsInstalled,
                x.IsRunning,
                x.IsCustom,
                IsTesting = !x.IsRunning && _app.Launcher.IsActive(x.Id),
                x.ExePath,
                Icon = (x.IsCustom ? null : _app.WebIcons.Url(x.Id)) ?? IconCache.DataUrl(x.ExePath),
                PlayTime = PlayTimeOf(x.Id),
            }),
            Profiles = profiles,
            Running = _app.RunningApps.Select(r => new
            {
                r.Key,
                r.Name,
                Icon = _app.WebIcons.Url(r.CatalogId) ?? IconCache.DataUrl(r.ExePath),
            }),
            Detected = _app.DetectedApps.Select(d => new
            {
                d.CatalogId,
                d.Name,
                d.Category,
                d.ExePath,
                d.Source,
                Icon = _app.WebIcons.Url(d.CatalogId) ?? IconCache.DataUrl(d.ExePath),
                Autostart = AutostartOf(d),
            }),
            Downloads = _app.Downloads.Select(d => new
            {
                Id = d.App.Id,
                d.Name,
                d.Category,
                d.Description,
                Kind = d.App.Kind.ToString().ToLowerInvariant(),
                d.IsInstalled,
                d.ButtonText,
                d.Progress,
                d.Recommended,
                Icon = _app.WebIcons.Url(d.App.Id) ?? IconCache.DataUrl(d.ExePath),
            }),
            Update = new
            {
                Status = _app.Update.Status.ToString().ToLowerInvariant(),
                Current = Version,
                Available = _app.Update.Info?.Version.ToString(3),
                Notes = _app.Update.Info?.Notes,
                Published = _app.Update.Info?.Published?.ToString("o", System.Globalization.CultureInfo.InvariantCulture),
                Progress = (int)Math.Round(_app.Update.Progress * 100),
                _app.Update.Error,
                LastChecked = _app.Update.LastChecked?.ToString("o", System.Globalization.CultureInfo.InvariantCulture),
                _app.Update.CurrentNotes,
                _app.Update.ShowWhatsNew,
            },
            Settings = new
            {
                s.StartWithWindows,
                s.StartMinimized,
                s.ShowNotifications,
                s.CloseGraceSeconds,
                s.CloseAlreadyRunning,
                s.CheckForUpdates,
                s.AnimatedBackground,
                SettingsFolder = Path.GetDirectoryName(_app.Store.FilePath),
            },
            Log = _app.Log.Take(300).Select(l => new { Time = l.Time.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture), l.Text }),
        };
    }

    // ---- Requests ------------------------------------------------------

    public async void Handle(string json)
    {
        int id = 0;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            id = root.GetProperty("id").GetInt32();
            var method = root.GetProperty("method").GetString() ?? "";
            var p = root.TryGetProperty("params", out var pp) ? pp.Clone() : default;
            var result = await Dispatch(method, p);
            Reply(new { id, result });
        }
        catch (Exception e)
        {
            _app.AddLog("Error in the window: " + e.Message);
            Reply(new { id, error = e.Message });
        }
        finally
        {
            Schedulepush();
        }
    }

    private void Reply(object message) => _post?.Invoke(JsonSerializer.Serialize(message, Json));

    private async Task<object?> Dispatch(string method, JsonElement p)
    {
        switch (method)
        {
            case "getState":
                return BuildState();

            case "rescan":
                await _app.RescanAsync();
                return null;

            case "setProfile":
                SetProfile(Str(p, "simId"), p.GetProperty("apps"));
                return null;

            case "addDetected":
                AddDetected(Str(p, "simId"), Str(p, "catalogId"));
                return null;

            case "addExe":
                AddExe(Str(p, "simId"));
                return null;

            case "toggleElevated":
                await ToggleElevated(Str(p, "exePath"));
                return null;

            case "setAutostart":
                await SetAutostart(Str(p, "catalogId"), p.GetProperty("on").GetBoolean());
                return null;

            case "refreshAutostart":
                await Task.Run(_app.RefreshStartup);
                return null;

            case "toggleTest":
                await ToggleTest(Str(p, "simId"));
                return null;

            case "addCustomSim":
                await AddCustomSim();
                return null;

            case "openDownload":
                await OpenDownload(Str(p, "id"));
                return null;

            case "showInFolder":
                var path = Str(p, "path");
                if (File.Exists(path)) Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
                return null;

            case "openSettingsFolder":
                var dir = Path.GetDirectoryName(_app.Store.FilePath)!;
                Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
                return null;

            case "launchSim":
                _app.LaunchSim(Str(p, "simId"));
                return null;

            case "openApp":
                _app.OpenApp(Str(p, "key"));
                return null;

            case "closeApp":
                await _app.CloseApp(Str(p, "key"));
                return null;

            case "closeAllApps":
                await _app.CloseAllApps();
                return null;

            case "focusSim":
                var running = _app.Sims.FirstOrDefault(s => s.Id == Str(p, "simId"));
                if (running != null) One.Platform.WindowFocus.BringToFront(running.ProcessNames);
                return null;

            case "checkUpdate":
                _ = _app.CheckForUpdateAsync(manual: true);
                return null;

            case "dismissWhatsNew":
                _app.Update.ShowWhatsNew = false;
                _app.NotifyStateChanged();
                return null;

            case "installUpdate":
                _ = _app.InstallUpdateAsync();
                return null;

            case "openUpdatePage":
                var page = _app.Update.Info?.PageUrl ?? $"https://github.com/{App.UpdateRepo}/releases";
                if (page.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
                    Process.Start(new ProcessStartInfo(page) { UseShellExecute = true });
                return null;

            case "setSettings":
                SetSettings(p);
                return null;

            default:
                throw new InvalidOperationException("Unknown action: " + method);
        }
    }

    private static string Str(JsonElement p, string name) =>
        p.ValueKind == JsonValueKind.Object && p.TryGetProperty(name, out var v) ? v.GetString() ?? "" : "";

    private List<AppEntry> Profile(string simId)
    {
        lock (_app.SettingsLock) return _app.Settings.ProfileFor(simId).ToList();
    }

    /// <summary>
    /// Takes the order and the simple fields from the UI. Fields the UI does not edit
    /// (start arguments, learned process names, admin mode) are kept from the stored entry.
    /// </summary>
    private void SetProfile(string simId, JsonElement apps)
    {
        var old = Profile(simId).ToDictionary(a => a.ExePath, StringComparer.OrdinalIgnoreCase);
        var next = new List<AppEntry>();
        foreach (var a in apps.EnumerateArray())
        {
            var exe = a.GetProperty("exePath").GetString() ?? "";
            if (!old.TryGetValue(exe, out var entry)) continue; // the UI cannot invent new entries
            entry.Name = a.GetProperty("name").GetString() ?? entry.Name;
            entry.DelaySeconds = a.GetProperty("delaySeconds").GetInt32();
            entry.CloseOnExit = a.GetProperty("closeOnExit").GetBoolean();
            entry.Enabled = a.GetProperty("enabled").GetBoolean();
            next.Add(entry);
        }
        _app.ReplaceProfile(simId, next);
    }

    private void AddEntry(string simId, AppEntry entry)
    {
        var list = Profile(simId);
        if (list.Any(a => a.ExePath.Equals(entry.ExePath, StringComparison.OrdinalIgnoreCase))) return;
        // Same exe already set up as admin elsewhere: reuse that.
        lock (_app.SettingsLock)
        {
            entry.RunElevated = _app.Settings.Profiles.Values.SelectMany(v => v)
                .Any(a => a.RunElevated && a.ExePath.Equals(entry.ExePath, StringComparison.OrdinalIgnoreCase));
        }
        list.Add(entry);
        _app.ReplaceProfile(simId, list);
    }

    private void AddDetected(string simId, string catalogId)
    {
        var app = _app.DetectedApps.FirstOrDefault(d => d.CatalogId == catalogId)
                  ?? throw new InvalidOperationException("App not found.");
        AddEntry(simId, new AppEntry
        {
            CatalogId = app.CatalogId,
            Name = app.Name,
            ExePath = app.ExePath,
            Arguments = app.Arguments,
            ProcessNames = app.ProcessNames.ToList(),
            CloseOnExit = app.DefaultCloseOnExit,
        });
    }

    private void AddExe(string simId)
    {
        var dlg = new OpenFileDialog { Filter = "Programs (*.exe)|*.exe", Title = "Choose an app" };
        if (dlg.ShowDialog(_owner) != true) return;
        AddEntry(simId, new AppEntry { Name = Path.GetFileNameWithoutExtension(dlg.FileName), ExePath = dlg.FileName });
    }

    /// <summary>Admin mode belongs to the exe, so it is switched for every profile that uses it.</summary>
    private async Task ToggleElevated(string exePath)
    {
        List<AppEntry> entries;
        lock (_app.SettingsLock)
        {
            entries = _app.Settings.Profiles.Values.SelectMany(v => v)
                .Where(a => a.ExePath.Equals(exePath, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        if (entries.Count == 0) return;
        var entry = entries[0];
        var turnOn = !entry.RunElevated;

        try
        {
            // The UAC prompt blocks, so wait for it off the UI thread.
            if (turnOn)
            {
                if (!await Task.Run(() => ElevatedTasks.Install(entry))) return;
                _app.AddLog($"{entry.Name} now starts with admin rights, without asking.");
            }
            else
            {
                if (await Task.Run(() => ElevatedTasks.Uninstall(entry))) _app.AddLog($"{entry.Name} starts normally again.");
            }
        }
        catch (Exception e)
        {
            MessageBox.Show(_owner, e.Message, "ONE");
            throw;
        }
        foreach (var e in entries) e.RunElevated = turnOn;
        _app.SaveSettings();
    }

    /// <summary>The "Start with Windows" switch of a detected app (see <see cref="StartupApps"/>).</summary>
    private async Task SetAutostart(string catalogId, bool on)
    {
        var app = _app.DetectedApps.FirstOrDefault(d => d.CatalogId == catalogId)
                  ?? throw new InvalidOperationException("App not found.");
        try
        {
            // An entry for all users shows a UAC prompt, which blocks: wait for it off the UI thread.
            var done = await Task.Run(() => _app.AppAutostart.Set(app.Name, app.ExePath, app.Arguments, app.ProcessNames, on));
            if (done) _app.AddLog(on ? $"{app.Name} now starts with Windows." : $"{app.Name} no longer starts with Windows.");
        }
        catch (Exception e)
        {
            await Task.Run(_app.RefreshStartup);
            MessageBox.Show(_owner, $"Could not change the autostart of {app.Name}: {e.Message}", "ONE");
            throw;
        }
        finally
        {
            // The switch shows ONE's state again once the answer arrives, so send the state first.
            PushState();
        }
    }

    private async Task ToggleTest(string simId)
    {
        var sim = _app.Sims.FirstOrDefault(s => s.Id == simId);
        if (sim == null || sim.IsRunning) return;
        if (_app.Launcher.IsActive(simId))
        {
            await _app.TestStopAsync(sim);
        }
        else
        {
            var starting = _app.TestStartAsync(sim);
            _app.NotifyStateChanged(); // show "Test running" while delayed apps are still starting
            await starting;
        }
        _app.NotifyStateChanged();
    }

    private async Task AddCustomSim()
    {
        var dlg = new OpenFileDialog { Filter = "Game (*.exe)|*.exe", Title = "Choose a sim (the .exe that runs while you drive)" };
        if (dlg.ShowDialog(_owner) != true) return;
        lock (_app.SettingsLock)
        {
            _app.Settings.CustomSims.Add(new CustomSim
            {
                Id = "custom-" + Guid.NewGuid().ToString("N")[..8],
                Name = Path.GetFileNameWithoutExtension(dlg.FileName),
                ExePath = dlg.FileName,
            });
        }
        _app.SaveSettings();
        await _app.RescanAsync();
    }

    private async Task OpenDownload(string id)
    {
        var item = _app.Downloads.FirstOrDefault(d => d.App.Id == id) ?? throw new InvalidOperationException("Unknown app.");
        var app = item.App;
        if (!app.CanDownload)
        {
            OpenUrl(app.DownloadPageOrSearch);
            return;
        }
        // A second click while it is still downloading would start the same download again.
        if (item.Progress.Length > 0 && item.Progress != "Done") return;
        var finished = false; // progress reports arrive late, they must not cover "Done"
        string file;
        try
        {
            item.Progress = "Finding…";
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var url = await new InstallerResolver(WebIconService.FetchAsync).ResolveAsync(app, cts.Token);
            if (url == null)
            {
                item.Progress = "";
                _app.AddLog($"No direct download found for {app.Name}, opening the website.");
                OpenUrl(app.DownloadPageOrSearch);
                return;
            }
            _app.AddLog($"Downloading {app.Name} from {url}");
            item.Progress = "0%";
            var progress = new Progress<double>(v =>
            {
                if (!finished) item.Progress = $"{Math.Floor(v * 100).ToString(System.Globalization.CultureInfo.InvariantCulture)}%";
            });
            file = await _downloader.DownloadAsync(url.AbsoluteUri, progress, CancellationToken.None);
        }
        catch (Exception e)
        {
            finished = true;
            item.Progress = "";
            _app.AddLog($"Download of {app.Name} failed: {e.Message}");
            OpenUrl(app.DownloadPageOrSearch);
            return;
        }
        finished = true;
        item.Progress = "Done";
        _app.AddLog($"{app.Name} downloaded: {file}");

        // The download worked; a problem from here on (e.g. "No" in the installer's admin prompt) is no download error.
        try
        {
            var archive = file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".rar", StringComparison.OrdinalIgnoreCase);
            if (archive)
            {
                // An archive: show it in Explorer, the installer is inside.
                if (MessageBox.Show(_owner, $"{app.Name} was saved to {file}. Show it in Explorer now?", "ONE",
                        MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                    Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = true });
            }
            else if (MessageBox.Show(_owner, $"{app.Name} was saved to {file}. Start the installation now?", "ONE",
                         MessageBoxButton.YesNo) == MessageBoxResult.Yes)
            {
                Process.Start(new ProcessStartInfo(file) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(file) ?? "" });
            }
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223)
        {
            _app.AddLog($"Installation of {app.Name} cancelled.");
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException)
        {
            _app.AddLog($"{file} could not be opened: {e.Message}");
        }
    }

    private static void OpenUrl(string url)
    {
        if (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    private void SetSettings(JsonElement p)
    {
        var s = _app.Settings;
        lock (_app.SettingsLock)
        {
            if (p.TryGetProperty("startWithWindows", out var a)) s.StartWithWindows = a.GetBoolean();
            if (p.TryGetProperty("startMinimized", out var b)) s.StartMinimized = b.GetBoolean();
            if (p.TryGetProperty("showNotifications", out var c)) s.ShowNotifications = c.GetBoolean();
            if (p.TryGetProperty("closeGraceSeconds", out var d)) s.CloseGraceSeconds = Math.Clamp(d.GetInt32(), 1, 60);
            if (p.TryGetProperty("closeAlreadyRunning", out var e)) s.CloseAlreadyRunning = e.GetBoolean();
            if (p.TryGetProperty("checkForUpdates", out var f)) s.CheckForUpdates = f.GetBoolean();
            if (p.TryGetProperty("animatedBackground", out var g)) s.AnimatedBackground = g.GetBoolean();
        }
        _app.SaveSettings();
        if (p.TryGetProperty("startWithWindows", out _))
        {
            try { Autostart.Apply(s.StartWithWindows); }
            catch (Exception e) { _app.AddLog("Could not set autostart: " + e.Message); }
        }
    }
}
