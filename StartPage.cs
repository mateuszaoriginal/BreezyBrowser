using System.Reflection;
using System.Text;
using System.Text.Json;

namespace WindBrowser;

/// <summary>
/// Wbudowana strona startowa Breezy. Wygląd i skrypt leżą w pliku start.html (wkompilowanym w program),
/// a tu tylko wstawiamy wartości: tapetę, kolor akcentu, zaokrąglenia, wyszukiwarkę, zakładki.
/// </summary>
internal static class StartPage
{
    /// <summary>Adres wirtualny, pod którym strona widzi własne zdjęcie z folderu Wallpaper.</summary>
    public const string WallpaperHost = "breezy.wallpaper";

    private static readonly string[] PhotoExtensions = { ".jpg", ".jpeg", ".png", ".webp", ".bmp" };
    private static string? _template;

    private const string MissingTemplate =
        "<!doctype html><meta charset=\"utf-8\"><title>Nowa karta</title>" +
        "<body style=\"font-family:Segoe UI;padding:40px\">Brak pliku start.html w programie.</body>";

    private static string LoadTemplate()
    {
        if (_template != null) return _template;
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("start.html");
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

    public static string Build(AppSettings settings, TileStore tiles, Theme theme, bool isPrivate = false)
    {
        // „auto” = tapeta dobrana do motywu; wybrana ręcznie tapeta zostaje niezależnie od motywu
        var wall = settings.Wallpaper == "auto" ? theme.Wallpaper : settings.Wallpaper;
        var photo = wall == "photo" ? WallpaperFile() : null;
        if (wall == "photo" && photo == null) wall = theme.Wallpaper; // zdjęcie zniknęło – wracamy do tapety motywu

        var tone = wall is "poranek" or "niebo" or "jasny" || (wall == "breezy" && !theme.Dark) ? "light" : "dark";

        var photoVar = "--photo:none";
        if (photo != null)
        {
            var version = File.GetLastWriteTimeUtc(photo).Ticks;
            photoVar = $"--photo:url(\"https://{WallpaperHost}/{Uri.EscapeDataString(Path.GetFileName(photo))}?v={version}\")";
        }

        // zaokrąglenia: pole wyszukiwania, kafelki, karty
        var (rs, rt, rc, rk) = settings.CornerRadius switch
        {
            "small" => ("12px", "8px", "10px", "10px"),
            "medium" => ("22px", "14px", "16px", "16px"),
            _ => ("999px", "999px", "22px", "22px"),
        };

        // kolor akcentu: własny z Ustawień albo kolor motywu
        var accent = AppSettings.TryParseHex(settings.AccentColor, out var custom) ? custom : theme.Accent;
        var luminance = (0.299 * accent.R + 0.587 * accent.G + 0.114 * accent.B) / 255.0;
        var onAccent = luminance > 0.58 ? "#06242c" : "#ffffff";
        var accentCss = $"--accent:{AppSettings.ToHex(accent)};--btnfg:{onAccent};--ring:rgba({accent.R},{accent.G},{accent.B},.30);--glow:rgba({accent.R},{accent.G},{accent.B},.34)";

        // kolor tła do czasu narysowania tapety (żeby nie było białego mignięcia)
        var baseColor = (photo != null ? "photo" : wall) switch
        {
            "breezy" => theme.Dark ? "#0d6a70" : "#b9eee6",
            "niebo" => "#a9ddff",
            "jasny" => "#e9f0fb",
            "szklo" => "#0f6f96",
            "zmierzch" => "#1a1745",
            "las" => "#0a2a1c",
            "grafit" => "#12161e",
            "poranek" => "#e6f4ff",
            _ => "#0a1a22",
        };

        // tytuł: „Breezy” cienko, reszta pogrubiona
        var name = AppInfo.Name;
        var space = name.IndexOf(' ');
        var titleHtml = space > 0
            ? System.Net.WebUtility.HtmlEncode(name[..space]) + " <b>" + System.Net.WebUtility.HtmlEncode(name[(space + 1)..]) + "</b>"
            : System.Net.WebUtility.HtmlEncode(name);

        var engines = JsonSerializer.Serialize(AppSettings.Engines.Keys);
        var engine = JsonSerializer.Serialize(settings.SearchEngine);

        var links = JsonSerializer.Serialize(
            tiles.Items.Select(t => new
            {
                t = string.IsNullOrWhiteSpace(t.Title) ? t.Url : t.Title,
                u = t.Url,
                i = IconCache.PageUrl(t.Url),
            }));

        return LoadTemplate()
            .Replace("%%FONTFACE%%", UiFonts.CssFontFace())
            .Replace("%%PRIVCLASS%%", isPrivate ? "" : "hide")
            .Replace("%%WALL%%", photo != null ? "photo" : wall)
            .Replace("%%TONE%%", tone)
            .Replace("%%RS%%", rs)
            .Replace("%%RT%%", rt)
            .Replace("%%RC%%", rc)
            .Replace("%%RK%%", rk)
            .Replace("%%ANIM%%", settings.AnimatedBackground && settings.Animations ? "on" : "off")
            .Replace("%%FX%%", settings.Animations ? "on" : "off")
            .Replace("%%BASECOLOR%%", baseColor)
            .Replace("%%TITLEHTML%%", titleHtml)
            .Replace("%%ENGINES%%", engines)
            .Replace("%%ENGINE%%", engine)
            .Replace("%%TILESCLASS%%", settings.ShowTiles ? "" : "hide")
            .Replace("%%TOKEN%%", PageToken.Value)
            .Replace("%%PHOTOVAR%%", photoVar)
            .Replace("%%ACCENTCSS%%", accentCss)
            .Replace("%%SEARCHCLASS%%", settings.ShowSearchOnStart ? "" : "hide")
            .Replace("%%PLACEHOLDER%%", System.Net.WebUtility.HtmlEncode(settings.SearchPlaceholder))
            .Replace("%%H12%%", settings.Use24HourClock ? "false" : "true")
            .Replace("%%CITY%%", JsonSerializer.Serialize(settings.City))
            .Replace("%%LINKS%%", links)
            .Replace("%%NAME%%", AppInfo.Name)
            .Replace("%%VERSION%%", AppInfo.Version);
    }
}
