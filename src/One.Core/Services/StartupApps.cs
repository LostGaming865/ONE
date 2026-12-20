using One.Core.Models;

namespace One.Core.Services;

/// <summary>Where Windows keeps an app's "start with Windows" entry. The same places Task Manager's Startup apps tab lists.</summary>
public enum StartupLocation
{
    /// <summary>HKCU\…\Run: only this user.</summary>
    UserRun,
    /// <summary>HKLM\…\Run (64-bit): every user, changing it needs admin rights.</summary>
    MachineRun,
    /// <summary>HKLM\WOW6432Node\…\Run (32-bit apps): every user, needs admin rights.</summary>
    MachineRun32,
    /// <summary>A shortcut in this user's Startup folder.</summary>
    UserStartupFolder,
    /// <summary>A shortcut in the Startup folder of all users: needs admin rights.</summary>
    CommonStartupFolder,
}

/// <summary>
/// One autostart entry. <see cref="Name"/> is the registry value name or the shortcut's file name ("Garage 61.lnk").
/// <see cref="Enabled"/> is Task Manager's on/off (Explorer\StartupApproved); a missing approval counts as on.
/// </summary>
public sealed record StartupEntry(StartupLocation Location, string Name, string TargetPath, string Arguments, bool Enabled)
{
    public bool NeedsAdmin => Location is StartupLocation.MachineRun or StartupLocation.MachineRun32 or StartupLocation.CommonStartupFolder;
}

/// <summary>Reads and changes the Windows autostart entries, so tests can fake them.</summary>
public interface IStartupStore
{
    IReadOnlyList<StartupEntry> ReadAll();

    /// <summary>Turns an entry on or off like Task Manager does, without deleting it. False if the user said no to the admin prompt.</summary>
    bool SetApproved(StartupEntry entry, bool enabled);

    /// <summary>Adds a value to HKCU\…\Run.</summary>
    void AddUserRun(string name, string command);

    /// <summary>Removes a value from HKCU\…\Run (and its Task Manager approval).</summary>
    void RemoveUserRun(string name);
}

/// <summary>What the Detected apps page shows for one app.</summary>
public sealed record StartupStatus(bool Enabled, IReadOnlyList<StartupEntry> Entries)
{
    public bool NeedsAdmin => Entries.Any(e => e.NeedsAdmin);
    public bool AddedByOne => Entries.Count > 0 && Entries.All(e => StartupApps.IsOwn(e));
}

/// <summary>
/// The per-app "Start with Windows" switch.
/// <para>
/// If the app already has an autostart entry of its own (it set one up itself), ONE turns that entry
/// on or off the way Task Manager does (Explorer\StartupApproved), so nothing is deleted and the app's
/// own setting stays where it is. If the app has none, turning it on adds a value to HKCU\…\Run named
/// "&lt;app&gt; (ONE)", and turning it off removes that value again.
/// </para>
/// </summary>
public sealed class StartupApps
{
    public const string OwnSuffix = " (ONE)";

    private readonly IStartupStore _store;
    private IReadOnlyList<StartupEntry> _entries = Array.Empty<StartupEntry>();

    public StartupApps(IStartupStore store) => _store = store;

    public IReadOnlyList<StartupEntry> Entries => _entries;

    public static bool IsOwn(StartupEntry e) =>
        e.Location == StartupLocation.UserRun && e.Name.EndsWith(OwnSuffix, StringComparison.OrdinalIgnoreCase);

    /// <summary>Reads the entries again (after a scan, or when the page is opened).</summary>
    public void Refresh() => _entries = _store.ReadAll();

    public StartupStatus StatusFor(string exePath, IEnumerable<string> processNames)
    {
        var matches = _entries.Where(e => Belongs(e, exePath, processNames)).ToList();
        return new StartupStatus(matches.Any(e => e.Enabled), matches);
    }

    /// <summary>
    /// Switches the app's autostart. Returns false if nothing changed because the user said no to the admin prompt.
    /// </summary>
    public bool Set(string name, string exePath, string arguments, IEnumerable<string> processNames, bool on)
    {
        var names = processNames.ToList();
        var status = StatusFor(exePath, names);
        var ok = true;
        if (on)
        {
            if (status.Entries.Count == 0)
            {
                var command = Quote(exePath) + (string.IsNullOrWhiteSpace(arguments) ? "" : " " + arguments.Trim());
                _store.AddUserRun(RunName(name), command);
            }
            else
            {
                // Turn every entry the app has on again; one entry is enough to start it.
                foreach (var e in status.Entries.Where(e => !e.Enabled))
                    ok &= _store.SetApproved(e, true);
            }
        }
        else
        {
            foreach (var e in status.Entries.Where(e => e.Enabled || IsOwn(e)))
            {
                if (IsOwn(e)) _store.RemoveUserRun(e.Name);
                else ok &= _store.SetApproved(e, false);
            }
        }
        Refresh();
        return ok;
    }

    /// <summary>A registry value name: the app's name without characters that would confuse it.</summary>
    public static string RunName(string appName)
    {
        var clean = new string(appName.Where(c => !char.IsControl(c) && c != '\\').ToArray()).Trim();
        return (clean.Length == 0 ? "App" : clean) + OwnSuffix;
    }

    private static string Quote(string path) => "\"" + path.Trim('"') + "\"";

    /// <summary>
    /// Does this autostart entry start the app? Yes if it runs the same exe, another exe from the app's
    /// own folder (a tray helper, a launcher), or an updater one folder up that names the app's exe
    /// (Squirrel apps: "Update.exe --processStart Garage61.exe" next to "app-1.2.3\Garage61.exe").
    /// </summary>
    public static bool Belongs(StartupEntry entry, string exePath, IEnumerable<string> processNames)
    {
        if (string.IsNullOrWhiteSpace(entry.TargetPath) || string.IsNullOrWhiteSpace(exePath)) return false;
        var target = Normalize(entry.TargetPath);
        var exe = Normalize(exePath);
        if (target.Equals(exe, StringComparison.OrdinalIgnoreCase)) return true;

        var exeDir = Dir(exe);
        var targetDir = Dir(target);
        if (exeDir.Length == 0 || targetDir.Length == 0) return false;

        // Folders like "C:\" or "C:\Tools" are shared by many programs: only an exact match counts there.
        if (Depth(exeDir) >= 3 && targetDir.Equals(exeDir, StringComparison.OrdinalIgnoreCase)) return true;

        var parent = Dir(exeDir);
        if (Depth(parent) >= 3 && targetDir.Equals(parent, StringComparison.OrdinalIgnoreCase))
        {
            var mentions = new[] { ProcessName.FromPath(exe) }
                .Concat(processNames.Select(ProcessName.Normalize))
                .Where(n => !ProcessName.IsGeneric(n))
                .Distinct(StringComparer.OrdinalIgnoreCase);
            var args = entry.Arguments.Replace('\\', '/');
            return mentions.Any(n => args.Contains(n + ".exe", StringComparison.OrdinalIgnoreCase));
        }
        return false;
    }

    /// <summary>
    /// Splits a Run command into the program and its arguments:
    /// <c>"C:\x\a.exe" --tray</c>, <c>C:\Program Files\x\a.exe --tray</c> (no quotes) or <c>a.exe</c>.
    /// </summary>
    public static (string Exe, string Arguments) SplitCommand(string command)
    {
        var c = command.Trim();
        if (c.Length == 0) return ("", "");
        if (c[0] == '"')
        {
            var end = c.IndexOf('"', 1);
            return end < 0 ? (c[1..].Trim(), "") : (c[1..end].Trim(), c[(end + 1)..].Trim());
        }
        var exe = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exe >= 0 && (exe + 4 == c.Length || char.IsWhiteSpace(c[exe + 4])))
            return (c[..(exe + 4)].Trim(), c[(exe + 4)..].Trim());
        var space = c.IndexOf(' ');
        return space < 0 ? (c, "") : (c[..space], c[(space + 1)..].Trim());
    }

    private static string Normalize(string path) => path.Trim().Trim('"').Replace('/', '\\').TrimEnd('\\');

    private static string Dir(string path)
    {
        var i = path.LastIndexOf('\\');
        return i <= 0 ? "" : path[..i];
    }

    private static int Depth(string dir) => dir.Split('\\', StringSplitOptions.RemoveEmptyEntries).Length;
}
