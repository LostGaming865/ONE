using Microsoft.Win32;
using One.Core.Detection;

namespace One.Platform;

/// <summary>Reads the real Windows registry, Start menu and file system.</summary>
public sealed class WindowsProbe : ISystemProbe
{
    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    public bool FileExists(string path) => File.Exists(path);
    public bool DirectoryExists(string path) => Directory.Exists(path);
    public string ReadAllText(string path) => File.ReadAllText(path);
    public string ExpandEnvironment(string path) => Environment.ExpandEnvironmentVariables(path);

    public IEnumerable<string> EnumerateFiles(string dir, string pattern, int maxDepth)
    {
        var result = new List<string>();
        Walk(dir, 0);
        return result;

        void Walk(string d, int depth)
        {
            try { result.AddRange(Directory.EnumerateFiles(d, pattern)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }
            if (depth >= maxDepth) return;
            try
            {
                foreach (var sub in Directory.EnumerateDirectories(d)) Walk(sub, depth + 1);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    public string? GetSteamPath()
    {
        using var user = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
        if (user?.GetValue("SteamPath") is string p && Directory.Exists(p)) return Path.GetFullPath(p);
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32)
            .OpenSubKey(@"SOFTWARE\Valve\Steam");
        return machine?.GetValue("InstallPath") as string;
    }

    public IEnumerable<InstalledProgram> GetInstalledPrograms()
    {
        var roots = new[]
        {
            (RegistryHive.LocalMachine, RegistryView.Registry64),
            (RegistryHive.LocalMachine, RegistryView.Registry32),
            (RegistryHive.CurrentUser, RegistryView.Default),
        };
        var list = new List<InstalledProgram>();
        foreach (var (hive, view) in roots)
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                using var key = baseKey.OpenSubKey(UninstallKey);
                if (key == null) continue;
                foreach (var name in key.GetSubKeyNames())
                {
                    using var sub = key.OpenSubKey(name);
                    if (sub?.GetValue("DisplayName") is not string display || display.Length == 0) continue;
                    list.Add(new InstalledProgram(display, sub.GetValue("InstallLocation") as string,
                        sub.GetValue("DisplayIcon") as string, sub.GetValue("UninstallString") as string));
                }
            }
            catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        }
        return list;
    }

    public IEnumerable<Shortcut> GetStartMenuShortcuts()
    {
        var folders = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
            Environment.GetFolderPath(Environment.SpecialFolder.Programs),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        };
        var list = new List<Shortcut>();
        foreach (var folder in folders.Where(f => f.Length > 0 && Directory.Exists(f)))
        {
            foreach (var lnk in EnumerateFiles(folder, "*.lnk", maxDepth: 3))
            {
                try
                {
                    var info = LnkParser.Parse(File.ReadAllBytes(lnk));
                    if (info == null) continue;
                    var target = info.TargetPath != null
                        ? ExpandEnvironment(info.TargetPath)
                        : info.RelativePath != null
                            ? Path.GetFullPath(Path.Combine(Path.GetDirectoryName(lnk)!, ExpandEnvironment(info.RelativePath)))
                            : null;
                    if (target != null) list.Add(new Shortcut(Path.GetFileNameWithoutExtension(lnk), target, info.Arguments));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                {
                    // unreadable or broken shortcut
                }
            }
        }
        return list;
    }
}
