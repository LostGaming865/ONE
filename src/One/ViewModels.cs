using System.ComponentModel;
using System.Runtime.CompilerServices;
using One.Core.Models;

namespace One;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void Set<T>(ref T field, T value, [CallerMemberName] string? prop = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Raise(prop);
    }

    protected void Raise([CallerMemberName] string? prop = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
}

public enum UpdateStatus { Idle, Checking, UpToDate, Available, Downloading, Installing, Failed }

/// <summary>What ONE knows about a newer version (shown in the sidebar and in Settings).</summary>
public sealed class UpdateState
{
    public volatile UpdateStatus Status;
    public volatile One.Core.Services.UpdateInfo? Info;
    public volatile string? Error;
    public double Progress;
    public DateTimeOffset? LastChecked;
    /// <summary>Release notes of the version that runs now (from GitHub), null until loaded.</summary>
    public volatile string? CurrentNotes;
    /// <summary>ONE was just updated: show "What's new" once.</summary>
    public volatile bool ShowWhatsNew;
}

public sealed class SimItem : Observable
{
    private bool _isRunning;
    private bool _isInstalled;
    private string _source = "";

    public required string Id { get; init; }
    public required string Name { get; init; }
    public required IReadOnlyList<string> ProcessNames { get; init; }
    public bool IsCustom { get; init; }
    public string? ExePath { get; set; }

    public bool IsInstalled { get => _isInstalled; set => Set(ref _isInstalled, value); }
    public bool IsRunning { get => _isRunning; set => Set(ref _isRunning, value); }
    public string Source { get => _source; set => Set(ref _source, value); }
}

public sealed class DetectedAppItem
{
    public required string CatalogId { get; init; }
    public required string Name { get; init; }
    public required string Category { get; init; }
    public required string ExePath { get; init; }
    public required string Arguments { get; init; }
    public required IReadOnlyList<string> ProcessNames { get; init; }
    public required string Source { get; init; }
    public bool DefaultCloseOnExit { get; init; }

    public override string ToString() => Name;
}

public sealed class DownloadItem : Observable
{
    private bool _isInstalled;
    private string? _exePath;

    public required CatalogApp App { get; init; }
    /// <summary>Where the app is installed, if ONE found it (used for its icon).</summary>
    public string? ExePath { get => _exePath; set => Set(ref _exePath, value); }
    public string Name => App.Name;
    public string Category => App.Category;
    public string Description => App.Description;

    public bool IsInstalled { get => _isInstalled; set => Set(ref _isInstalled, value); }

    private string? _recommended;
    /// <summary>Why this app fits the PC (e.g. "Fanatec hardware connected"), or null.</summary>
    public string? Recommended { get => _recommended; set => Set(ref _recommended, value); }

    /// <summary>Every button only opens a web page: the publisher's download page, a web service, or a search.</summary>
    public string ButtonText => App.Kind == CatalogKind.Web ? "Open"
        : string.IsNullOrWhiteSpace(App.DownloadPage) && string.IsNullOrWhiteSpace(App.Website) && string.IsNullOrWhiteSpace(App.GithubRepo) ? "Search"
        : "Website";
}

public sealed record LogLine(DateTime Time, string Text)
{
    public override string ToString() => $"{Time:HH:mm:ss}  {Text}";
}
