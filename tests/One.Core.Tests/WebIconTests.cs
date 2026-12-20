using System.Text;
using One.Core.Models;
using One.Core.Services;

namespace One.Core.Tests;

public class WebIconTests
{
    private static byte[] Png(int w, int h)
    {
        var d = new byte[33];
        new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10 }.CopyTo(d, 0);
        d[16] = (byte)(w >> 24); d[17] = (byte)(w >> 16); d[18] = (byte)(w >> 8); d[19] = (byte)w;
        d[20] = (byte)(h >> 24); d[21] = (byte)(h >> 16); d[22] = (byte)(h >> 8); d[23] = (byte)h;
        return d;
    }

    private static byte[] Ico(params int[] sizes)
    {
        var d = new byte[6 + sizes.Length * 16 + 8];
        d[2] = 1; d[4] = (byte)sizes.Length;
        for (int i = 0; i < sizes.Length; i++) { d[6 + i * 16] = (byte)(sizes[i] % 256); d[7 + i * 16] = (byte)(sizes[i] % 256); }
        return d;
    }

    [Fact]
    public void Sniffs_png_ico_svg_and_rejects_html()
    {
        Assert.Equal(("image/png", 180), Info(Png(180, 180)));
        Assert.Equal(("image/x-icon", 256), Info(Ico(16, 32, 256)));
        Assert.Equal(("image/svg+xml", ImageSniffer.VectorSize), Info(Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><svg xmlns=\"http://www.w3.org/2000/svg\"></svg>")));
        Assert.Null(ImageSniffer.Sniff(Encoding.UTF8.GetBytes("<!doctype html><html><body>Not found</body></html>")));

        static (string, int) Info(byte[] d) { var i = ImageSniffer.Sniff(d)!; return (i.MimeType, i.Size); }
    }

    [Fact]
    public void Finds_icon_links_with_sizes_and_skips_mask_icons()
    {
        const string html = """
            <html><head>
            <link rel="icon" href="/favicon-32.png" sizes="32x32">
            <link href='/img/touch.png' rel='apple-touch-icon'>
            <LINK REL="shortcut icon" HREF="https://cdn.example.com/f.ico">
            <link rel="mask-icon" href="/safari.svg" color="#000">
            <link rel="icon" type="image/svg+xml" href="logo.svg">
            <link rel="stylesheet" href="/site.css">
            </head></html>
            """;
        var links = IconLinks.Parse(html, new Uri("https://example.com/en/"));
        Assert.Equal(new[]
        {
            "https://example.com/en/logo.svg",
            "https://example.com/img/touch.png",
            "https://example.com/favicon-32.png",
            "https://cdn.example.com/f.ico",
        }, links.Select(l => l.Url.AbsoluteUri));
    }

    [Fact]
    public async Task Picks_the_biggest_icon_of_the_site()
    {
        var files = new Dictionary<string, byte[]>
        {
            ["https://app.example/"] = Encoding.UTF8.GetBytes("<link rel=icon href=/small.png sizes=16x16><link rel=apple-touch-icon href=/big.png>"),
            ["https://app.example/small.png"] = Png(16, 16),
            ["https://app.example/big.png"] = Png(180, 180),
            ["https://app.example/favicon.ico"] = Ico(32),
        };
        var finder = new WebIconFinder(Fake(files));
        var icon = await finder.FindAsync(new IconSource("x", new Uri("https://app.example/"), null, null), default);
        Assert.Equal(180, icon!.Size);
    }

    [Fact]
    public async Task Falls_back_to_the_steam_icon()
    {
        var files = new Dictionary<string, byte[]>
        {
            ["https://store.steampowered.com/app/244210/"] = Encoding.UTF8.GetBytes(
                "<div class=\"apphub_AppIcon\"><img src=\"https://cdn.example/steam/244210/abc.png\"><div class=\"overlay\"></div></div>"),
            ["https://cdn.example/steam/244210/abc.png"] = Png(32, 32),
        };
        var finder = new WebIconFinder(Fake(files));
        var icon = await finder.FindAsync(new IconSource("ac", null, null, 244210), default);
        Assert.Equal(32, icon!.Size);
    }

    [Fact]
    public async Task Returns_null_when_nothing_is_found()
    {
        var finder = new WebIconFinder(Fake(new Dictionary<string, byte[]>()));
        Assert.Null(await finder.FindAsync(new IconSource("x", new Uri("https://none.example/"), null, null), default));
    }

    [Fact]
    public void Ignores_shared_hosts_like_github_and_steam_search()
    {
        Assert.Null(IconSource.For(new CatalogApp { Id = "a", Website = "https://github.com/someone/tool" }).Site);
        Assert.Null(IconSource.For(new CatalogApp { Id = "b", Website = "https://someone.github.io/Tool/" }).Site);
        Assert.Null(IconSource.For(new CatalogApp { Id = "c", Website = "https://store.steampowered.com/search/?term=x" }).Site);
        Assert.Equal("https://acstuff.ru/", IconSource.For(new CatalogApp { Id = "d", Website = "https://acstuff.ru/patch/" }).Site!.AbsoluteUri);
    }

    [Fact]
    public void Store_remembers_logos_and_misses()
    {
        var dir = Path.Combine(Path.GetTempPath(), "one-icons-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new WebIconStore(dir);
            Assert.True(store.NeedsLookup("racelab"));
            store.Save("racelab", ImageSniffer.Sniff(Png(64, 64))!);
            store.SaveMissing("kapps");
            Assert.True(store.Has("racelab"));
            Assert.False(store.NeedsLookup("racelab"));
            Assert.False(store.NeedsLookup("kapps"));
            Assert.Equal(64, new WebIconStore(dir).Read("racelab")!.Size);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Built_in_catalog_has_a_logo_source_for_most_entries()
    {
        var c = Catalog.LoadBuiltIn();
        var sources = c.Sims.Select(IconSource.For).Concat(c.Apps.Select(IconSource.For)).ToList();
        Assert.True(sources.Count(s => !s.IsEmpty) >= sources.Count * 3 / 4);
    }

    private static WebIconFinder.Fetch Fake(Dictionary<string, byte[]> files) => (url, _) =>
        Task.FromResult(files.TryGetValue(url.AbsoluteUri, out var d) ? ((byte[], Uri)?)(d, url) : null);
}
