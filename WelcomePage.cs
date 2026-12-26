using System.Text.Json;
using System.Text.RegularExpressions;

namespace WindBrowser;

/// <summary>
/// Ekran powitalny „Welcome to Breezy Browser” (welcome.html): pokazuje się przy pierwszym uruchomieniu,
/// a później można go otworzyć z Ustawień. Każdy wybór trafia od razu do prawdziwych ustawień programu.
/// </summary>
internal static class WelcomePage
{
    /// <summary>Czcionka napisu tytułowego (Outfit) jest wkompilowana w start.html – bierzemy ją stamtąd, bez drugiej kopii.</summary>
    private static string BrandFont()
    {
        var match = Regex.Match(Embedded.Text("start.html", ""), "@font-face\\{font-family:\"Outfit\".*?\\}", RegexOptions.Singleline);
        return match.Success ? match.Value : "";
    }

    public static string StateJson(AppSettings s, Theme theme)
    {
        var state = new Dictionary<string, object?>
        {
            // tło jest zawsze autorską tapetą Breezy; jasne albo ciemne zależnie od wybranego motywu
            ["look"] = StartPage.Look(s, theme, "breezy"),
            ["Theme"] = Theme.ByName(s.Theme).Name,
            ["systemDark"] = Theme.SystemDark,
            ["KeepCookies"] = s.KeepCookies,
            ["BlockAds"] = s.BlockAds,
            ["Tracking"] = s.Tracking,
            ["SearchSuggestions"] = s.SearchSuggestions,
            ["SearchEngine"] = s.SearchEngine,
            ["StartupMode"] = s.StartupMode,
            ["ShowBookmarksBar"] = s.ShowBookmarksBar,
            ["engines"] = AppSettings.Engines.Keys,
        };
        return JsonSerializer.Serialize(state);
    }

    public static string Build(AppSettings settings, Theme theme) =>
        StartPage.Compose(Embedded.Text("welcome.html", "Welcome to Breezy Browser"), StartPage.Look(settings, theme, "breezy"))
            .Replace("%%BRANDFONT%%", BrandFont())
            .Replace("%%STATE%%", StateJson(settings, theme));
}
