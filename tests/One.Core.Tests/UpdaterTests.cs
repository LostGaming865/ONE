using System.Net;
using System.Security.Cryptography;
using One.Core.Services;
using Xunit;

namespace One.Core.Tests;

public class UpdaterTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "one-update-" + Guid.NewGuid().ToString("N"));
    private static readonly byte[] Setup = "MZ fake setup"u8.ToArray();
    private static readonly string SetupHash = Convert.ToHexString(SHA256.HashData(Setup)).ToLowerInvariant();

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Requests.Add(request);
            return Task.FromResult(answer(request));
        }
    }

    private static string Release(string tag = "v1.10.0", string asset = "ONE-Setup.exe", string? digest = null,
        bool draft = false, bool prerelease = false, long size = 13) => $$"""
        {
          "tag_name": "{{tag}}", "draft": {{(draft ? "true" : "false")}}, "prerelease": {{(prerelease ? "true" : "false")}},
          "html_url": "https://github.com/owner/ONE/releases/tag/{{tag}}",
          "published_at": "2026-12-18T19:00:00Z",
          "body": "- Play time per sim\r\n- CPU and RAM in the title bar\r\n",
          "assets": [
            { "name": "notes.txt", "browser_download_url": "https://github.com/owner/ONE/releases/download/{{tag}}/notes.txt", "size": 5 },
            { "name": "{{asset}}", "size": {{size}},
              "browser_download_url": "https://github.com/owner/ONE/releases/download/{{tag}}/{{asset}}"
              {{(digest == null ? "" : $", \"digest\": \"{digest}\"")}} }
          ]
        }
        """;

    private static HttpResponseMessage Ok(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json) };

    [Fact]
    public void ReadsAGitHubRelease()
    {
        var info = Updater.ParseRelease(Release(digest: "sha256:" + SetupHash.ToUpperInvariant()))!;
        Assert.Equal(new Version(1, 10, 0), info.Version);
        Assert.EndsWith("/v1.10.0/ONE-Setup.exe", info.DownloadUrl);
        Assert.Equal(SetupHash, info.Sha256);
        Assert.Equal(13, info.Size);
        Assert.StartsWith("- Play time per sim", info.Notes);
        Assert.Equal("https://github.com/owner/ONE/releases/tag/v1.10.0", info.PageUrl);
        Assert.Equal(new DateTimeOffset(2026, 12, 18, 19, 0, 0, TimeSpan.Zero), info.Published);
    }

    [Fact]
    public void IgnoresDraftsPreReleasesAndReleasesWithoutSetup()
    {
        Assert.Null(Updater.ParseRelease(Release(draft: true)));
        Assert.Null(Updater.ParseRelease(Release(prerelease: true)));
        Assert.Null(Updater.ParseRelease(Release(asset: "ONE.zip")));
        Assert.Null(Updater.ParseRelease(Release(tag: "latest")));
        Assert.NotNull(Updater.ParseRelease(Release(asset: "ONE-1.10.0-Setup.exe"))); // other setup name still works
    }

    [Theory]
    [InlineData("v1.10.0", "1.10.0")]
    [InlineData("1.9", "1.9.0")]
    [InlineData("ONE 2.0.1", "2.0.1")]
    public void ParsesVersions(string text, string expected) => Assert.Equal(Version.Parse(expected), Updater.ParseVersion(text));

    [Fact]
    public async Task OffersOnlyNewerVersions()
    {
        var http = new HttpClient(new Handler(_ => Ok(Release(tag: "v1.10.0"))));
        var updater = new Updater("owner/ONE", _dir, http);
        Assert.NotNull(await updater.CheckAsync(new Version(1, 9, 2, 0), default)); // 1.10 > 1.9.2, not string order
        Assert.Null(await updater.CheckAsync(new Version(1, 10, 0, 0), default));
        Assert.Null(await updater.CheckAsync(new Version(1, 11, 0), default));
    }

    [Fact]
    public async Task NoReleaseYetIsNotAnError()
    {
        var handler = new Handler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        var updater = new Updater("owner/ONE", _dir, new HttpClient(handler));
        Assert.Null(await updater.CheckAsync(new Version(1, 0, 0), default));
        Assert.Equal("https://api.github.com/repos/owner/ONE/releases/latest", handler.Requests.Single().RequestUri!.ToString());
        Assert.True(handler.Requests.Single().Headers.Contains("User-Agent")); // GitHub refuses requests without one
    }

    [Fact]
    public async Task ReadsTheNotesOfTheRunningVersion()
    {
        var handler = new Handler(r => r.RequestUri!.AbsolutePath.EndsWith("/tags/v1.10.1")
            ? Ok("""{ "tag_name": "v1.10.1", "body": "  ## Fixed\r\n- Something  " }""")
            : new HttpResponseMessage(HttpStatusCode.NotFound));
        var updater = new Updater("owner/ONE", _dir, new HttpClient(handler));
        Assert.Equal("## Fixed\r\n- Something", await updater.NotesForAsync(new Version(1, 10, 1, 0), default));
        Assert.Equal("https://api.github.com/repos/owner/ONE/releases/tags/v1.10.1", handler.Requests[0].RequestUri!.ToString());
        Assert.Null(await updater.NotesForAsync(new Version(1, 9, 0), default));
    }

    [Fact]
    public async Task DownloadsAndChecksTheSetup()
    {
        var updater = new Updater("owner/ONE", _dir, new HttpClient(new Handler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new ByteArrayContent(Setup) })));
        var info = Updater.ParseRelease(Release(digest: "sha256:" + SetupHash))!;
        var reported = new List<double>();
        var path = await updater.DownloadAsync(info, new SyncProgress(reported.Add), default);
        Assert.Equal(Setup, File.ReadAllBytes(path));
        Assert.EndsWith("ONE-Setup-1.10.0.exe", path);
        Assert.Equal(1, reported.Last());
    }

    [Theory]
    [InlineData("MZ other content!", "checksum")]   // different file, GitHub's hash doesn't match
    [InlineData("<html>login</html>", "not a Windows program")]
    [InlineData("MZ short", "incomplete")]
    public async Task RefusesABadDownloadAndLeavesNothingBehind(string body, string error)
    {
        var bytes = System.Text.Encoding.ASCII.GetBytes(body);
        var updater = new Updater("owner/ONE", _dir, new HttpClient(new Handler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new ByteArrayContent(bytes) })));
        var info = Updater.ParseRelease(Release(digest: "sha256:" + SetupHash, size: error == "incomplete" ? 13 : bytes.Length))!;
        var e = await Assert.ThrowsAsync<InvalidDataException>(() => updater.DownloadAsync(info, null, default));
        Assert.Contains(error, e.Message);
        Assert.Empty(Directory.GetFiles(_dir));
    }

    [Fact]
    public async Task ADownloadThatStandsStillEndsWithAnError()
    {
        var updater = new Updater("owner/ONE", _dir, new HttpClient(new Handler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StreamContent(new StalledStream()) }))) { StallTimeout = TimeSpan.FromMilliseconds(100) };
        var info = Updater.ParseRelease(Release(digest: "sha256:" + SetupHash))!;
        var e = await Assert.ThrowsAsync<IOException>(() => updater.DownloadAsync(info, null, default)).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Contains("stopped", e.Message);
        Assert.Empty(Directory.GetFiles(_dir));
    }

    /// <summary>A connection that stays open but never sends anything.</summary>
    private sealed class StalledStream : MemoryStream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            await Task.Delay(Timeout.Infinite, token);
            return 0;
        }
    }

    private sealed class SyncProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }
}
