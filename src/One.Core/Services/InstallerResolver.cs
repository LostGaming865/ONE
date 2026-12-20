using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using One.Core.Models;

namespace One.Core.Services;

/// <summary>
/// Finds the direct installer link of a catalog app: a fixed link from the catalog, the newest
/// GitHub release, or the installer link on the publisher's download page. Returns null when
/// there is none; ONE then opens the page in the browser instead.
/// </summary>
public sealed class InstallerResolver
{
    private readonly WebIconFinder.Fetch _fetch;

    public InstallerResolver(WebIconFinder.Fetch fetch) => _fetch = fetch;

    public async Task<Uri?> ResolveAsync(CatalogApp app, CancellationToken token)
    {
        if (Https(app.InstallerUrl) is Uri fixedUrl) return fixedUrl;

        if (!string.IsNullOrWhiteSpace(app.GithubRepo))
        {
            var url = await FromGithubAsync(app.GithubRepo!, app.AssetPattern, token);
            if (url != null) return url;
        }

        foreach (var page in new[] { app.DownloadPage, app.Website }.Select(Https).OfType<Uri>().DistinctBy(u => u.AbsoluteUri))
        {
            if (IsSharedHost(page)) continue;
            var result = await _fetch(page, token);
            if (result is not { } r) continue;
            var best = BestInstallerLink(Encoding.UTF8.GetString(r.Data), r.FinalUrl, app.AssetPattern);
            if (best != null) return best;
        }
        return null;
    }

    private async Task<Uri?> FromGithubAsync(string repo, string? pattern, CancellationToken token)
    {
        var r = await _fetch(new Uri($"https://api.github.com/repos/{repo.Trim('/')}/releases/latest"), token);
        if (r is not { } res) return null;
        try
        {
            using var doc = JsonDocument.Parse(res.Data);
            if (!doc.RootElement.TryGetProperty("assets", out var assets)) return null;
            var links = assets.EnumerateArray()
                .Select(a => a.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null)
                .OfType<string>()
                .Select(Https).OfType<Uri>();
            return Pick(links, pattern);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static readonly Regex AbsoluteLink = new(@"https://[^""'\s<>()\\]+?\.(?:exe|msi|zip|rar)(?:\?[^""'\s<>()\\]*)?(?=[""'\s<>)\\]|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex HrefLink = new(@"href\s*=\s*[""']([^""']+?\.(?:exe|msi|zip|rar)(?:\?[^""']*)?)[""']", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>The most likely Windows installer link on a download page.</summary>
    public static Uri? BestInstallerLink(string html, Uri page, string? pattern = null)
    {
        var links = new List<Uri>();
        foreach (Match m in HrefLink.Matches(html))
            if (Uri.TryCreate(page, System.Net.WebUtility.HtmlDecode(m.Groups[1].Value), out var u)) links.Add(u);
        foreach (Match m in AbsoluteLink.Matches(html))
            if (Uri.TryCreate(System.Net.WebUtility.HtmlDecode(m.Value), UriKind.Absolute, out var u)) links.Add(u);
        return Pick(links.Where(u => u.Scheme == Uri.UriSchemeHttps), pattern);
    }

    private static readonly string[] BadWords = { "arm64", "arm", "mac", "osx", "darwin", "linux", "debug", "symbols", "pdb", "source", "src", "beta", "old", "legacy", "uninstall", "x86" };
    private static readonly string[] GoodWords = { "setup", "install", "win", "x64", "latest", "release" };

    internal static Uri? Pick(IEnumerable<Uri> links, string? pattern)
    {
        var regex = string.IsNullOrWhiteSpace(pattern) ? null : new Regex(pattern, RegexOptions.IgnoreCase);
        return links
            .DistinctBy(u => u.AbsoluteUri)
            .Where(u => regex == null || regex.IsMatch(u.AbsoluteUri))
            .Select(u => (Url: u, Score: Score(u)))
            .Where(x => x.Score > -50)
            .OrderByDescending(x => x.Score)
            .Select(x => x.Url)
            .FirstOrDefault();
    }

    private static int Score(Uri u)
    {
        var file = Uri.UnescapeDataString(u.AbsolutePath).ToLowerInvariant();
        var name = file[(file.LastIndexOf('/') + 1)..];
        var words = Regex.Split(name, @"[^a-z0-9]+");
        var score = name.EndsWith(".exe", StringComparison.Ordinal) ? 30 : name.EndsWith(".msi", StringComparison.Ordinal) ? 25 : 10; // .zip and .rar last
        score += GoodWords.Count(w => words.Contains(w) || name.Contains(w)) * 5;
        score -= BadWords.Count(w => words.Contains(w)) * 20;
        if (words.Contains("uninstall") || name.StartsWith("unins", StringComparison.Ordinal)) score -= 100;
        return score;
    }

    private static Uri? Https(string? s) =>
        Uri.TryCreate(s, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps ? u : null;

    private static bool IsSharedHost(Uri u) =>
        u.Host.EndsWith("steampowered.com", StringComparison.OrdinalIgnoreCase) || u.Host.Equals("www.google.com", StringComparison.OrdinalIgnoreCase);

    /// <summary>The file extension the bytes stand for (.exe, .msi, .zip), or null when they are no installer.</summary>
    public static string? ExtensionFor(ReadOnlySpan<byte> head) =>
        !LooksLikeInstaller(head) ? null
        : head[0] == 'M' ? ".exe" : head[0] == 0xD0 ? ".msi" : head[0] == 'R' ? ".rar" : ".zip";

    /// <summary>True when the bytes look like a Windows installer or archive (not an HTML error page).</summary>
    public static bool LooksLikeInstaller(ReadOnlySpan<byte> head) =>
        head.Length >= 4 && (
            (head[0] == 'M' && head[1] == 'Z') ||                                     // .exe
            (head[0] == 0xD0 && head[1] == 0xCF && head[2] == 0x11 && head[3] == 0xE0) || // .msi
            (head[0] == 'P' && head[1] == 'K') ||                                     // .zip / .msix
            (head[0] == 'R' && head[1] == 'a' && head[2] == 'r' && head[3] == '!'));  // .rar
}
