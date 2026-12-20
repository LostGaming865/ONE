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
    };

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
