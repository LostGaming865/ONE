namespace One.Core.Services;

/// <summary>Downloads an installer straight from the publisher into the user's Downloads folder.</summary>
public sealed class Downloader
{
    /// <summary>The same browser-like name the link finder uses, so download servers treat both alike.</summary>
    public const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36 ONE";

    private static readonly HttpClient SharedHttp = CreateClient();

    private static HttpClient CreateClient()
    {
        // No overall limit: big installers on slow lines may take long. The idle timeout catches stalls instead.
        var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        return http;
    }

    private readonly string _folder;
    private readonly HttpClient _http;

    /// <param name="folder">Where files go; by default the Downloads folder in the user's profile.</param>
    /// <param name="http">For tests.</param>
    public Downloader(string? folder = null, HttpClient? http = null)
    {
        _folder = string.IsNullOrWhiteSpace(folder) ? DefaultFolder : folder;
        _http = http ?? SharedHttp;
    }

    public static string DefaultFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

    public string Folder => _folder;

    /// <summary>A download that gets no data for this long is given up.</summary>
    public TimeSpan IdleTimeout { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Downloads the file, checks that it really is an installer or archive (not a login or error
    /// page) and gives it the matching file extension.
    /// </summary>
    /// <returns>The path of the downloaded file.</returns>
    /// <exception cref="InvalidDataException">The server sent something that is no installer.</exception>
    /// <exception cref="TimeoutException">The download stalled.</exception>
    public async Task<string> DownloadAsync(string url, IProgress<double>? progress, CancellationToken token)
    {
        var uri = new Uri(url);
        if (uri.Scheme != Uri.UriSchemeHttps) throw new InvalidOperationException("Only HTTPS downloads are allowed.");

        using var idle = CancellationTokenSource.CreateLinkedTokenSource(token);
        idle.CancelAfter(IdleTimeout);
        try
        {
            using var response = await _http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, idle.Token);
            response.EnsureSuccessStatusCode();

            var name = FileNameFor(response, uri);
            Directory.CreateDirectory(_folder);
            // Written under a temporary name first, so a broken download never looks like a finished one.
            var part = Path.Combine(_folder, $"{name}.{Guid.NewGuid().ToString("N")[..6]}.part");
            try
            {
                var total = response.Content.Headers.ContentLength;
                var head = new byte[8];
                var headLength = 0;
                await using (var input = await response.Content.ReadAsStreamAsync(idle.Token))
                await using (var output = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
                {
                    var buffer = new byte[81920];
                    long done = 0;
                    int read;
                    while ((read = await input.ReadAsync(buffer, idle.Token)) > 0)
                    {
                        idle.CancelAfter(IdleTimeout);
                        if (headLength < head.Length)
                        {
                            var n = Math.Min(read, head.Length - headLength);
                            Array.Copy(buffer, 0, head, headLength, n);
                            headLength += n;
                        }
                        await output.WriteAsync(buffer.AsMemory(0, read), idle.Token);
                        done += read;
                        if (total > 0) progress?.Report((double)done / total.Value);
                    }
                }

                var ext = InstallerResolver.ExtensionFor(head.AsSpan(0, headLength))
                          ?? throw new InvalidDataException("the file is not an installer");
                return MoveIntoPlace(part, Path.Combine(_folder, WithExtension(name, ext)));
            }
            catch
            {
                TryDelete(part);
                throw;
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException($"the download stalled (no data for {IdleTimeout.TotalSeconds:0} seconds)");
        }
    }

    /// <summary>The server's file name, else the last part of the (redirected) address.</summary>
    internal static string FileNameFor(HttpResponseMessage response, Uri requested)
    {
        var name = response.Content.Headers.ContentDisposition?.FileNameStar
                   ?? response.Content.Headers.ContentDisposition?.FileName
                   ?? Path.GetFileName(Uri.UnescapeDataString((response.RequestMessage?.RequestUri ?? requested).AbsolutePath));
        return SafeFileName(name);
    }

    private static readonly HashSet<char> InvalidChars =
        Path.GetInvalidFileNameChars().Concat(new[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' }).ToHashSet();

    /// <summary>Without folders and characters Windows does not allow; "installer" when nothing is left.</summary>
    internal static string SafeFileName(string? name)
    {
        var clean = new string((name ?? "").Where(c => !InvalidChars.Contains(c) && !char.IsControl(c)).ToArray())
            .Trim().TrimEnd('.');
        if (clean.Trim('.').Trim().Length == 0) return "installer";
        if (clean.Length > MaxNameLength)
        {
            // Keep the end with the extension, shorten the rest.
            var ext = Path.GetExtension(clean);
            if (ext.Length > 16) ext = "";
            clean = clean[..(MaxNameLength - ext.Length)].TrimEnd() + ext;
        }
        return clean;
    }

    private const int MaxNameLength = 120;

    /// <summary>File extensions that fit the bytes of each kind of installer.</summary>
    private static readonly Dictionary<string, string[]> FittingExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        [".exe"] = new[] { ".exe" },
        [".msi"] = new[] { ".msi", ".msp" },
        [".zip"] = new[] { ".zip", ".msix", ".msixbundle", ".appx", ".appxbundle" },
        [".rar"] = new[] { ".rar" },
    };

    /// <summary>
    /// Keeps a fitting extension; otherwise adds the right one, so "download" becomes "download.exe"
    /// and "companion.73724" becomes "companion.73724.zip" (nothing of the name is cut off).
    /// </summary>
    internal static string WithExtension(string name, string ext)
    {
        var fitting = FittingExtensions.TryGetValue(ext, out var list) ? list : new[] { ext };
        return fitting.Any(e => name.EndsWith(e, StringComparison.OrdinalIgnoreCase)) ? name : name + ext;
    }

    /// <summary>
    /// Replaces an older copy of the same file. When that copy is in use (e.g. its installer is
    /// still open), the new one gets a number instead: "Setup (2).exe".
    /// </summary>
    internal static string MoveIntoPlace(string part, string target)
    {
        var dir = Path.GetDirectoryName(target)!;
        var stem = Path.GetFileNameWithoutExtension(target);
        var ext = Path.GetExtension(target);
        for (var i = 1; ; i++)
        {
            var candidate = i == 1 ? target : Path.Combine(dir, $"{stem} ({i}){ext}");
            try
            {
                File.Move(part, candidate, overwrite: true);
                return candidate;
            }
            catch (Exception e) when (i < 50 && e is IOException or UnauthorizedAccessException)
            {
                // the old copy is locked: try the next name
            }
        }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch { /* a leftover .part file is harmless */ }
    }
}
