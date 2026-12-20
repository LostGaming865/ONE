namespace One.Core.Detection;

/// <summary>The few file system and registry calls detection needs, so tests can fake them.</summary>
public interface ISystemProbe
{
    bool FileExists(string path);
    bool DirectoryExists(string path);
    string ReadAllText(string path);
    IEnumerable<string> EnumerateFiles(string dir, string pattern, int maxDepth);
    string ExpandEnvironment(string path);

    /// <summary>Steam's install folder, from the registry.</summary>
    string? GetSteamPath();

    /// <summary>Entries of "Apps &amp; Features" (both registry views, machine and user).</summary>
    IEnumerable<InstalledProgram> GetInstalledPrograms();

    /// <summary>Start menu shortcuts (machine and user), resolved to their target.</summary>
    IEnumerable<Shortcut> GetStartMenuShortcuts();
}

public sealed record InstalledProgram(string DisplayName, string? InstallLocation, string? DisplayIcon, string? UninstallString = null);

public sealed record Shortcut(string Name, string TargetPath, string Arguments);
