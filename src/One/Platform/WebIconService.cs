using System.Net.Http;
using One.Core.Models;
using One.Core.Services;

namespace One.Platform;

/// <summary>
/// Looks up logos for sims and apps on their official websites in the background,
/// once per entry, and keeps them in %LocalAppData%\ONE\icons.
/// </summary>
public sealed class WebIconService
{
    private const int MaxBytes = 2 * 1024 * 1024;
    private static readonly HttpClient Http = CreateClient();

    public WebIconStore Store { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ONE", "icons"));

    /// <summary>A browser-like name: some sites only answer browsers.</summary>
    private const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36 ONE";

    private static HttpClient CreateClient()
    {
        var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = true, MaxAutomaticRedirections = 5 })
        {
            Timeout = TimeSpan.FromSeconds(12),
        };
        // Some sites only answer browsers.
        http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        http.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en,de;q=0.8");
        return http;
    }

    public static async Task<(byte[] Data, Uri FinalUrl)?> FetchAsync(Uri url, CancellationToken token)
    {
        try
        {
            if (url.Scheme != Uri.UriSchemeHttps) return null;
            using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
            if (!response.IsSuccessStatusCode) return null;
            if (response.Content.Headers.ContentLength > MaxBytes) return null;
            await using var stream = await response.Content.ReadAsStreamAsync(token);
            using var ms = new MemoryStream();
            var buffer = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(buffer, token)) > 0)
            {
                ms.Write(buffer, 0, read);
                if (ms.Length > MaxBytes) return null;
            }
            return (ms.ToArray(), response.RequestMessage?.RequestUri ?? url);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return null; // timeout
        }
        catch (HttpRequestException)
        {
            return null;
        }
    }

    /// <summary>Copies the logos that ship inside ONE into the store (they win over web logos).</summary>
    private void SeedBuiltIn(Action<string> log)
    {
        var asm = typeof(WebIconService).Assembly;
        foreach (var name in asm.GetManifestResourceNames().Where(n => n.StartsWith("logos/", StringComparison.Ordinal)))
        {
            try
            {
                using var stream = asm.GetManifestResourceStream(name)!;
                using var ms = new MemoryStream();
                stream.CopyTo(ms);
                var image = ImageSniffer.Sniff(ms.ToArray());
                var id = Path.GetFileNameWithoutExtension(name["logos/".Length..]);
                if (image == null || Store.Read(id)?.Data.SequenceEqual(image.Data) == true) continue;
                Store.Save(id, image);
            }
            catch (Exception e)
            {
                log($"Built-in logo {name} not saved: {e.Message}");
            }
        }
    }

    /// <summary>Finds the logos that are still missing. Calls <paramref name="found"/> after each new one.</summary>
    public async Task FillAsync(Catalog catalog, Action found, Action<string> log, CancellationToken token)
    {
        SeedBuiltIn(log);
        found();
        var sources = catalog.Sims.Select(IconSource.For)
            .Concat(catalog.Apps.Select(IconSource.For))
            .Where(s => !s.IsEmpty && Store.NeedsLookup(s.Id))
            .ToList();
        if (sources.Count == 0) return;

        var finder = new WebIconFinder(FetchAsync);
        var missing = new List<string>();
        int ok = 0;
        using var gate = new SemaphoreSlim(4);
        await Task.WhenAll(sources.Select(async source =>
        {
            await gate.WaitAsync(token);
            try
            {
                var image = await finder.FindAsync(source, token);
                if (image == null)
                {
                    lock (missing) missing.Add(source.Id);
                    return;
                }
                Store.Save(source.Id, image);
                Interlocked.Increment(ref ok);
                found();
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { log($"Logo for {source.Id} not loaded: {e.Message}"); }
            finally { gate.Release(); }
        }));

        // When nothing at all worked, the PC is probably offline: try again next start instead of in a week.
        if (ok == 0)
        {
            log("Logos could not be loaded (no internet connection?).");
            return;
        }
        foreach (var id in missing) Store.SaveMissing(id);
        log(missing.Count == 0 ? $"{ok} logos loaded." : $"{ok} logos loaded, none found for {missing.Count} ({string.Join(", ", missing)}).");
    }

    /// <summary>The address the web UI loads a stored logo from.</summary>
    public string? Url(string? id) => Store.Has(id) ? "https://one.app/logo/" + Uri.EscapeDataString(id!) : null;
}
