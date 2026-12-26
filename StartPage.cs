using System.Reflection;
using System.Text;
using System.Text.Json;

namespace WindBrowser;

/// <summary>Pliki wkompilowane w program (strony HTML i ich wspólne części).</summary>
internal static class Embedded
{
    private static readonly Dictionary<string, string> Cache = new();

    public static string Text(string name, string fallbackTitle)
    {
        if (Cache.TryGetValue(name, out var cached)) return cached;
        var text = "";
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
            if (stream != null)
            {
                using var reader = new StreamReader(stream, Encoding.UTF8);
                text = reader.ReadToEnd();
            }
        }
        catch
        {
            // poniżej awaryjna strona
        }
        if (text.Length == 0)
            text = "<!doctype html><meta charset=\"utf-8\"><title>" + fallbackTitle + "</title>" +
                   "<body style=\"font-family:Segoe UI;padding:40px\">Brak pliku " + name + " w programie.</body>";
        return Cache[name] = text;
    }

    /// <summary>Część pliku sky.html: CSS, BODY albo JS (rozdzielone znacznikami &lt;!--CSS--&gt; itd.).</summary>
    public static string Sky(string part)
    {
        var text = Text("sky.html", "");
        var mark = "<!--" + part + "-->";
        var from = text.IndexOf(mark, StringComparison.Ordinal);
        if (from < 0) return "";
        from += mark.Length;
        var to = text.IndexOf("<!--", from, StringComparison.Ordinal);
        return (to < 0 ? text[from..] : text[from..to]).Trim();
    }
}

/// <summary>
/// Wbudowana strona nowej karty. Wygląd i skrypt leżą w start.html (tło we wspólnym sky.html), a tu powstaje jej stan:
/// tapeta, kolory, wyszukiwarka, kafelki. Późniejsze zmiany program dosyła jako sam stan (bez przeładowania karty).
/// </summary>
internal static class StartPage
{
    /// <summary>Adres wirtualny, pod którym strona widzi własne zdjęcie z folderu Wallpaper.</summary>
    public const string WallpaperHost = "breezy.wallpaper";

    private static readonly string[] PhotoExtensions = { ".jpg", ".jpeg", ".png", ".webp", ".bmp" };

    /// <summary>Plik z własną tapetą (kopia zdjęcia wybranego w Ustawieniach) albo null.</summary>
    public static string? WallpaperFile()
    {
        try
        {
            if (!Directory.Exists(Profiles.WallpaperDir)) return null;
            return Directory.GetFiles(Profiles.WallpaperDir, "wallpaper.*").FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Kopiuje wybrane zdjęcie do folderu profilu (stare zdjęcie jest zastępowane).</summary>
    public static bool ImportWallpaper(string source, out string error)
    {
        error = "";
        try
        {
            var info = new FileInfo(source);
            if (!info.Exists)
            {
                error = "Nie znaleziono pliku.";
                return false;
            }
            var ext = info.Extension.ToLowerInvariant();
            if (!PhotoExtensions.Contains(ext))
            {
                error = "Obsługiwane formaty: JPG, PNG, WEBP i BMP.";
                return false;
            }
            if (info.Length > 30L * 1024 * 1024)
            {
                error = "Plik jest za duży (limit 30 MB).";
                return false;
            }

            Directory.CreateDirectory(Profiles.WallpaperDir);
            foreach (var old in Directory.GetFiles(Profiles.WallpaperDir))
            {
                try { File.Delete(old); } catch { /* zostanie nadpisany */ }
            }
            File.Copy(source, Path.Combine(Profiles.WallpaperDir, "wallpaper" + ext), true);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    // ---------- wygląd ----------

    /// <summary>Kolor tła do czasu narysowania tapety (żeby nie było białego mignięcia).</summary>
    private static string BaseColor(string wall, bool dark) => wall switch
    {
        "breezy" => dark ? "#41606a" : "#c6d8d7",
        "niebo" => "#a9ddff",
        "jasny" => "#eef3fa",
        "szklo" => "#0f6f96",
        "zmierzch" => "#1a1745",
        "las" => "#0a2a1c",
        "grafit" => "#161a21",
        "poranek" => "#e6f4ff",
        _ => "#0a1a22",
    };

    /// <summary>Wygląd strony wbudowanej: tapeta, ton, ruch i zmienne CSS (akcent, zaokrąglenia).</summary>
    internal static Dictionary<string, object> Look(AppSettings settings, Theme theme, string? forceWall = null)
    {
        // „auto” = tapeta dobrana do motywu; wybrana ręcznie tapeta zostaje niezależnie od motywu
        var wall = forceWall ?? (settings.Wallpaper == "auto" ? theme.Wallpaper : settings.Wallpaper);
        var photo = wall == "photo" ? WallpaperFile() : null;
        if (wall == "photo" && photo == null) wall = theme.Wallpaper; // zdjęcie zniknęło – wracamy do tapety motywu
        var tone = wall is "poranek" or "niebo" or "jasny" || (wall == "breezy" && !theme.Dark) ? "light" : "dark";

        // kolor akcentu: własny z Ustawień albo kolor motywu; na tapecie o innym tonie dopasowany, żeby był czytelny
        var custom = AppSettings.TryParseHex(settings.AccentColor, out var picked);
        var accent = custom ? picked : wall == "breezy" ? Theme.BreezyFor(theme.Dark).Accent : theme.Accent;
        if (!custom && wall != "breezy" && tone == "dark" && !theme.Dark) accent = Theme.Mix(accent, Color.White, 0.45);
        if (!custom && wall != "breezy" && tone == "light" && theme.Dark) accent = Theme.Mix(accent, Color.Black, 0.45);

        var (rs, rk, rc) = settings.CornerRadius switch
        {
            "small" => ("14px", "12px", "12px"),
            "medium" => ("22px", "18px", "18px"),
            _ => ("999px", "24px", "26px"),
        };
        var rgb = $"{accent.R},{accent.G},{accent.B}";
        var vars = new Dictionary<string, string>
        {
            ["--accent"] = AppSettings.ToHex(accent),
            ["--btnfg"] = Theme.ReadableOn(accent) == Color.White ? "#ffffff" : "#0c2226",
            ["--ring"] = $"rgba({rgb},.24)",
            ["--accent-soft"] = $"rgba({rgb},.18)",
            ["--rs"] = rs,
            ["--rk"] = rk,
            ["--rc"] = rc,
            ["--photo"] = photo == null ? "none"
                : $"url(\"https://{WallpaperHost}/{Uri.EscapeDataString(Path.GetFileName(photo))}?v={File.GetLastWriteTimeUtc(photo).Ticks}\")",
        };
        return new Dictionary<string, object>
        {
            ["wall"] = wall,
            ["tone"] = tone,
            ["anim"] = settings.AnimatedBackground && AnimClock.Enabled ? "on" : "off",
            ["fx"] = AnimClock.Enabled ? "on" : "off",
            ["base"] = BaseColor(wall, theme.Dark),
            ["vars"] = vars,
        };
    }

    /// <summary>Wstawia do szablonu wspólne części: czcionkę, tło, skrypt, wygląd początkowy i token.</summary>
    internal static string Compose(string template, Dictionary<string, object> look)
    {
        var vars = string.Concat(((Dictionary<string, string>)look["vars"]).Select(v => $"{v.Key}:{v.Value};"));
        var attrs = string.Join(' ', new[] { "wall", "tone", "anim", "fx" }.Select(k => $"data-{k}=\"{look[k]}\""));
        return template
            .Replace("%%SKYCSS%%", Embedded.Sky("CSS"))
            .Replace("%%SKYBODY%%", Embedded.Sky("BODY"))
            .Replace("%%SKYJS%%", Embedded.Sky("JS"))
            .Replace("%%FONTFACE%%", UiFonts.CssFontFace())
            .Replace("%%BASECOLOR%%", (string)look["base"])
            .Replace("%%VARS%%", vars)
            .Replace("%%ATTRS%%", attrs)
            .Replace("%%TOKEN%%", PageToken.Value)
            .Replace("%%NAME%%", AppInfo.Name)
            .Replace("%%VERSION%%", AppInfo.Version);
    }

    /// <summary>Tytuł strony: „Breezy” cienko, reszta grubiej.</summary>
    internal static string TitleHtml()
    {
        var name = AppInfo.Name;
        var space = name.IndexOf(' ');
        return space > 0
            ? System.Net.WebUtility.HtmlEncode(name[..space]) + " <b>" + System.Net.WebUtility.HtmlEncode(name[(space + 1)..]) + "</b>"
            : System.Net.WebUtility.HtmlEncode(name);
    }

    // ---------- pogoda ----------

    private static string _weather = "", _weatherCity = "";
    private static long _weatherAt;

    /// <summary>Zapamiętuje prognozę pobraną przez stronę (tylko w pamięci, na 20 minut).</summary>
    public static void RememberWeather(string city, JsonElement forecast)
    {
        var json = JsonSerializer.Serialize(forecast);   // ponowny zapis: bez znaków, które mogłyby wyjść poza skrypt
        if (json.Length > 4000) return;
        _weather = json;
        _weatherCity = city;
        _weatherAt = Environment.TickCount64;
    }

    private static JsonElement? Weather(string city)
    {
        if (_weather.Length == 0 || _weatherCity != city || Environment.TickCount64 - _weatherAt > 20 * 60_000) return null;
        using var doc = JsonDocument.Parse(_weather);
        return doc.RootElement.Clone();
    }

    // ---------- stan strony ----------

    private static object Link(string title, string url) =>
        new { t = string.IsNullOrWhiteSpace(title) ? IconCache.HostOf(url) : title, u = url, i = IconCache.PageUrl(url) };

    public static string StateJson(AppSettings settings, TileStore tiles, BookmarkStore bookmarks, HistoryStore history,
        Theme theme, bool isPrivate)
    {
        var state = new Dictionary<string, object?>
        {
            ["look"] = Look(settings, theme),
            ["priv"] = isPrivate,
            ["search"] = settings.ShowSearchOnStart,
            ["showTiles"] = settings.ShowTiles,
            ["view"] = settings.TilesView,
            ["tiles"] = tiles.Items.Select(t => Link(t.Title, t.Url)),
            ["top"] = isPrivate ? Array.Empty<object>() : history.TopSites(12, settings.HiddenTopSites).Select(t => Link(t.Title, t.Url)),
            ["bookmarks"] = bookmarks.Items.Take(16).Select(b => Link(b.Title, b.Url)),
            ["engine"] = settings.EngineLabel,
            ["engines"] = AppSettings.Engines.Keys,
            ["ph"] = settings.SearchPlaceholder,
            ["h12"] = !settings.Use24HourClock,
            ["city"] = settings.City,
            ["wx"] = Weather(settings.City),
        };
        return JsonSerializer.Serialize(state);
    }

    public static string Build(AppSettings settings, TileStore tiles, BookmarkStore bookmarks, HistoryStore history,
        Theme theme, bool isPrivate = false) =>
        Compose(Embedded.Text("start.html", "Nowa karta"), Look(settings, theme))
            .Replace("%%TITLEHTML%%", TitleHtml())
            .Replace("%%STATE%%", StateJson(settings, tiles, bookmarks, history, theme, isPrivate));
}
