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

    /// <summary>Tło strony Ustawień: ta sama tapeta, co na stronie startowej danego motywu.</summary>
    private static string WallGradient(string wall, bool dark) => wall switch
    {
        "breezy" when dark => "linear-gradient(168deg,#45676c 0%,#33535a 34%,#27434a 68%,#1e353c 100%)",
        "breezy" => "linear-gradient(168deg,#f1f8f8 0%,#dfedee 36%,#cbdfe1 70%,#bbd3d6 100%)",
        "niebo" => "linear-gradient(172deg,#8fd0f5 0%,#cfeaff 52%,#f4faff 100%)",
        "jasny" => "linear-gradient(172deg,#f9fbfd 0%,#eef2f7 55%,#e4eaf2 100%)",
        "szklo" => "linear-gradient(155deg,#0f3350 0%,#12597a 48%,#0f766e 100%)",
        "grafit" => "linear-gradient(172deg,#0f1114 0%,#181b20 45%,#1f2329 100%)",
        "poranek" => "linear-gradient(172deg,#bfe3fb 0%,#e6f4ff 48%,#ffffff 100%)",
        _ => "linear-gradient(172deg,#22bdb6 0%,#12939e 38%,#0c6e8a 72%,#0a5c7c 100%)",
    };

    /// <summary>
    /// Kolory strony ustawień wyliczone z aktualnego motywu (zmienne CSS): szare, półprzezroczyste „szkło” na tapecie motywu.
    /// Półprzezroczyste kolory są najpierw nakładane na tło, a tekst jest sprawdzany pod kątem kontrastu (min. 4,5),
    /// dzięki czemu biały tekst nigdy nie wyląduje na jasnym panelu (to był błąd motywu Szkło).
    /// </summary>
    public static Dictionary<string, string> Palette(Theme theme, Color accent)
    {
        var dark = theme.Dark;
        var behind = theme.Behind;
        var bar = theme.Flat(theme.ChromeSolid);

        var panelTop = dark ? Color.FromArgb(160, bar) : Color.FromArgb(170, theme.Menu);
        var panel2Top = dark ? Color.FromArgb(150, theme.Flat(theme.TabActive)) : Color.FromArgb(205, Color.White);
        var panel = Theme.Over(panelTop, behind);
        var panel2 = Theme.Over(panel2Top, panel);

        // tekst: kolor motywu, a gdy kontrast jest za mały – biały albo prawie czarny (co czytelniejsze)
        var text = theme.Flat(theme.Text);
        if (Theme.Contrast(text, panel) < 4.5 || Theme.Contrast(text, panel2) < 4.5)
        {
            var near = Color.FromArgb(255, 11, 22, 32);
            text = Theme.Contrast(Color.White, panel) >= Theme.Contrast(near, panel) ? Color.White : near;
        }
        var dim = theme.Flat(theme.TextDim);
        for (var i = 0; i < 4 && Theme.Contrast(dim, panel) < 3.8; i++) dim = Mix(dim, text, 0.4);

        return new Dictionary<string, string>
        {
            ["--bg"] = Hex(behind),
            ["--wall"] = WallGradient(theme.Wallpaper, theme.Dark),
            ["--panel"] = Rgba(panelTop, panelTop.A / 255.0),
            ["--panel2"] = Rgba(panel2Top, panel2Top.A / 255.0),
            ["--solid"] = Hex(panel),
            ["--line"] = Rgba(text, 0.16),
            ["--hb"] = Rgba(theme.HoverBorder, 0.75),
            ["--text"] = Hex(text),
            ["--dim"] = Hex(dim),
            ["--accent"] = Hex(accent),
            ["--on"] = OnAccent(accent),
            ["--hover"] = Rgba(text, 0.08),
            ["--swoff"] = Rgba(text, 0.26),
            ["--thumb"] = Rgba(text, 0.26),
            ["--accent-soft"] = Rgba(accent, 0.20),
            ["--ring"] = Rgba(accent, 0.30),
            ["--btnhover"] = Rgba(text, 0.14),
            ["--glow1"] = Rgba(accent, 0.16),
            ["--glow2"] = Rgba(accent, 0.08),
            ["--danger"] = Theme.Contrast(Color.FromArgb(255, 255, 107, 107), panel) >= 3.5 ? "#ff6b6b" : "#c92a2a",
            ["--shadow"] = dark ? "0 10px 30px rgba(0,0,0,.22)" : "0 10px 30px rgba(20,50,90,.12)",
            ["scheme"] = dark ? "dark" : "light",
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
            ["TabShape"] = s.TabShape,
            ["TabTopGap"] = s.TabTopGap,
            ["Animations"] = s.Animations,
            ["ShowTiles"] = s.ShowTiles,
            ["StartupMode"] = s.StartupMode,
            ["StartupPage"] = s.StartupPage,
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
            ["dark"] = theme.Dark,
            ["KeepCookies"] = s.KeepCookies,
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
            .Replace("%%FONTFACE%%", UiFonts.CssFontFace())
            .Replace("%%ROOTCSS%%", $":root{{{vars}color-scheme:{scheme}}}")
            .Replace("%%STATE%%", StateJson(settings, theme, update))
            .Replace("%%TOKEN%%", PageToken.Value)
            .Replace("%%NAME%%", AppInfo.Name)
            .Replace("%%VERSION%%", AppInfo.Version);
    }
}
