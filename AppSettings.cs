using System.Globalization;
using System.Text.Json.Serialization;

namespace WindBrowser;

/// <summary>
/// Ustawienia bieżącego profilu: %AppData%\BreezyBrowser\Profiles\&lt;profil&gt;\settings.json.
/// Stare pliki ustawień z wersji 1.0.x wczytują się bez zmian (brakujące pola dostają wartości domyślne).
/// </summary>
internal sealed class AppSettings
{
    /// <summary>Wartość wewnętrzna: wbudowana strona startowa (jest zapisana w plikach ustawień – nie zmieniać).</summary>
    public const string StartPageToken = "wind://start";

    public const string CustomEngineName = "Własny";

    public static readonly Dictionary<string, string> Engines = new()
    {
        ["Google"] = "https://www.google.com/search?q=",
        ["Bing"] = "https://www.bing.com/search?q=",
        ["DuckDuckGo"] = "https://duckduckgo.com/?q=",
        ["Brave"] = "https://search.brave.com/search?q=",
        ["Ecosia"] = "https://www.ecosia.org/search?q=",
        ["Startpage"] = "https://www.startpage.com/do/search?q=",
        ["Qwant"] = "https://www.qwant.com/?q=",
        ["Yahoo"] = "https://search.yahoo.com/search?p=",
    };

    private static readonly string[] WallpaperIds = { "auto", "breezy", "niebo", "zmierzch", "las", "grafit", "poranek", "photo" };

    // ---- Wygląd ----
    public string Theme { get; set; } = "Systemowy";

    /// <summary>
    /// Tapeta strony startowej: auto (zgodna z motywem), breezy, niebo, zmierzch, las, grafit, poranek
    /// albo photo (własne zdjęcie).
    /// </summary>
    public string Wallpaper { get; set; } = "auto";

    /// <summary>Znacznik jednorazowej zmiany 1.1.2: dawna domyślna tapeta „breezy” zmienia się na „Zgodna z motywem”.</summary>
    public bool WallpaperAutoApplied { get; set; }

    /// <summary>Kolor akcentu w formacie #RRGGBB; puste = kolor motywu.</summary>
    public string AccentColor { get; set; } = "";

    /// <summary>Zaokrąglenie rogów: small, medium albo full (pigułki).</summary>
    public string CornerRadius { get; set; } = "full";

    /// <summary>Kształt kart na pasku: semi (półokrągłe, domyślne), pill (okrągłe, jak pigułki) albo square (prostokątne).</summary>
    public string TabShape { get; set; } = "semi";

    /// <summary>Odstęp paska kart od górnej krawędzi okna w pikselach (0–14).</summary>
    public int TabTopGap { get; set; } = 8;

    /// <summary>Ruch w całym programie: auto (jak w Windows), full (zawsze płynnie) albo reduced (bez animacji).</summary>
    public string Motion { get; set; } = "auto";

    /// <summary>Dawny przełącznik animacji (do 1.1.5). Wyłączony zamienia się przy wczytaniu na Motion = reduced.</summary>
    public bool Animations { get; set; } = true;

    /// <summary>Delikatna animacja wiatru na stronie startowej (wyłączana też, gdy system ogranicza animacje).</summary>
    public bool AnimatedBackground { get; set; } = true;

    /// <summary>
    /// Znacznik jednorazowej zmiany: w 1.1.1 domyślnym motywem jest Breezy (granat). Jeśli ktoś miał jeszcze
    /// dawny domyślny „Wietrzny”, przy pierwszym uruchomieniu dostaje Breezy; inne wybrane motywy zostają.
    /// </summary>
    public bool BreezyThemeApplied { get; set; }

    // ---- Pierwsze uruchomienie ----
    /// <summary>Ekran powitalny został ukończony albo pominięty, więc nie pokazuje się sam przy starcie.</summary>
    public bool WelcomeDone { get; set; }

    // ---- Start ----
    /// <summary>Co pokazują kafelki nowej karty: tiles (własne), top (najczęściej odwiedzane) albo bookmarks (zakładki).</summary>
    public string TilesView { get; set; } = "tiles";

    /// <summary>Strony ukryte na liście „Najczęściej odwiedzane” (same hosty).</summary>
    public List<string> HiddenTopSites { get; set; } = new();

    public bool ShowSearchOnStart { get; set; } = true;
    public string HomePage { get; set; } = StartPageToken;
    public string City { get; set; } = "Warszawa";
    public bool Use24HourClock { get; set; } = true;

    /// <summary>Kafelki skrótów pod polem wyszukiwania na stronie startowej.</summary>
    public bool ShowTiles { get; set; } = true;

    /// <summary>Co otwiera się po uruchomieniu: start (strona startowa), continue (karty z poprzedniej sesji) albo page (wybrana strona).</summary>
    public string StartupMode { get; set; } = "start";

    /// <summary>Adres otwierany przy starcie, gdy StartupMode = page.</summary>
    public string StartupPage { get; set; } = "";

    /// <summary>Nieużywane od 1.1.0 (zegar zniknął z paska). Zostaje, żeby stare pliki ustawień wczytywały się bez zmian.</summary>
    public bool ShowClock { get; set; } = true;

    // ---- Wyszukiwanie ----
    public string SearchEngine { get; set; } = "Google";

    /// <summary>Własny adres wyszukiwarki; musi zawierać {query}, np. https://example.com/search?q={query}.</summary>
    public string CustomSearchUrl { get; set; } = "";

    /// <summary>Podpowiedzi z wybranej wyszukiwarki podczas pisania (nigdy w oknie prywatnym).</summary>
    public bool SearchSuggestions { get; set; } = true;

    // ---- Karty i pasek ----
    public bool ShowBookmarksBar { get; set; } = true;

    /// <summary>Gdzie jest przycisk profilu na pasku: right (domyślnie) albo left.</summary>
    public string ProfileButtonSide { get; set; } = "right";

    // ---- Ogólne ----
    /// <summary>Pamiętaj logowania i ustawienia stron (ciasteczka) między uruchomieniami.</summary>
    public bool KeepCookies { get; set; } = true;

    /// <summary>Ochrona przed śledzeniem wbudowana w silnik: off, basic, balanced albo strict.</summary>
    public string Tracking { get; set; } = "balanced";

    public bool BlockAds { get; set; } = true;
    public string TranslateTo { get; set; } = "pl";
    public string DownloadFolder { get; set; } = "";

    public static bool IsValidCustomUrl(string? url) =>
        !string.IsNullOrWhiteSpace(url) && url.Contains("{query}") &&
        (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
         url.StartsWith("http://", StringComparison.OrdinalIgnoreCase));

    /// <summary>Adres wyszukiwania dla wpisanego tekstu (wybrana wyszukiwarka albo własny adres z {query}).</summary>
    public string BuildSearchUrl(string query)
    {
        var escaped = Uri.EscapeDataString(query);
        if (SearchEngine == CustomEngineName && IsValidCustomUrl(CustomSearchUrl))
            return CustomSearchUrl.Replace("{query}", escaped);

        var baseUrl = Engines.TryGetValue(SearchEngine, out var url) ? url : Engines["Google"];
        return baseUrl + escaped;
    }

    /// <summary>Tekst podpowiedzi w polu wyszukiwania strony startowej.</summary>
    [JsonIgnore]
    public string SearchPlaceholder =>
        SearchEngine == CustomEngineName ? "Szukaj lub wpisz adres" : $"Szukaj w {(Engines.ContainsKey(SearchEngine) ? SearchEngine : "Google")} lub wpisz adres";

    /// <summary>Nazwa wyszukiwarki do pokazania („Google”, a przy własnym adresie jego host).</summary>
    [JsonIgnore]
    public string EngineLabel =>
        SearchEngine != CustomEngineName ? SearchEngine
        : IsValidCustomUrl(CustomSearchUrl) ? IconCache.HostOf(CustomSearchUrl) : "Google";

    [JsonIgnore]
    public string EffectiveDownloadFolder =>
        !string.IsNullOrWhiteSpace(DownloadFolder)
            ? DownloadFolder
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

    public static bool TryParseHex(string? text, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim();
        if (t.Length != 7 || t[0] != '#') return false;
        if (!int.TryParse(t.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb)) return false;
        color = Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
        return true;
    }

    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    private static string FilePath => Path.Combine(Profiles.Dir, "settings.json");

    private DateTime _stamp; // czas zapisu pliku, który mamy w pamięci

    private static DateTime FileStamp()
    {
        try { return File.GetLastWriteTimeUtc(FilePath); }
        catch { return default; }
    }

    public static AppSettings Load()
    {
        var stamp = FileStamp();
        var settings = Json.Read<AppSettings>(FilePath);
        // plik z wersji do 1.1.5: ta osoba już zna program, więc ekran powitalny nie wyskakuje sam (jest w Ustawieniach)
        if (!settings.WelcomeDone && IsOlderFile()) settings.WelcomeDone = true;
        settings.Normalize();
        settings._stamp = stamp;
        return settings;
    }

    private static bool IsOlderFile()
    {
        try { return File.Exists(FilePath) && !File.ReadAllText(FilePath).Contains("\"" + nameof(WelcomeDone) + "\""); }
        catch { return false; }
    }

    /// <summary>
    /// Inne okno (np. prywatne) mogło zapisać ustawienia – wtedy wczytujemy je ponownie, żeby nie nadpisać ich
    /// starymi. Zwraca true, gdy coś zostało wczytane.
    /// </summary>
    public bool ReloadIfChanged()
    {
        var stamp = FileStamp();
        if (stamp == _stamp) return false;
        CopyFrom(Load());
        _stamp = stamp;
        return true;
    }

    private void CopyFrom(AppSettings source)
    {
        foreach (var p in typeof(AppSettings).GetProperties())
        {
            if (p.CanRead && p.CanWrite && p.GetIndexParameters().Length == 0)
                p.SetValue(this, p.GetValue(source));
        }
    }

    /// <summary>Ręcznie zmieniony lub uszkodzony plik nie może psuć programu – złe wartości wracają do domyślnych.</summary>
    private void Normalize()
    {
        if (!BreezyThemeApplied)
        {
            if (Theme == "Wietrzny") Theme = "Breezy";
            BreezyThemeApplied = true;
        }

        if (!WallpaperAutoApplied)
        {
            if (Wallpaper == "breezy") Wallpaper = "auto";
            WallpaperAutoApplied = true;
        }

        if (!Animations)
        {
            Motion = "reduced";
            Animations = true;
        }
        if (Motion != "auto" && Motion != "full" && Motion != "reduced") Motion = "auto";
        if (TilesView != "tiles" && TilesView != "top" && TilesView != "bookmarks") TilesView = "tiles";
        if (Tracking != "off" && Tracking != "basic" && Tracking != "balanced" && Tracking != "strict") Tracking = "balanced";
        HiddenTopSites ??= new List<string>();

        if (!WallpaperIds.Contains(Wallpaper)) Wallpaper = "auto";
        if (CornerRadius != "small" && CornerRadius != "medium" && CornerRadius != "full") CornerRadius = "full";
        // dawne wartości („rounded”, „soft”) z wersji do 1.1.4 stają się półokrągłymi
        if (TabShape != "semi" && TabShape != "pill" && TabShape != "square") TabShape = "semi";
        TabTopGap = Math.Clamp(TabTopGap, 0, 14);
        if (StartupMode != "start" && StartupMode != "continue" && StartupMode != "page") StartupMode = "start";
        if (ProfileButtonSide != "left" && ProfileButtonSide != "right") ProfileButtonSide = "right";
        if (AccentColor.Length > 0 && !TryParseHex(AccentColor, out _)) AccentColor = "";
        if (SearchEngine != CustomEngineName && !Engines.ContainsKey(SearchEngine)) SearchEngine = "Google";
        if (string.IsNullOrWhiteSpace(HomePage)) HomePage = StartPageToken;
    }

    public void Save()
    {
        Json.Write(FilePath, this);
        _stamp = FileStamp();
    }

    /// <summary>„Przywróć domyślne”: wszystkie ustawienia wracają do wartości początkowych (zakładki, historia i hasła zostają).</summary>
    public void ResetToDefaults()
    {
        CopyFrom(new AppSettings());
        BreezyThemeApplied = true;
        WallpaperAutoApplied = true;
        WelcomeDone = true;
    }
}
