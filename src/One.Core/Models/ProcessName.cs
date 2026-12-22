namespace One.Core.Models;

public static class ProcessName
{
    /// <summary>Processes that say nothing about which app is running.</summary>
    public static readonly IReadOnlySet<string> Generic = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "conhost", "cmd", "powershell", "pwsh", "werfault", "explorer", "svchost", "msedgewebview2",
        "crashpad_handler", "update", "dllhost", "rundll32", "runtimebroker", "taskhostw", "wmiprvse",
        "msiexec", "consent", "reg", "timeout", "tasklist", "where", "wscript", "cscript",
        "java", "javaw", "python", "pythonw", "node", "electron",
        "taskkill", "schtasks", "net", "net1", "sc", "netsh", "ping", "curl", "tar", "robocopy", "wmic",
    };

    /// <summary>
    /// Programs the user has open for themselves. A sim racing app may open one (a link in the browser,
    /// a game through Steam), which makes it a child process, but it never belongs to that app.
    /// </summary>
    private static readonly IReadOnlySet<string> Personal = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "arc", "zen", "iexplore",
        "steam", "steamwebhelper", "steamservice", "epicgameslauncher", "eadesktop",
        "discord", "spotify", "obs64", "notepad",
    };

    /// <summary>
    /// True for a process that is not part of the app even if the app started it: a sim (Content Manager
    /// starts Assetto Corsa) or a program of the user's own. ONE must not close it with the app or take
    /// it as a sign that the app is open. The app's own exe is never foreign, so Discord or a browser
    /// can still be added to a profile.
    /// </summary>
    public static bool IsForeign(string? appExePath, string name, IReadOnlySet<string>? simNames)
    {
        var own = FromPath(appExePath ?? "");
        if (own.Equals(name, StringComparison.OrdinalIgnoreCase)) return false;
        if (simNames?.Contains(name) == true) return true;
        return Personal.Contains(name) && !Personal.Contains(own);
    }

    public static bool IsGeneric(string name) => string.IsNullOrWhiteSpace(name) || Generic.Contains(name);

    /// <summary>"C:\x\SimHubWPF.exe" -> "SimHubWPF". Matches <c>Process.ProcessName</c>.</summary>
    public static string FromPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        var file = path.Replace('\\', '/');
        file = file[(file.LastIndexOf('/') + 1)..];
        return file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? file[..^4] : file;
    }

    public static string Normalize(string name)
    {
        var n = name.Trim();
        return n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? n[..^4] : n;
    }
}
