using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

namespace One.Core.Services;

/// <summary>A newer ONE, as published on GitHub Releases.</summary>
public sealed record UpdateInfo(
    Version Version,
    string Tag,
    string DownloadUrl,
    long Size,
    string? Sha256,
    string Notes,
    string PageUrl,
    DateTimeOffset? Published);

/// <summary>
/// Finds and downloads new versions of ONE. Each version is a GitHub release (tag "v1.10.0")
/// with ONE-Setup.exe attached; the setup updates ONE in place.
/// </summary>
public sealed class Updater
{
    public const string AssetName = "ONE-Setup.exe";

    private readonly HttpClient _http;
    private readonly string _latestUrl;
    private readonly string _repo;
    private readonly string _folder;

    /// <param name="repo">"owner/name" of the public GitHub repository with the releases.</param>
    public Updater(string repo, string? folder = null, HttpClient? http = null)
    {
        _repo = repo;
        _latestUrl = $"https://api.github.com/repos/{repo}/releases/latest";
        _folder = folder ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ONE", "updates");
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
    }

    /// <summary>The newest release if it is newer than <paramref name="current"/>, else null.</summary>
    public async Task<UpdateInfo?> CheckAsync(Version current, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, _latestUrl);
        request.Headers.TryAddWithoutValidation("User-Agent", "ONE-Updater");
        request.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
        using var response = await _http.SendAsync(request, token).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound) return null; // no release published yet
        response.EnsureSuccessStatusCode();
        var info = ParseRelease(await response.Content.ReadAsStringAsync(token).ConfigureAwait(false));
        return info != null && info.Version > Normalize(current) ? info : null;
    }

    /// <summary>The release notes of one version (tag "v1.10.1"), e.g. to show what an update brought. Null if there is no such release.</summary>
    public async Task<string?> NotesForAsync(Version version, CancellationToken token)
    {
        var url = $"https://api.github.com/repos/{_repo}/releases/tags/v{Normalize(version).ToString(3)}";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("User-Agent", "ONE-Updater");
        request.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
        using var response = await _http.SendAsync(request, token).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token).ConfigureAwait(false));
        return (Str(doc.RootElement, "body") ?? "").Trim();
    }

    /// <summary>
    /// Downloads the setup into ONE's update folder and checks it (size, Windows program, and
    /// GitHub's SHA-256 checksum when the release has one). Returns the path of the checked file.
    /// </summary>
    public async Task<string> DownloadAsync(UpdateInfo update, IProgress<double>? progress, CancellationToken token)
    {
        Directory.CreateDirectory(_folder);
        foreach (var old in Directory.EnumerateFiles(_folder, "ONE-Setup-*"))
            try { File.Delete(old); } catch (IOException) { } catch (UnauthorizedAccessException) { }

        var target = Path.Combine(_folder, $"ONE-Setup-{update.Version.ToString(3)}.exe");
        var part = target + ".part";
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, update.DownloadUrl);
            request.Headers.TryAddWithoutValidation("User-Agent", "ONE-Updater");
            request.Headers.TryAddWithoutValidation("Accept", "application/octet-stream");
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength ?? update.Size;

            using var sha = SHA256.Create();
            await using (var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false))
            await using (var output = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[81920];
                long done = 0;
                while (true)
                {
                    var read = await ReadOrTimeOutAsync(input, buffer, token).ConfigureAwait(false);
                    if (read == 0) break;
                    await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                    sha.TransformBlock(buffer, 0, read, null, 0);
                    done += read;
                    if (total > 0) progress?.Report(Math.Min(1, done / (double)total));
                }
                sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            }

            var length = new FileInfo(part).Length;
            if (update.Size > 0 && length != update.Size)
                throw new InvalidDataException($"The download is incomplete ({length} of {update.Size} bytes).");
            if (!StartsWithMz(part))
                throw new InvalidDataException("The download is not a Windows program.");
            var hash = Convert.ToHexString(sha.Hash!).ToLowerInvariant();
            if (update.Sha256 != null && !hash.Equals(update.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The download does not match GitHub's checksum.");

            File.Move(part, target, overwrite: true);
            return target;
        }
        catch
        {
            try { File.Delete(part); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            throw;
        }
    }

    /// <summary>How long a download may stand still. HttpClient's own timeout only covers the start of the answer.</summary>
    public TimeSpan StallTimeout { get; init; } = TimeSpan.FromSeconds(60);

    private async Task<int> ReadOrTimeOutAsync(Stream input, byte[] buffer, CancellationToken token)
    {
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(token);
        stall.CancelAfter(StallTimeout);
        try
        {
            return await input.ReadAsync(buffer, stall.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new IOException("The download stopped. Please try again.");
        }
    }

    /// <summary>Reads GitHub's "latest release" answer. Null for drafts, pre-releases and releases without a setup.</summary>
    public static UpdateInfo? ParseRelease(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (Bool(root, "draft") || Bool(root, "prerelease")) return null;
        var tag = Str(root, "tag_name") ?? "";
        if (ParseVersion(tag) is not { } version) return null;
        if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;

        JsonElement? asset = null;
        foreach (var a in assets.EnumerateArray())
        {
            var name = Str(a, "name") ?? "";
            if (name.Equals(AssetName, StringComparison.OrdinalIgnoreCase)) { asset = a; break; }
            if (asset == null && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                && name.Contains("setup", StringComparison.OrdinalIgnoreCase)) asset = a;
        }
        if (asset is not { } chosen) return null;
        var url = Str(chosen, "browser_download_url");
        if (url == null || !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return null;

        string? sha = null;
        if (Str(chosen, "digest") is { } digest && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
            sha = digest["sha256:".Length..].Trim().ToLowerInvariant();

        DateTimeOffset? published = DateTimeOffset.TryParse(Str(root, "published_at"), System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal, out var p) ? p : null;
        var size = chosen.TryGetProperty("size", out var s) && s.TryGetInt64(out var n) ? n : 0;
        return new UpdateInfo(version, tag, url, size, sha, (Str(root, "body") ?? "").Trim(),
            Str(root, "html_url") ?? "", published);
    }

    /// <summary>"v1.10.0", "1.10", "ONE 1.10.0" → 1.10.0. Null if there is no version in it.</summary>
    public static Version? ParseVersion(string text)
    {
        var m = System.Text.RegularExpressions.Regex.Match(text ?? "", @"(\d+)\.(\d+)(?:\.(\d+))?");
        if (!m.Success) return null;
        return new Version(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value),
            m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0);
    }

    /// <summary>1.9.2.0 → 1.9.2, so assembly versions compare like tags.</summary>
    public static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

    private static bool StartsWithMz(string path)
    {
        using var f = File.OpenRead(path);
        return f.ReadByte() == 'M' && f.ReadByte() == 'Z';
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool Bool(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
}
