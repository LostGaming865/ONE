using System.Text.Json;
using System.Text.Json.Serialization;

namespace One.Core.Models;

/// <summary>A racing sim that ONE knows how to find and watch.</summary>
public sealed class SimDefinition
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Steam app id, if the sim is sold on Steam.</summary>
    public int? SteamAppId { get; set; }
    /// <summary>Process names (without .exe) that mean "the sim is running".</summary>
    public List<string> ProcessNames { get; set; } = new();
    /// <summary>Typical install paths outside Steam. Environment variables are expanded.</summary>
    public List<string> KnownPaths { get; set; } = new();
    /// <summary>Parts of the "Apps &amp; Features" display name that identify the sim.</summary>
    public List<string> UninstallNames { get; set; } = new();
    /// <summary>Official website; its icon is used as the sim's logo.</summary>
    public string? Website { get; set; }
    /// <summary>What to start to play, when it is not the sim's own exe (e.g. the iRacing UI). Environment variables are expanded.</summary>
    public string? LaunchPath { get; set; }
    /// <summary>Website to take the logo from, when it differs from <see cref="Website"/>.</summary>
    public string? IconSite { get; set; }
    /// <summary>Direct link to a logo image, when the website's icon is not right.</summary>
    public string? IconUrl { get; set; }
}

public enum CatalogKind
{
    App,
    Web,
    Mod,
}

/// <summary>A sim racing companion app, website or mod from the built-in catalog.</summary>
public sealed class CatalogApp
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public string Description { get; set; } = "";
    public CatalogKind Kind { get; set; } = CatalogKind.App;
    /// <summary>Official website or download page. Empty means "search the web for it".</summary>
    public string? Website { get; set; }
    /// <summary>Optional direct installer link from the publisher.</summary>
    public string? InstallerUrl { get; set; }
    /// <summary>GitHub "owner/repo" whose newest release holds the installer.</summary>
    public string? GithubRepo { get; set; }
    /// <summary>Page with the installer link, when it is not the website's home page.</summary>
    public string? DownloadPage { get; set; }
    /// <summary>Optional regex the installer link must match (e.g. to pick the right file of a release).</summary>
    public string? AssetPattern { get; set; }

    /// <summary>True when ONE can try to download an installer for this app.</summary>
    [JsonIgnore]
    public bool CanDownload => Kind != CatalogKind.Web &&
        (!string.IsNullOrWhiteSpace(InstallerUrl) || !string.IsNullOrWhiteSpace(GithubRepo) ||
         !string.IsNullOrWhiteSpace(DownloadPage) || !string.IsNullOrWhiteSpace(Website));
    public List<string> UninstallNames { get; set; } = new();
    public List<string> ExeNames { get; set; } = new();

    /// <summary>Brand shown in "Recommended", e.g. "Fanatec".</summary>
    public string? HardwareBrand { get; set; }

    /// <summary>
    /// USB ids of the brand's wheel bases and pedals: "0EB7" (whole vendor) or "0483:0522"
    /// (one product, for vendor ids other makers share). A connected match puts the app on top.
    /// </summary>
    public List<string> UsbIds { get; set; } = new();

    /// <summary>Words in the device's own USB name (e.g. "Heusinkveld"), for brands whose USB ids are not known.</summary>
    public List<string> UsbNames { get; set; } = new();
    public List<string> KnownPaths { get; set; } = new();
    /// <summary>Process names to close when the sim ends, if they differ from the exe that is launched.</summary>
    public List<string> ProcessNames { get; set; } = new();
    /// <summary>Hardware tools usually should keep running, so they default to false.</summary>
    public bool DefaultCloseOnExit { get; set; } = true;
    /// <summary>Website to take the logo from, when it differs from <see cref="Website"/>.</summary>
    public string? IconSite { get; set; }
    /// <summary>Direct link to a logo image, when the website's icon is not right.</summary>
    public string? IconUrl { get; set; }
    /// <summary>Steam app id, if the app is sold on Steam (its Steam icon is a fallback logo).</summary>
    public int? SteamAppId { get; set; }

    [JsonIgnore]
    public string DownloadPageOrSearch => !string.IsNullOrWhiteSpace(DownloadPage) ? DownloadPage!
        : !string.IsNullOrWhiteSpace(Website) ? Website!
        : "https://www.google.com/search?q=" + Uri.EscapeDataString(Name + " sim racing download");
}

public sealed class Catalog
{
    public List<SimDefinition> Sims { get; set; } = new();
    public List<CatalogApp> Apps { get; set; } = new();

    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static Catalog Parse(string json) =>
        JsonSerializer.Deserialize<Catalog>(json, JsonOptions) ?? new Catalog();

    /// <summary>Loads the catalog that ships inside ONE.</summary>
    public static Catalog LoadBuiltIn()
    {
        using var stream = typeof(Catalog).Assembly.GetManifestResourceStream("One.Core.catalog.json")
            ?? throw new InvalidOperationException("Built-in catalog is missing.");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }
}
