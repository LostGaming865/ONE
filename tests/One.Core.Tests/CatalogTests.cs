using System.Text.RegularExpressions;
using One.Core.Models;
using One.Core.Services;

namespace One.Core.Tests;

/// <summary>Checks the built-in catalog for mistakes that would only show up on a user's PC.</summary>
public class CatalogTests
{
    private static readonly Catalog C = Catalog.LoadBuiltIn();

    private static IEnumerable<(string Id, string Field, string Url)> Urls()
    {
        foreach (var s in C.Sims)
        {
            if (s.Website != null) yield return (s.Id, "website", s.Website);
            if (s.IconSite != null) yield return (s.Id, "iconSite", s.IconSite);
            if (s.IconUrl != null) yield return (s.Id, "iconUrl", s.IconUrl);
        }
        foreach (var a in C.Apps)
        {
            if (a.Website != null) yield return (a.Id, "website", a.Website);
            if (a.InstallerUrl != null) yield return (a.Id, "installerUrl", a.InstallerUrl);
            if (a.DownloadPage != null) yield return (a.Id, "downloadPage", a.DownloadPage);
            if (a.IconSite != null) yield return (a.Id, "iconSite", a.IconSite);
            if (a.IconUrl != null) yield return (a.Id, "iconUrl", a.IconUrl);
        }
    }

    [Fact]
    public void LoadsWithSimsAndApps()
    {
        Assert.True(C.Sims.Count >= 9);
        Assert.True(C.Apps.Count >= 40);
    }

    [Fact]
    public void IdsAreUniqueAndSimple()
    {
        var ids = C.Sims.Select(s => s.Id).Concat(C.Apps.Select(a => a.Id)).ToList();
        var dupes = ids.GroupBy(i => i, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        Assert.True(dupes.Count == 0, "Duplicate ids: " + string.Join(", ", dupes));
        // Ids end up in file names (logos) and addresses (https://one.app/logo/{id}).
        Assert.All(ids, id => Assert.Matches("^[a-z0-9][a-z0-9-]*$", id));
    }

    [Fact]
    public void EveryEntryHasNameCategoryAndText()
    {
        Assert.All(C.Sims, s => Assert.False(string.IsNullOrWhiteSpace(s.Name), s.Id));
        Assert.All(C.Apps, a =>
        {
            Assert.False(string.IsNullOrWhiteSpace(a.Name), a.Id);
            Assert.False(string.IsNullOrWhiteSpace(a.Category), a.Id);
            Assert.False(string.IsNullOrWhiteSpace(a.Description), a.Id);
        });
    }

    [Fact]
    public void AllLinksAreHttps()
    {
        var bad = Urls().Where(u => !Uri.TryCreate(u.Url, UriKind.Absolute, out var x) || x.Scheme != Uri.UriSchemeHttps)
            .Select(u => $"{u.Id}.{u.Field}={u.Url}").ToList();
        Assert.True(bad.Count == 0, "Not https: " + string.Join(", ", bad));
    }

    [Fact]
    public void WebEntriesHaveAWebsite()
    {
        Assert.All(C.Apps.Where(a => a.Kind == CatalogKind.Web), a => Assert.False(string.IsNullOrWhiteSpace(a.Website), a.Id));
    }

    [Fact]
    public void GithubReposAndPatternsAreValid()
    {
        foreach (var a in C.Apps.Where(a => a.GithubRepo != null))
            Assert.Matches(@"^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$", a.GithubRepo!);
        foreach (var a in C.Apps.Where(a => a.AssetPattern != null))
            _ = new Regex(a.AssetPattern!); // throws when the pattern is broken
    }

    [Fact]
    public void InstallerLinksPointToFiles()
    {
        foreach (var a in C.Apps.Where(a => a.InstallerUrl != null))
        {
            var u = new Uri(a.InstallerUrl!);
            // Either a file link or the publisher's own download address (it is checked by content when downloaded).
            Assert.True(Regex.IsMatch(u.AbsolutePath, @"\.(exe|msi|zip|rar)$", RegexOptions.IgnoreCase) || u.AbsolutePath.Length <= 1
                        || u.AbsolutePath.EndsWith("/download", StringComparison.OrdinalIgnoreCase), $"{a.Id}: {a.InstallerUrl}");
        }
    }

    [Fact]
    public void UsbIdsParseAndBrandsAreNamed()
    {
        foreach (var a in C.Apps.Where(a => a.UsbIds.Count > 0 || a.UsbNames.Count > 0))
        {
            Assert.False(string.IsNullOrWhiteSpace(a.HardwareBrand), a.Id);
            foreach (var id in a.UsbIds)
            {
                Assert.Matches("^[0-9A-Fa-f]{4}(:[0-9A-Fa-f]{4})?$", id);
                var parts = id.Split(':');
                var device = new UsbId(Convert.ToUInt16(parts[0], 16), parts.Length > 1 ? Convert.ToUInt16(parts[1], 16) : (ushort)0x1234);
                Assert.True(HardwareMatcher.Matches(id, device), $"{a.Id}: {id}");
            }
        }
    }

    [Fact]
    public void VendorIdsSharedByManyMakersAreNarrowedToProducts()
    {
        // 0483 (STMicroelectronics) and 16D0 (MCS) are used by many small makers: a whole-vendor match would be wrong.
        var shared = new[] { "0483", "16D0", "1209", "0444" };
        foreach (var a in C.Apps)
            Assert.DoesNotContain(a.UsbIds, id => shared.Contains(id, StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void SimsCanBeFound()
    {
        // A sim needs a way to be found: Steam, a known path or its name in "Apps & features".
        Assert.All(C.Sims, s => Assert.True(s.SteamAppId != null || s.KnownPaths.Count > 0 || s.UninstallNames.Count > 0, s.Id));
        // And a way to be noticed running: its process names, or (Steam) names read from its folder.
        Assert.All(C.Sims, s => Assert.True(s.ProcessNames.Count > 0 || s.SteamAppId != null, s.Id));
    }

    [Fact]
    public void BuiltInLogosBelongToCatalogEntries()
    {
        var root = RepoRoot();
        var dir = Path.Combine(root, "src", "One", "Assets", "logos");
        var ids = C.Sims.Select(s => s.Id).Concat(C.Apps.Select(a => a.Id)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var orphans = Directory.EnumerateFiles(dir, "*.png").Select(Path.GetFileNameWithoutExtension).Where(n => !ids.Contains(n!)).ToList();
        Assert.True(orphans.Count == 0, "Logos without catalog entry: " + string.Join(", ", orphans));
    }

    [Fact]
    public void AppsThatCanDownloadHaveASource()
    {
        foreach (var a in C.Apps.Where(a => a.CanDownload))
            Assert.True(a.InstallerUrl != null || a.GithubRepo != null || a.DownloadPage != null || a.Website != null, a.Id);
        Assert.All(C.Apps, a => Assert.StartsWith("https://", a.DownloadPageOrSearch));
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "One.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("One.sln not found");
    }
}
