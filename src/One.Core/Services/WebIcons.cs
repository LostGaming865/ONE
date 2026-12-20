using System.Text;
using System.Text.RegularExpressions;
using One.Core.Models;

namespace One.Core.Services;

/// <summary>An image file and what it is.</summary>
public sealed record WebImage(byte[] Data, string MimeType, int Size)
{
    public string DataUrl => $"data:{MimeType};base64,{Convert.ToBase64String(Data)}";
}

/// <summary>Reads the type and pixel size of an image from its first bytes.</summary>
public static class ImageSniffer
{
    /// <summary>Size used for SVG, which scales to any size.</summary>
    public const int VectorSize = 512;

    /// <returns>null when the bytes are not an image (for example an HTML error page).</returns>
    public static WebImage? Sniff(byte[] d)
    {
        if (d.Length < 12) return null;
        // PNG: width and height in the IHDR chunk.
        if (d[0] == 0x89 && d[1] == 'P' && d[2] == 'N' && d[3] == 'G' && d.Length >= 24)
            return new WebImage(d, "image/png", Math.Min(BigEndian32(d, 16), BigEndian32(d, 20)));
        // ICO: a directory of images; 0 means 256 px.
        if (d[0] == 0 && d[1] == 0 && d[2] == 1 && d[3] == 0)
        {
            int count = d[4] | (d[5] << 8), best = 0;
            for (int i = 0; i < count && 6 + i * 16 + 1 < d.Length; i++)
            {
                int w = d[6 + i * 16] == 0 ? 256 : d[6 + i * 16];
                int h = d[7 + i * 16] == 0 ? 256 : d[7 + i * 16];
                best = Math.Max(best, Math.Min(w, h));
            }
            return count > 0 ? new WebImage(d, "image/x-icon", best) : null;
        }
        // GIF
        if (d[0] == 'G' && d[1] == 'I' && d[2] == 'F')
            return new WebImage(d, "image/gif", Math.Min(d[6] | (d[7] << 8), d[8] | (d[9] << 8)));
        // JPEG: look for a start-of-frame marker.
        if (d[0] == 0xFF && d[1] == 0xD8)
        {
            int i = 2;
            while (i + 9 < d.Length)
            {
                if (d[i] != 0xFF) { i++; continue; }
                var marker = d[i + 1];
                if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
                    return new WebImage(d, "image/jpeg", Math.Min((d[i + 5] << 8) | d[i + 6], (d[i + 7] << 8) | d[i + 8]));
                i += 2 + ((d[i + 2] << 8) | d[i + 3]);
            }
            return new WebImage(d, "image/jpeg", 0);
        }
        // WebP
        if (d[0] == 'R' && d[1] == 'I' && d[2] == 'F' && d[3] == 'F' && d[8] == 'W' && d[9] == 'E' && d[10] == 'B' && d[11] == 'P' && d.Length >= 30)
        {
            var kind = Encoding.ASCII.GetString(d, 12, 4);
            int w = 0, h = 0;
            if (kind == "VP8X") { w = 1 + (d[24] | (d[25] << 8) | (d[26] << 16)); h = 1 + (d[27] | (d[28] << 8) | (d[29] << 16)); }
            else if (kind == "VP8L") { var b = d[21] | (d[22] << 8) | (d[23] << 16) | (d[24] << 24); w = 1 + (b & 0x3FFF); h = 1 + ((b >> 14) & 0x3FFF); }
            else if (kind == "VP8 ") { w = (d[26] | (d[27] << 8)) & 0x3FFF; h = (d[28] | (d[29] << 8)) & 0x3FFF; }
            return new WebImage(d, "image/webp", Math.Min(w, h));
        }
        // SVG (text)
        var head = Encoding.UTF8.GetString(d, 0, Math.Min(d.Length, 1024)).TrimStart('\uFEFF', ' ', '\r', '\n', '\t');
        if ((head.StartsWith("<svg", StringComparison.OrdinalIgnoreCase) || head.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase))
            && head.Contains("<svg", StringComparison.OrdinalIgnoreCase))
            return new WebImage(d, "image/svg+xml", VectorSize);
        return null;
    }

    private static int BigEndian32(byte[] d, int i) => (d[i] << 24) | (d[i + 1] << 16) | (d[i + 2] << 8) | d[i + 3];
}

/// <summary>An icon a web page links to, with the size the page claims for it.</summary>
public sealed record IconLink(Uri Url, int ClaimedSize);

/// <summary>Finds the icons a home page links to (favicon, apple-touch-icon, SVG icon).</summary>
public static class IconLinks
{
    private static readonly Regex LinkTag = new(@"<link\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Attr = new(@"([a-zA-Z-]+)\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))", RegexOptions.Compiled);
    private static readonly Regex BaseTag = new(@"<base\b[^>]*href\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static List<IconLink> Parse(string html, Uri page)
    {
        var baseUri = page;
        var b = BaseTag.Match(html);
        if (b.Success && Uri.TryCreate(page, System.Net.WebUtility.HtmlDecode(b.Groups[1].Value), out var bu)) baseUri = bu;

        var result = new List<IconLink>();
        foreach (Match tag in LinkTag.Matches(html))
        {
            var attrs = new Dictionary<string, string>();
            foreach (Match m in Attr.Matches(tag.Value))
                attrs.TryAdd(m.Groups[1].Value.ToLowerInvariant(),
                    System.Net.WebUtility.HtmlDecode(m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Success ? m.Groups[3].Value : m.Groups[4].Value));
            if (!attrs.TryGetValue("rel", out var rel) || !attrs.TryGetValue("href", out var href)) continue;
            var rels = rel.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var isTouch = rels.Any(r => r.StartsWith("apple-touch-icon", StringComparison.Ordinal));
            if (!isTouch && !rels.Contains("icon")) continue; // "mask-icon" is a one-colour outline: skip it
            if (string.IsNullOrWhiteSpace(href) || href.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) continue;
            if (!Uri.TryCreate(baseUri, href.Trim(), out var url) || (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp)) continue;

            attrs.TryGetValue("sizes", out var sizes);
            attrs.TryGetValue("type", out var type);
            result.Add(new IconLink(url, ClaimedSize(sizes, type, url, isTouch)));
        }
        return result.DistinctBy(l => l.Url.AbsoluteUri).OrderByDescending(l => l.ClaimedSize).ToList();
    }

    private static int ClaimedSize(string? sizes, string? type, Uri url, bool isTouch)
    {
        if (!string.IsNullOrWhiteSpace(sizes))
        {
            if (sizes.Contains("any", StringComparison.OrdinalIgnoreCase)) return ImageSniffer.VectorSize;
            var best = 0;
            foreach (var s in sizes.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var p = s.ToLowerInvariant().Split('x');
                if (p.Length == 2 && int.TryParse(p[0], out var w) && int.TryParse(p[1], out var h)) best = Math.Max(best, Math.Min(w, h));
            }
            if (best > 0) return best;
        }
        if ((type?.Contains("svg") ?? false) || url.AbsolutePath.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)) return ImageSniffer.VectorSize;
        if (isTouch) return 180;
        return 32;
    }
}

/// <summary>
/// Finds a logo for an app or sim from the publisher's official website (or its Steam page),
/// so ONE can show a real picture instead of a letter tile when the app is not installed.
/// </summary>
public sealed class WebIconFinder
{
    /// <summary>Downloads a URL. Returns null when it fails.</summary>
    public delegate Task<(byte[] Data, Uri FinalUrl)?> Fetch(Uri url, CancellationToken token);

    private readonly Fetch _fetch;

    public WebIconFinder(Fetch fetch) => _fetch = fetch;

    /// <summary>Icons this small are only used when nothing better exists.</summary>
    public const int GoodSize = 64;

    public async Task<WebImage?> FindAsync(IconSource source, CancellationToken token)
    {
        WebImage? best = null;
        void Consider(WebImage? img)
        {
            if (img != null && (best == null || img.Size > best.Size)) best = img;
        }

        if (source.IconUrl != null)
        {
            Consider(await ImageAsync(source.IconUrl, token));
            if (best != null) return best;
        }

        if (source.Site != null)
        {
            var links = new List<IconLink>();
            var page = await _fetch(source.Site, token);
            if (page is { } p)
                links.AddRange(IconLinks.Parse(Encoding.UTF8.GetString(p.Data), p.FinalUrl));
            var root = page?.FinalUrl ?? source.Site;
            links.Add(new IconLink(new Uri(root, "/apple-touch-icon.png"), 180));
            links.Add(new IconLink(new Uri(root, "/favicon.ico"), 32));

            // Try the biggest first; stop once one is big enough.
            foreach (var link in links.DistinctBy(l => l.Url.AbsoluteUri).OrderByDescending(l => l.ClaimedSize).Take(6))
            {
                Consider(await ImageAsync(link.Url, token));
                if (best?.Size >= 128) break;
            }
        }

        if ((best == null || best.Size < GoodSize) && source.SteamAppId is int appId)
        {
            var store = await _fetch(new Uri($"https://store.steampowered.com/app/{appId}/"), token);
            if (store is { } s && SteamIconUrl(Encoding.UTF8.GetString(s.Data)) is Uri steamIcon)
                Consider(await ImageAsync(steamIcon, token));
        }

        if ((best == null || best.Size < GoodSize) && source.Site != null)
        {
            // Google's favicon service often has a bigger version of the site's icon.
            var host = Uri.EscapeDataString(source.Site.Host);
            var g = await ImageAsync(new Uri($"https://www.google.com/s2/favicons?domain={host}&sz=128"), token);
            if (g != null && g.Size > 16) Consider(g); // 16 px is Google's "no icon" globe
        }

        return best;
    }

    private static readonly Regex SteamIcon = new(@"class=""apphub_AppIcon""[^>]*>\s*<img[^>]+src=""([^""]+)""", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static Uri? SteamIconUrl(string html)
    {
        var m = SteamIcon.Match(html);
        return m.Success && Uri.TryCreate(System.Net.WebUtility.HtmlDecode(m.Groups[1].Value), UriKind.Absolute, out var u) ? u : null;
    }

    private async Task<WebImage?> ImageAsync(Uri url, CancellationToken token)
    {
        try
        {
            var r = await _fetch(url, token);
            return r == null ? null : ImageSniffer.Sniff(r.Value.Data);
        }
        catch (OperationCanceledException) { throw; }
        catch { return null; }
    }
}

/// <summary>Where to look for the logo of one catalog entry.</summary>
public sealed record IconSource(string Id, Uri? Site, Uri? IconUrl, int? SteamAppId)
{
    public bool IsEmpty => Site == null && IconUrl == null && SteamAppId == null;

    /// <summary>Sites that host many projects: their own icon would be wrong for the app.</summary>
    private static readonly string[] SharedHosts = ["github.com", "github.io", "store.steampowered.com", "steamcommunity.com", "google.com"];

    public static IconSource For(CatalogApp app) =>
        new(app.Id, SiteFrom(app.IconSite ?? app.Website), UrlFrom(app.IconUrl), app.SteamAppId);

    public static IconSource For(SimDefinition sim) =>
        new(sim.Id, SiteFrom(sim.IconSite ?? sim.Website), UrlFrom(sim.IconUrl), sim.SteamAppId);

    private static Uri? SiteFrom(string? s)
    {
        if (!Uri.TryCreate(s, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps) return null;
        if (SharedHosts.Any(h => u.Host.Equals(h, StringComparison.OrdinalIgnoreCase) || u.Host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase))) return null;
        return new Uri(u.GetLeftPart(UriPartial.Authority) + "/");
    }

    private static Uri? UrlFrom(string? s) =>
        Uri.TryCreate(s, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps ? u : null;
}

/// <summary>
/// Keeps found logos on disk (one file per catalog id), so each is downloaded only once.
/// A failed search is remembered for a week before ONE tries again.
/// </summary>
public sealed class WebIconStore
{
    private readonly string _folder;
    private readonly Dictionary<string, bool> _has = new(StringComparer.OrdinalIgnoreCase);
    private static readonly TimeSpan RetryAfter = TimeSpan.FromDays(7);

    public WebIconStore(string folder) => _folder = folder;

    private string ImageFile(string id) => Path.Combine(_folder, Safe(id) + ".img");
    private string MissFile(string id) => Path.Combine(_folder, Safe(id) + ".none");

    /// <summary>True when a logo for this id is stored.</summary>
    public bool Has(string? id)
    {
        if (string.IsNullOrEmpty(id)) return false;
        lock (_has)
        {
            if (_has.TryGetValue(id, out var hit)) return hit;
            var exists = File.Exists(ImageFile(id));
            _has[id] = exists;
            return exists;
        }
    }

    /// <summary>The stored logo, or null.</summary>
    public WebImage? Read(string id)
    {
        try
        {
            var file = ImageFile(id);
            return File.Exists(file) ? ImageSniffer.Sniff(File.ReadAllBytes(file)) : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>True when there is no logo yet and the last failed try is old enough.</summary>
    public bool NeedsLookup(string id)
    {
        if (File.Exists(ImageFile(id))) return false;
        var miss = MissFile(id);
        return !File.Exists(miss) || DateTime.UtcNow - File.GetLastWriteTimeUtc(miss) > RetryAfter;
    }

    public void Save(string id, WebImage image)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllBytes(ImageFile(id), image.Data);
        if (File.Exists(MissFile(id))) File.Delete(MissFile(id));
        lock (_has) _has[id] = true;
    }

    /// <summary>Remembers that no logo was found, so ONE does not look again for a week.</summary>
    public void SaveMissing(string id)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(MissFile(id), DateTime.UtcNow.ToString("O"));
    }

    private static string Safe(string id) => string.Concat(id.Split(Path.GetInvalidFileNameChars()));
}
