using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using One.Core.Services;

namespace One.Core.Models;

/// <summary>One companion app in a sim profile.</summary>
public sealed class AppEntry : INotifyPropertyChanged
{
    private string _name = "";
    private string _exePath = "";
    private string _arguments = "";
    private int _delaySeconds;
    private bool _closeOnExit = true;
    private bool _enabled = true;
    private bool _runElevated;

    public string? CatalogId { get; set; }

    public string Name { get => _name; set => Set(ref _name, value); }
    public string ExePath { get => _exePath; set => Set(ref _exePath, value); }
    public string Arguments { get => _arguments; set => Set(ref _arguments, value); }
    public int DelaySeconds { get => _delaySeconds; set => Set(ref _delaySeconds, Math.Clamp(value, 0, 600)); }
    public bool CloseOnExit { get => _closeOnExit; set => Set(ref _closeOnExit, value); }
    public bool Enabled { get => _enabled; set => Set(ref _enabled, value); }
    /// <summary>Start with administrator rights through a Windows task, without a UAC prompt.</summary>
    public bool RunElevated { get => _runElevated; set => Set(ref _runElevated, value); }

    /// <summary>Process names to close. Empty means: the name of <see cref="ExePath"/>.</summary>
    public List<string> ProcessNames { get; set; } = new();

    [JsonIgnore]
    public IReadOnlyList<string> EffectiveProcessNames =>
        ProcessNames.Count > 0 ? ProcessNames : new[] { ProcessName.FromPath(ExePath) };

    /// <summary>A copy that changes to this entry don't affect (one per sim session).</summary>
    public AppEntry Copy() => new()
    {
        CatalogId = CatalogId,
        Name = Name,
        ExePath = ExePath,
        Arguments = Arguments,
        DelaySeconds = DelaySeconds,
        CloseOnExit = CloseOnExit,
        Enabled = Enabled,
        RunElevated = RunElevated,
        ProcessNames = ProcessNames.ToList(),
    };

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set<T>(ref T field, T value, [CallerMemberName] string? prop = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
    }
}

/// <summary>A sim the user added by hand.</summary>
public sealed class CustomSim
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string ExePath { get; set; } = "";
}

public sealed class Settings
{
    public Dictionary<string, List<AppEntry>> Profiles { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<CustomSim> CustomSims { get; set; } = new();
    public bool StartWithWindows { get; set; } = true;
    public bool StartMinimized { get; set; } = true;
    public bool ShowNotifications { get; set; } = true;
    public int CloseGraceSeconds { get; set; } = 5;
    /// <summary>Also close profile apps that were already open when the sim started.</summary>
    public bool CloseAlreadyRunning { get; set; } = true;
    /// <summary>Look for a new ONE on start and every few hours.</summary>
    public bool CheckForUpdates { get; set; } = true;
    /// <summary>Threads (React Bits) behind the pages.</summary>
    public bool AnimatedBackground { get; set; } = true;

    public List<AppEntry> ProfileFor(string simId)
    {
        if (!Profiles.TryGetValue(simId, out var list))
        {
            list = new List<AppEntry>();
            Profiles[simId] = list;
        }
        return list;
    }
}

public sealed class SettingsStore
{
    private readonly string _path;
    private readonly object _gate = new();

    public SettingsStore(string? path = null)
    {
        _path = path ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ONE", "settings.json");
    }

    public string FilePath => _path;

    public Settings Load()
    {
        lock (_gate)
        {
            if (!File.Exists(_path)) return new Settings();
            try
            {
                var loaded = JsonSerializer.Deserialize<Settings>(ReadPatiently(_path), Catalog.JsonOptions) ?? new Settings();
                // Keep profile lookups case-insensitive after loading.
                loaded.Profiles = new Dictionary<string, List<AppEntry>>(loaded.Profiles, StringComparer.OrdinalIgnoreCase);
                return loaded;
            }
            catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
            {
                // A broken file should not stop the app: keep a copy and start fresh.
                try { File.Copy(_path, _path + ".broken", overwrite: true); }
                catch (Exception c) when (c is IOException or UnauthorizedAccessException) { }
                return new Settings();
            }
        }
    }

    /// <summary>Right after Windows starts, a virus scanner or backup may hold the file for a moment.</summary>
    private static string ReadPatiently(string path)
    {
        for (var attempt = 1; ; attempt++)
        {
            try { return File.ReadAllText(path); }
            catch (IOException) when (attempt < 5) { Thread.Sleep(200); }
        }
    }

    public void Save(Settings settings)
    {
        lock (_gate)
        {
            SafeFile.WriteAllText(_path, JsonSerializer.Serialize(settings, Catalog.JsonOptions));
        }
    }
}
