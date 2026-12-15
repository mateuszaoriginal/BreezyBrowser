using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace WindBrowser;

/// <summary>
/// Strona ustawień (settings.html) otwierana w karcie. Program wstawia do niej bieżący stan ustawień,
/// a strona odsyła zmiany (z tokenem PageToken); MainForm je sprawdza, zapisuje i stosuje od razu.
/// </summary>
internal static class SettingsPage
{
    public sealed record Language(string Code, string Name);

    public static readonly Language[] Languages =
    {
        new("pl", "polski"), new("en", "angielski"), new("de", "niemiecki"), new("es", "hiszpański"),
        new("fr", "francuski"), new("it", "włoski"), new("uk", "ukraiński"), new("cs", "czeski"), new("ru", "rosyjski"),
    };

    private static string? _template;

    private const string MissingTemplate =
        "<!doctype html><meta charset=\"utf-8\"><title>Ustawienia</title>" +
        "<body style=\"font-family:Segoe UI;padding:40px;background:#07101f;color:#e8eefa\">Brak pliku settings.html w programie.</body>";

    private static string LoadTemplate()
    {
        if (_template != null) return _template;
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("settings.html");
            if (stream != null)
            {
                using var reader = new StreamReader(stream, Encoding.UTF8);
                return _template = reader.ReadToEnd();
            }
        }
        catch
        {
            // poniżej awaryjna strona
        }
        return _template = MissingTemplate;
    }

    private static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    private static string OnAccent(Color c)
    {
        var l = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
        return l > 0.6 ? "#0b1a24" : "#ffffff";
    }

    private static Color Mix(Color a, Color b, double t) =>
        Color.FromArgb(255, (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    private static string Rgba(Color c, double alpha) =>
        $"rgba({c.R},{c.G},{c.B},{alpha.ToString("0.##", CultureInfo.InvariantCulture)})";

    /// <summary>Kolory strony ustawień wyliczone z aktualnego motywu (zmienne CSS).</summary>
    public static Dictionary<string, string> Palette(Theme theme, Color accent)
    {
        var panel = Mix(theme.ChromeSolid, theme.TabActive, theme.Dark ? 0.55 : 0.0);
        var panel2 = Mix(theme.ChromeSolid, theme.TabActive, theme.Dark ? 0.95 : 0.5);
        if (!theme.Dark)
        {
            panel = theme.Menu;
            panel2 = Mix(theme.Menu, theme.ChromeSolid, 0.55);
        }
        var text = theme.Text;
        return new Dictionary<string, string>
        {
            ["--bg"] = Hex(theme.Dark ? theme.ChromeSolid : theme.PageBack),
            ["--panel"] = Hex(panel),
            ["--panel2"] = Hex(panel2),
            ["--line"] = Rgba(text, 0.15),
            ["--text"] = Hex(text),
            ["--dim"] = Hex(theme.TextDim),
            ["--accent"] = Hex(accent),
            ["--on"] = OnAccent(accent),
            ["--hover"] = Rgba(text, 0.07),
            ["--swoff"] = Rgba(text, 0.22),
            ["--thumb"] = Rgba(text, 0.24),
            ["--accent-soft"] = Rgba(accent, 0.18),
            ["--ring"] = Rgba(accent, 0.28),
            ["--btnhover"] = Hex(Mix(panel2, text, 0.10)),
            ["--glow1"] = Rgba(accent, 0.16),
            ["--glow2"] = Rgba(accent, 0.08),
            ["--danger"] = theme.Dark ? "#ff6b6b" : "#c92a2a",
            ["--shadow"] = theme.Dark ? "0 10px 30px rgba(0,0,0,.20)" : "0 10px 30px rgba(20,50,90,.12)",
            ["scheme"] = theme.Dark ? "dark" : "light",
        };
    }

    private static Color EffectiveAccent(AppSettings s, Theme theme) =>
        AppSettings.TryParseHex(s.AccentColor, out var custom) ? custom : theme.Accent;

    /// <summary>Stan wszystkich ustawień dla strony (te same nazwy co w AppSettings).</summary>
    public static string StateJson(AppSettings s, Theme theme, UpdateFlow? update = null,
        string? errorKey = null, string? errorMessage = null)
    {
        var engines = AppSettings.Engines.Keys.ToList();
        engines.Add(AppSettings.CustomEngineName);

        var state = new Dictionary<string, object?>
        {
            ["Theme"] = Theme.ByName(s.Theme).Name,
            ["Wallpaper"] = s.Wallpaper,
            ["AnimatedBackground"] = s.AnimatedBackground,
            ["AccentColor"] = s.AccentColor,
            ["CornerRadius"] = s.CornerRadius,
            ["ShowSearchOnStart"] = s.ShowSearchOnStart,
            ["HomePage"] = s.HomePage == AppSettings.StartPageToken ? "" : s.HomePage,
            ["City"] = s.City,
            ["Use24HourClock"] = s.Use24HourClock,
            ["SearchEngine"] = s.SearchEngine,
            ["CustomSearchUrl"] = s.CustomSearchUrl,
            ["ShowBookmarksBar"] = s.ShowBookmarksBar,
            ["ProfileButtonSide"] = s.ProfileButtonSide,
            ["BlockAds"] = s.BlockAds,
            ["TranslateTo"] = s.TranslateTo,
            ["DownloadFolder"] = s.DownloadFolder,
            ["defaultDownloads"] = s.EffectiveDownloadFolder,
            ["engines"] = engines,
            ["customEngine"] = AppSettings.CustomEngineName,
            ["languages"] = Languages.Select(l => new { code = l.Code, name = l.Name }),
            ["themes"] = Theme.All.Select(t => new
            {
                name = t.Name,
                bar = Hex(t.ChromeSolid),
                page = Hex(t.TabActive.A == 255 ? t.TabActive : t.PageBack),
                accent = Hex(t.Accent),
            }),
            ["themeAccent"] = Hex(theme.Accent),
            ["themeWallpaper"] = theme.Wallpaper,
            ["palette"] = Palette(theme, EffectiveAccent(s, theme)),
            ["update"] = new
            {
                state = (update?.State ?? UpdateState.Idle).ToString(),
                text = update?.Text ?? "",
                progress = update?.Progress ?? 0,
                canInstall = update?.Info is { AssetUrl.Length: > 0 } && Updater.IsInstalled,
            },
            ["onAccent"] = OnAccent(AppSettings.TryParseHex(s.AccentColor, out var custom) ? custom : theme.Accent),
            ["hasPhoto"] = StartPage.WallpaperFile() != null,
            ["profile"] = Profiles.Current,
            ["dataPath"] = Profiles.Root,
        };
        if (errorKey != null) state["error"] = new { k = errorKey, msg = errorMessage ?? "" };
        return JsonSerializer.Serialize(state);
    }

    public static string Build(AppSettings settings, Theme theme, UpdateFlow? update = null)
    {
        var vars = string.Concat(Palette(theme, EffectiveAccent(settings, theme))
            .Where(kv => kv.Key != "scheme").Select(kv => $"{kv.Key}:{kv.Value};"));
        var scheme = theme.Dark ? "dark" : "light";
        return LoadTemplate()
            .Replace("%%ROOTCSS%%", $":root{{{vars}color-scheme:{scheme}}}")
            .Replace("%%STATE%%", StateJson(settings, theme, update))
            .Replace("%%TOKEN%%", PageToken.Value)
            .Replace("%%NAME%%", AppInfo.Name)
            .Replace("%%VERSION%%", AppInfo.Version);
    }
}
