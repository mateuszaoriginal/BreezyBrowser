using System.Text.Json.Serialization;

namespace WindBrowser;

/// <summary>Ustawienia bieżącego profilu (settings.json).</summary>
internal sealed class AppSettings
{
    /// <summary>Specjalna wartość oznaczająca wbudowaną stronę startową Wind.</summary>
    public const string StartPageToken = "wind://start";

    public string Theme { get; set; } = "Wietrzny";
    public string SearchEngine { get; set; } = "Google";
    public string HomePage { get; set; } = StartPageToken;
    public bool ShowClock { get; set; } = true;
    public bool Use24HourClock { get; set; } = true;
    public bool ShowBookmarksBar { get; set; } = true;
    public bool BlockAds { get; set; } = true;
    public string City { get; set; } = "Warszawa";
    public string TranslateTo { get; set; } = "pl";
    public string DownloadFolder { get; set; } = "";

    public static readonly Dictionary<string, string> Engines = new()
    {
        ["Google"] = "https://www.google.com/search?q=",
        ["Bing"] = "https://www.bing.com/search?q=",
        ["DuckDuckGo"] = "https://duckduckgo.com/?q=",
        ["Brave"] = "https://search.brave.com/search?q=",
    };

    [JsonIgnore]
    public string SearchUrlBase =>
        Engines.TryGetValue(SearchEngine, out var url) ? url : Engines["Google"];

    [JsonIgnore]
    public string EffectiveDownloadFolder =>
        !string.IsNullOrWhiteSpace(DownloadFolder)
            ? DownloadFolder
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

    private static string FilePath => Path.Combine(Profiles.Dir, "settings.json");

    public static AppSettings Load() => Json.Read<AppSettings>(FilePath);

    public void Save() => Json.Write(FilePath, this);
}
