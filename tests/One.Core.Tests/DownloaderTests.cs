using System.Net;
using System.Net.Http.Headers;
using One.Core.Services;

namespace One.Core.Tests;

public class DownloaderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "one-dl-" + Guid.NewGuid().ToString("N")[..8]);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private static readonly byte[] Exe = { (byte)'M', (byte)'Z', 0x90, 0, 3, 0, 0, 0, 4, 0 };
    private static readonly byte[] Zip = { (byte)'P', (byte)'K', 3, 4, 20, 0, 0, 0, 8, 0 };

    private sealed class FakeHandler : HttpMessageHandler
    {
        public required Func<HttpRequestMessage, HttpResponseMessage> Answer { get; init; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var r = Answer(request);
            r.RequestMessage ??= request;
            return Task.FromResult(r);
        }
    }

    private Downloader Make(Func<HttpRequestMessage, HttpResponseMessage> answer, TimeSpan? idle = null) =>
        new(_dir, new HttpClient(new FakeHandler { Answer = answer })) { IdleTimeout = idle ?? TimeSpan.FromSeconds(5) };

    private static HttpResponseMessage Ok(byte[] body, string? fileName = null)
    {
        var r = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) };
        if (fileName != null) r.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileName = fileName };
        return r;
    }

    [Fact]
    public async Task SavesUnderTheLinksNameWithProgress()
    {
        var reports = new List<double>();
        var file = await Make(_ => Ok(Exe)).DownloadAsync("https://x.test/files/VrsOneSetup-1.0.14.exe", new SyncProgress(reports.Add), default);
        Assert.Equal(Path.Combine(_dir, "VrsOneSetup-1.0.14.exe"), file);
        Assert.Equal(Exe, File.ReadAllBytes(file));
        Assert.Equal(1.0, reports.Last());
        Assert.Empty(Directory.EnumerateFiles(_dir, "*.part"));
    }

    [Fact]
    public async Task UsesTheServersFileName()
    {
        var file = await Make(_ => Ok(Zip, "\"FanatecAppInstaller.zip\"")).DownloadAsync("https://x.test/download?id=7", null, default);
        Assert.Equal("FanatecAppInstaller.zip", Path.GetFileName(file));
    }

    [Fact]
    public async Task AddsTheMissingOrWrongExtension()
    {
        var a = await Make(_ => Ok(Exe)).DownloadAsync("https://download.gofast.gg/", null, default);
        Assert.Equal("installer.exe", Path.GetFileName(a));
        var b = await Make(_ => Ok(Zip)).DownloadAsync("https://www.overtake.gg/downloads/lmu-results-companion.73724/download", null, default);
        Assert.Equal("download.zip", Path.GetFileName(b));
        var c = await Make(_ => Ok(Zip, "lmu-results-companion.73724")).DownloadAsync("https://x.test/d", null, default);
        Assert.Equal("lmu-results-companion.73724.zip", Path.GetFileName(c));
    }

    [Fact]
    public async Task KeepsFittingExtensionsOfTheSameKind()
    {
        var msix = await Make(_ => Ok(Zip, "App.msix")).DownloadAsync("https://x.test/d", null, default);
        Assert.Equal("App.msix", Path.GetFileName(msix));
    }

    [Fact]
    public async Task RejectsPagesThatAreNoInstaller()
    {
        var html = "<!doctype html><html><body>Please log in</body></html>"u8.ToArray();
        await Assert.ThrowsAsync<InvalidDataException>(() => Make(_ => Ok(html)).DownloadAsync("https://x.test/app.exe", null, default));
        Assert.Empty(Directory.EnumerateFiles(_dir));
    }

    [Fact]
    public async Task ReplacesAnOlderCopy()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "Setup.exe"), "old");
        var file = await Make(_ => Ok(Exe)).DownloadAsync("https://x.test/Setup.exe", null, default);
        Assert.Equal(Path.Combine(_dir, "Setup.exe"), file);
        Assert.Equal(Exe, File.ReadAllBytes(file));
    }

    [Fact]
    public async Task ServerErrorsFailWithoutLeavingFiles()
    {
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            Make(_ => new HttpResponseMessage(HttpStatusCode.Forbidden)).DownloadAsync("https://x.test/a.exe", null, default));
        Assert.False(Directory.Exists(_dir) && Directory.EnumerateFiles(_dir).Any());
    }

    [Fact]
    public async Task OnlyHttps()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => Make(_ => Ok(Exe)).DownloadAsync("http://x.test/a.exe", null, default));
    }

    [Fact]
    public async Task StalledDownloadsTimeOut()
    {
        var d = Make(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new StallingStream(Exe)) },
            idle: TimeSpan.FromMilliseconds(300));
        await Assert.ThrowsAsync<TimeoutException>(() => d.DownloadAsync("https://x.test/a.exe", null, default));
        Assert.Empty(Directory.EnumerateFiles(_dir));
    }

    [Theory]
    [InlineData("Setup.exe", "Setup.exe")]
    [InlineData("\"Setup.exe\"", "Setup.exe")]
    [InlineData("../../evil.exe", "....evil.exe")]
    [InlineData("a\\b/c:d.exe", "abcd.exe")]
    [InlineData("..", "installer")]
    [InlineData("   ", "installer")]
    [InlineData(null, "installer")]
    [InlineData("name.", "name")]
    public void SafeFileNames(string? input, string expected) => Assert.Equal(expected, Downloader.SafeFileName(input));

    [Fact]
    public void VeryLongNamesKeepTheirExtension()
    {
        var name = Downloader.SafeFileName(new string('a', 300) + ".exe");
        Assert.Equal(120, name.Length);
        Assert.EndsWith(".exe", name);
    }

    /// <summary>Reports right away (Progress&lt;T&gt; would post to a thread pool).</summary>
    private sealed class SyncProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }

    /// <summary>Sends a few bytes, then never anything again (like a dead connection).</summary>
    private sealed class StallingStream(byte[] first) : Stream
    {
        private bool _sent;
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            if (!_sent)
            {
                _sent = true;
                first.CopyTo(buffer);
                return first.Length;
            }
            await Task.Delay(Timeout.Infinite, token);
            return 0;
        }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
