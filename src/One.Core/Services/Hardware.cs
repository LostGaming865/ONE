using System.Globalization;
using System.Text.RegularExpressions;
using One.Core.Models;

namespace One.Core.Services;

/// <summary>A USB device by vendor and product id.</summary>
public readonly record struct UsbId(ushort Vendor, ushort Product)
{
    private static readonly Regex InInstanceId =
        new(@"VID_([0-9A-F]{4})&PID_([0-9A-F]{4})", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Reads "USB\VID_0EB7&amp;PID_0020\…" or "HID\VID_…&amp;PID_…&amp;MI_00\…" (Windows device instance ids).</summary>
    public static UsbId? FromInstanceId(string id)
    {
        var m = InInstanceId.Match(id);
        if (!m.Success) return null;
        return new UsbId(ushort.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                         ushort.Parse(m.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
    }

    public override string ToString() => $"{Vendor:X4}:{Product:X4}";
}

/// <summary>Finds the hardware apps (Fanatec, Moza …) that fit the wheel and pedals plugged into this PC.</summary>
public static class HardwareMatcher
{
    /// <returns>App id → reason shown in the Downloads list, e.g. "Fanatec hardware connected".</returns>
    public static Dictionary<string, string> Recommend(IEnumerable<CatalogApp> apps, IEnumerable<UsbId> devices) =>
        Recommend(apps, devices.Select(d => new KeyValuePair<UsbId, string>(d, "")));

    /// <param name="devices">Connected devices with the name they report (empty when unknown).</param>
    public static Dictionary<string, string> Recommend(IEnumerable<CatalogApp> apps, IEnumerable<KeyValuePair<UsbId, string>> devices)
    {
        var connected = devices.ToList();
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var app in apps)
        {
            if (app.UsbIds.Count == 0 && app.UsbNames.Count == 0) continue;
            var match = connected.Any(d =>
                app.UsbIds.Any(pattern => Matches(pattern, d.Key)) ||
                (d.Value.Length > 0 && Detection.Scanner.MatchesAny(d.Value, app.UsbNames)));
            if (match) result[app.Id] = $"{app.HardwareBrand ?? app.Name} hardware connected";
        }
        return result;
    }

    /// <summary>"0EB7" matches every product of the vendor, "0483:0522" only that product.</summary>
    public static bool Matches(string pattern, UsbId device)
    {
        var parts = pattern.Split(':', 2);
        if (!ushort.TryParse(parts[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var vendor) || vendor != device.Vendor)
            return false;
        return parts.Length == 1 ||
               (ushort.TryParse(parts[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var product) && product == device.Product);
    }
}
