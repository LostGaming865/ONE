using System.Text;
using One.Core.Models;
using One.Core.Services;

namespace One.Core.Tests;

public class InstallerResolverTests
{
    private static WebIconFinder.Fetch FakeFetch(Dictionary<string, string> pages) => (url, _) =>
        Task.FromResult<(byte[] Data, Uri FinalUrl)?>(pages.TryGetValue(url.AbsoluteUri, out var body)
            ? (Encoding.UTF8.GetBytes(body), url)
            : null);

    [Fact]
    public void PicksWindowsInstallerFromDownloadPage()
    {
        const string html = """
            <a href="/files/App-mac.zip">Mac</a>
            <a href="/files/App-Setup-x64.exe">Windows</a>
            <a href="https://cdn.example.com/App-linux.zip">Linux</a>
            """;
        var best = InstallerResolver.BestInstallerLink(html, new Uri("https://example.com/download/"));
        Assert.Equal("https://example.com/files/App-Setup-x64.exe", best?.AbsoluteUri);
    }

    [Fact]
    public void IgnoresUninstallerAndHttpLinks()
    {
        const string html = """
            <a href="http://example.com/App.exe">plain http</a>
            <a href="/unins000.exe">uninstall</a>
            """;
        Assert.Null(InstallerResolver.BestInstallerLink(html, new Uri("https://example.com/")));
    }

    [Fact]
    public async Task UsesNewestGithubReleaseAsset()
    {
        var fetch = FakeFetch(new()
        {
            ["https://api.github.com/repos/owner/tool/releases/latest"] = """
                {"assets":[
                  {"browser_download_url":"https://github.com/owner/tool/releases/download/v2/tool-2.0-symbols.zip"},
                  {"browser_download_url":"https://github.com/owner/tool/releases/download/v2/tool-2.0.msi"}
                ]}
                """
        });
        var app = new CatalogApp { Id = "tool", Name = "Tool", GithubRepo = "owner/tool" };
        var url = await new InstallerResolver(fetch).ResolveAsync(app, CancellationToken.None);
        Assert.Equal("https://github.com/owner/tool/releases/download/v2/tool-2.0.msi", url?.AbsoluteUri);
    }

    [Fact]
    public async Task FixedInstallerUrlWins()
    {
        var app = new CatalogApp { Id = "a", Name = "A", InstallerUrl = "https://example.com/a.exe", GithubRepo = "x/y" };
        var url = await new InstallerResolver(FakeFetch(new())).ResolveAsync(app, CancellationToken.None);
        Assert.Equal("https://example.com/a.exe", url?.AbsoluteUri);
    }

    [Fact]
    public async Task ReturnsNullWhenNothingFound()
    {
        var app = new CatalogApp { Id = "a", Name = "A", Website = "https://example.com/" };
        var fetch = FakeFetch(new() { ["https://example.com/"] = "<html>no links</html>" });
        Assert.Null(await new InstallerResolver(fetch).ResolveAsync(app, CancellationToken.None));
    }

    [Theory]
    [InlineData(new byte[] { (byte)'M', (byte)'Z', 0x90, 0 }, true)]
    [InlineData(new byte[] { 0xD0, 0xCF, 0x11, 0xE0 }, true)]
    [InlineData(new byte[] { (byte)'P', (byte)'K', 3, 4 }, true)]
    [InlineData(new byte[] { (byte)'<', (byte)'!', (byte)'D', (byte)'O' }, false)]
    public void RecognisesInstallerBytes(byte[] head, bool expected) =>
        Assert.Equal(expected, InstallerResolver.LooksLikeInstaller(head));

    [Fact]
    public void GivesExtensionFromBytes()
    {
        Assert.Equal(".exe", InstallerResolver.ExtensionFor(new byte[] { (byte)'M', (byte)'Z', 0, 0 }));
        Assert.Equal(".msi", InstallerResolver.ExtensionFor(new byte[] { 0xD0, 0xCF, 0x11, 0xE0 }));
        Assert.Equal(".rar", InstallerResolver.ExtensionFor("Rar!"u8));
        Assert.Null(InstallerResolver.ExtensionFor("<htm"u8));
    }
}
