using System.Text.RegularExpressions;
using One.Core.Models;

namespace One.Core.Detection;

/// <param name="ProcessNames">Processes that mean the sim runs: from the catalog, or guessed from the install folder.</param>
public sealed record DetectedSim(SimDefinition Definition, string? ExePath, string Source, IReadOnlyList<string>? ProcessNames = null)
{
    public IReadOnlyList<string> EffectiveProcessNames => ProcessNames ?? Definition.ProcessNames;
}

public sealed record DetectedApp(CatalogApp Definition, string ExePath, string Arguments, IReadOnlyList<string> ProcessNames, string Source);

/// <summary>Finds installed sims and sim racing apps on this PC.</summary>
public sealed class Scanner
{
    private readonly ISystemProbe _probe;
    private readonly Catalog _catalog;

    public Scanner(Catalog catalog, ISystemProbe probe)
    {
        _catalog = catalog;
        _probe = probe;
    }

    public IReadOnlyList<DetectedSim> FindSims()
    {
        var steamApps = FindSteamInstallDirs();
        var programs = SafeList(_probe.GetInstalledPrograms);
        var result = new List<DetectedSim>();

        foreach (var sim in _catalog.Sims)
        {
            // 1. Steam library
            if (sim.SteamAppId is int id && steamApps.TryGetValue(id, out var dir))
            {
                if (sim.ProcessNames.Count > 0)
                    result.Add(new DetectedSim(sim, FindExe(dir, sim.ProcessNames), "Steam"));
                else
                {
                    // New sims whose exe names are not in the catalog: take them from the game folder.
                    var (exe, names) = GuessGameExes(dir);
                    result.Add(new DetectedSim(sim, exe, "Steam", names));
                }
                continue;
            }
            // 2. Known install paths (e.g. iRacing outside Steam)
            var known = sim.KnownPaths.Select(_probe.ExpandEnvironment).FirstOrDefault(_probe.FileExists);
            if (known != null)
            {
                result.Add(new DetectedSim(sim, known, "Install folder"));
                continue;
            }
            // 3. Apps & Features
            var program = programs.FirstOrDefault(p => MatchesAny(p.DisplayName, sim.UninstallNames));
            if (program != null)
            {
                var exe = program.InstallLocation is { Length: > 0 } loc && _probe.DirectoryExists(loc)
                    ? FindExe(loc, sim.ProcessNames)
                    : null;
                result.Add(new DetectedSim(sim, exe, "Windows app list"));
            }
        }
        return result;
    }

    public IReadOnlyList<DetectedApp> FindApps()
    {
        var programs = SafeList(_probe.GetInstalledPrograms);
        var shortcuts = SafeList(_probe.GetStartMenuShortcuts);
        var result = new List<DetectedApp>();

        foreach (var app in _catalog.Apps.Where(a => a.Kind == CatalogKind.App))
        {
            var found = FromKnownPath(app) ?? FromShortcut(app, shortcuts) ?? FromProgramList(app, programs);
            if (found != null) result.Add(found);
        }
        return result;
    }

    private DetectedApp? FromKnownPath(CatalogApp app)
    {
        var path = app.KnownPaths.Select(_probe.ExpandEnvironment).FirstOrDefault(_probe.FileExists);
        return path == null ? null : Make(app, path, "", "Install folder");
    }

    private DetectedApp? FromShortcut(CatalogApp app, IReadOnlyList<Shortcut> shortcuts)
    {
        var names = app.UninstallNames.Concat(app.ExeNames).Append(app.Name);
        var sc = shortcuts.FirstOrDefault(s =>
            MatchesAny(s.Name, names) &&
            !IsUninstaller(s.Name) && (!IsHelperExe(s.TargetPath) || IsSquirrelStart(s.TargetPath, s.Arguments)) &&
            s.TargetPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
            _probe.FileExists(s.TargetPath)); // a shortcut can outlive its app
        return sc == null ? null : Make(app, sc.TargetPath, sc.Arguments, "Start menu");
    }

    private DetectedApp? FromProgramList(CatalogApp app, IReadOnlyList<InstalledProgram> programs)
    {
        foreach (var p in programs.Where(p => MatchesAny(p.DisplayName, app.UninstallNames)))
        {
            var icon = CleanIconPath(p.DisplayIcon);
            if (icon != null && icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                && !IsHelperExe(icon) && _probe.FileExists(icon))
                return Make(app, icon, "", "Windows app list");

            // Folders where the app may live: install location, icon folder, uninstaller folder.
            var dirs = new[] { p.InstallLocation, DirectoryOf(icon), DirectoryOf(ExeFromCommandLine(p.UninstallString)) }
                .Where(d => !string.IsNullOrWhiteSpace(d) && !IsSystemDir(d!) && _probe.DirectoryExists(d!))
                .Select(d => d!.TrimEnd('\\', '/'))
                .Distinct(StringComparer.OrdinalIgnoreCase);

            foreach (var dir in dirs)
            {
                var found = FindAppExe(dir, app);
                if (found != null) return Make(app, found.Value.Exe, found.Value.Args, "Windows app list");
            }
        }
        return null;
    }

    /// <summary>
    /// Picks the app's main exe in its install folder. Squirrel-installed apps
    /// (Update.exe + app-1.2.3\\App.exe) are started through Update.exe so updates keep working.
    /// </summary>
    internal (string Exe, string Args)? FindAppExe(string dir, CatalogApp app)
    {
        List<string> exes;
        try { exes = _probe.EnumerateFiles(dir, "*.exe", maxDepth: 2).ToList(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }

        var candidates = exes.Where(f => !IsHelperExe(f)).ToList();
        string? pick = null;

        var wanted = app.ExeNames.Select(n => Squash(ProcessName.Normalize(n))).ToList();
        if (wanted.Count > 0)
            pick = candidates.FirstOrDefault(f => wanted.Contains(Squash(ProcessName.FromPath(f))));

        if (pick == null)
        {
            var hints = app.UninstallNames.Append(app.Name).Select(Squash).Where(h => h.Length >= 3).ToList();
            pick = candidates
                .Where(f => hints.Any(h => Squash(ProcessName.FromPath(f)).Contains(h) || h.Contains(Squash(ProcessName.FromPath(f)))))
                .OrderBy(f => Depth(dir, f))
                .FirstOrDefault();
        }

        if (pick == null)
        {
            var top = candidates.Where(f => Depth(dir, f) == 0).ToList();
            if (top.Count == 1) pick = top[0];
        }
        if (pick == null) return null;

        var update = exes.FirstOrDefault(f => Depth(dir, f) == 0 &&
            ProcessName.FromPath(f).Equals("Update", StringComparison.OrdinalIgnoreCase));
        var parent = Path.GetFileName(DirectoryOf(pick) ?? "");
        if (update != null && parent.StartsWith("app-", StringComparison.OrdinalIgnoreCase))
            return (update, $"--processStart \"{Path.GetFileName(pick.Replace('\\', '/'))}\"");

        return (pick, "");
    }

    private static bool IsSquirrelStart(string exe, string args) =>
        ProcessName.FromPath(exe).Equals("Update", StringComparison.OrdinalIgnoreCase) &&
        args.Contains("--processStart", StringComparison.OrdinalIgnoreCase);

    private static int Depth(string root, string file)
    {
        var rel = file.Replace('\\', '/')[(root.Replace('\\', '/').TrimEnd('/').Length + 1)..];
        return rel.Count(c => c == '/');
    }

    /// <summary>Lowercase letters and digits only: "Trading Paints" -> "tradingpaints".</summary>
    internal static string Squash(string s) => new(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    private static string? DirectoryOf(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        var p = path.Replace('\\', '/');
        var i = p.LastIndexOf('/');
        return i > 0 ? path[..i] : null;
    }

    private static bool IsSystemDir(string dir)
    {
        var d = dir.Replace('\\', '/').TrimEnd('/').ToLowerInvariant();
        return d.EndsWith("/windows", StringComparison.Ordinal) || d.Contains("/windows/system32") || d.Contains("/windows/syswow64")
               || d.Contains("/windows/installer") || d.Contains("/package cache");
    }

    /// <summary>"\"C:\\x\\unins000.exe\" /SILENT" or "C:\\x\\Update.exe --uninstall" -> the exe path.</summary>
    internal static string? ExeFromCommandLine(string? cmd)
    {
        if (string.IsNullOrWhiteSpace(cmd)) return null;
        var s = cmd.Trim();
        if (s.StartsWith('"'))
        {
            var end = s.IndexOf('"', 1);
            return end > 1 ? s[1..end] : null;
        }
        var exe = s.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exe > 0 ? s[..(exe + 4)] : null;
    }

    private DetectedApp Make(CatalogApp app, string exe, string args, string source)
    {
        IReadOnlyList<string> processes = app.ProcessNames.Count > 0
            ? app.ProcessNames
            : new[] { LaunchedProcessName(exe, args) };
        return new DetectedApp(app, exe, args, processes, source);
    }

    /// <summary>
    /// Many Electron apps are started through Squirrel's Update.exe with "--processStart Real.exe".
    /// In that case the process to close later is Real, not Update.
    /// </summary>
    internal static string LaunchedProcessName(string exe, string args)
    {
        if (ProcessName.FromPath(exe).Equals("Update", StringComparison.OrdinalIgnoreCase))
        {
            var m = Regex.Match(args, "--processStart\\s+\"?([^\"]+?\\.exe)\"?", RegexOptions.IgnoreCase);
            if (m.Success) return ProcessName.FromPath(m.Groups[1].Value);
        }
        return ProcessName.FromPath(exe);
    }

    /// <summary>Steam app id -> install folder, for every Steam library on the PC.</summary>
    internal Dictionary<int, string> FindSteamInstallDirs()
    {
        var result = new Dictionary<int, string>();
        string? steam;
        try { steam = _probe.GetSteamPath(); } catch { return result; }
        if (string.IsNullOrEmpty(steam)) return result;

        var libraries = new List<string> { steam };
        var vdfPath = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (_probe.FileExists(vdfPath))
        {
            try
            {
                var root = VdfNode.Parse(_probe.ReadAllText(vdfPath));
                var folders = root["libraryfolders"] ?? root["LibraryFolders"];
                if (folders != null)
                {
                    foreach (var (_, node) in folders.Children)
                    {
                        // New format: { "path" "D:\\SteamLibrary" ... }. Old format: "1" "D:\\SteamLibrary".
                        var path = node["path"]?.Value ?? node.Value;
                        if (!string.IsNullOrWhiteSpace(path)) libraries.Add(path);
                    }
                }
            }
            catch (IOException) { }
        }

        foreach (var lib in libraries.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            foreach (var sim in _catalog.Sims.Where(s => s.SteamAppId.HasValue))
            {
                var id = sim.SteamAppId!.Value;
                if (result.ContainsKey(id)) continue;
                var manifest = Path.Combine(lib, "steamapps", $"appmanifest_{id}.acf");
                if (!_probe.FileExists(manifest)) continue;
                try
                {
                    var installDir = VdfNode.Parse(_probe.ReadAllText(manifest))["AppState"]?["installdir"]?.Value;
                    if (string.IsNullOrEmpty(installDir)) continue;
                    var full = Path.Combine(lib, "steamapps", "common", installDir);
                    if (_probe.DirectoryExists(full)) result[id] = full;
                }
                catch (IOException) { }
            }
        }
        return result;
    }

    private string? FindExe(string dir, IEnumerable<string> names)
    {
        var wanted = names.Select(n => ProcessName.Normalize(n) + ".exe").ToList();
        if (wanted.Count == 0) return null;
        try
        {
            return _probe.EnumerateFiles(dir, "*.exe", maxDepth: 3)
                .FirstOrDefault(f => wanted.Any(w => Path.GetFileName(f.Replace('\\', '/')).Equals(w, StringComparison.OrdinalIgnoreCase)));
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    /// <summary>Folders inside a game that hold tools, not the game.</summary>
    private static readonly string[] NonGameFolders =
        { "_commonredist", "redist", "redistributables", "directx", "easyanticheat", "battleye", "engine", "support", "tools", "prerequisites" };

    /// <summary>
    /// Finds a game's exes: the start exe in the main folder and, for Unreal games, the real
    /// "...-Win64-Shipping.exe" it launches. Both mean "the sim is running".
    /// </summary>
    internal (string? Exe, List<string> Names) GuessGameExes(string dir)
    {
        List<string> exes;
        try
        {
            var root = dir.Replace('\\', '/').TrimEnd('/') + "/";
            exes = _probe.EnumerateFiles(dir, "*.exe", maxDepth: 3)
                .Where(f => !IsHelperExe(f))
                .Where(f =>
                {
                    var rel = f.Replace('\\', '/');
                    rel = rel.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? rel[root.Length..] : rel;
                    return !rel.Split('/').SkipLast(1).Any(part => NonGameFolders.Contains(part.ToLowerInvariant()));
                })
                .ToList();
        }
        catch (IOException) { return (null, new()); }
        catch (UnauthorizedAccessException) { return (null, new()); }

        var top = exes.Where(f => Path.GetDirectoryName(f.Replace('\\', '/'))!.Replace('\\', '/').TrimEnd('/')
                                   .Equals(dir.Replace('\\', '/').TrimEnd('/'), StringComparison.OrdinalIgnoreCase)).ToList();
        var shipping = exes.Where(f => ProcessName.FromPath(f).EndsWith("-Shipping", StringComparison.OrdinalIgnoreCase)).ToList();
        var chosen = top.Concat(shipping).ToList();
        if (chosen.Count == 0) chosen = exes.Take(3).ToList();
        var names = chosen.Select(ProcessName.FromPath).Where(n => !ProcessName.IsGeneric(n))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return (top.FirstOrDefault() ?? chosen.FirstOrDefault(), names);
    }

    /// <summary>Whole-word, case-insensitive match, so "VRS" does not match "Drivers".</summary>
    internal static bool MatchesAny(string text, IEnumerable<string> patterns) =>
        patterns.Any(p => !string.IsNullOrWhiteSpace(p) &&
            Regex.IsMatch(text, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(p)}(?![\p{{L}}\p{{N}}])", RegexOptions.IgnoreCase));

    private static bool IsUninstaller(string path)
    {
        var name = ProcessName.FromPath(path).ToLowerInvariant();
        // Not "installer": some real apps are called that (e.g. HYMO Auto Installer).
        return name.StartsWith("unins", StringComparison.Ordinal) || name.Contains("uninstall") || name.Contains("deinstall")
               || name == "setup" || name.StartsWith("setup_", StringComparison.Ordinal) || name.StartsWith("setup-", StringComparison.Ordinal);
    }

    /// <summary>Exes that are never the app itself: uninstallers, updaters, crash reporters, runtimes.</summary>
    private static bool IsHelperExe(string path)
    {
        if (IsUninstaller(path)) return true;
        var name = ProcessName.FromPath(path).ToLowerInvariant();
        string[] helpers = { "update", "updater", "crashpad", "crashreport", "crashhandler", "elevate", "helper",
                             "vc_redist", "vcredist", "dxsetup", "dotnet", "createdump", "squirrel" };
        return helpers.Any(h => name == h || name.StartsWith(h + "_", StringComparison.Ordinal) || name.EndsWith(h, StringComparison.Ordinal) || name.Contains("crash"));
    }

    /// <summary>DisplayIcon looks like "\"C:\\x\\app.exe\",0".</summary>
    internal static string? CleanIconPath(string? icon)
    {
        if (string.IsNullOrWhiteSpace(icon)) return null;
        var s = icon.Trim();
        var comma = s.LastIndexOf(',');
        if (comma > 0 && int.TryParse(s[(comma + 1)..].Trim(), out _)) s = s[..comma];
        return s.Trim().Trim('"');
    }

    private static IReadOnlyList<T> SafeList<T>(Func<IEnumerable<T>> source)
    {
        try { return source().ToList(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or PlatformNotSupportedException or System.Security.SecurityException)
        {
            return Array.Empty<T>();
        }
    }
}
