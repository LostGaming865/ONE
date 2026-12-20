using System.Drawing.Imaging;

namespace One;

/// <summary>The real Windows icon of an .exe as a PNG data URL for the web UI (cached).</summary>
public static class IconCache
{
    private static readonly Dictionary<string, string?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static string? DataUrl(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        lock (Cache)
        {
            if (Cache.TryGetValue(path, out var cached)) return cached;
        }
        string? result = null;
        try
        {
            var file = IconSourceFor(path);
            if (file != null)
            {
                using var icon = System.Drawing.Icon.ExtractAssociatedIcon(file);
                if (icon != null)
                {
                    using var bmp = icon.ToBitmap();
                    using var ms = new MemoryStream();
                    bmp.Save(ms, ImageFormat.Png);
                    result = "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
                }
            }
        }
        catch
        {
            result = null;
        }
        lock (Cache) Cache[path] = result;
        return result;
    }

    /// <summary>
    /// Squirrel apps are started through Update.exe, whose icon is generic.
    /// Use the real app exe in the newest app-x.y.z folder instead.
    /// </summary>
    private static string? IconSourceFor(string path)
    {
        if (!File.Exists(path)) return null;
        if (!Path.GetFileName(path).Equals("Update.exe", StringComparison.OrdinalIgnoreCase)) return path;
        var root = Path.GetDirectoryName(path)!;
        var appDir = Directory.EnumerateDirectories(root, "app-*").OrderByDescending(d => d).FirstOrDefault();
        var exe = appDir == null ? null : Directory.EnumerateFiles(appDir, "*.exe").FirstOrDefault(f =>
            !Path.GetFileName(f).StartsWith("squirrel", StringComparison.OrdinalIgnoreCase));
        return exe ?? path;
    }
}
