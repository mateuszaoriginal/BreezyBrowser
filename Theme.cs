namespace WindBrowser;
/// <summary>Motyw kolorystyczny: pasek kart, pasek narzędzi, okna dialogowe i strona startowa.</summary>
internal sealed class Theme
{
    public string Name { get; private set; } = "";
    public bool Dark { get; init; }
    public bool Glass { get; init; }
    /// <summary>Kolor tła paska (dla motywu Szkło to kolor zapasowy, gdy system nie ma przezroczystości).</summary>
    public Color ChromeSolid { get; init; }
    public Color TabHover { get; init; }
    public Color TabActive { get; init; }
    public Color Text { get; init; }
    public Color TextDim { get; init; }
    public Color Pill { get; init; }
    public Color PillBorder { get; init; }
    public Color Accent { get; private set; }
    public Color ButtonHover { get; init; }
    public Color Chip { get; init; }
    public Color ChipHover { get; init; }
    public Color Menu { get; init; }
    public Color MenuHover { get; init; }
    public Color PageBack { get; init; }
    public Color Separator { get; init; }
    /// <summary>Klucz tapety strony startowej dobranej do motywu (patrz start.html).</summary>
    public string Wallpaper { get; init; } = "breezy";
    /// <summary>True, gdy przezroczystość Windows 11 jest aktualnie włączona (ustawia MainForm).</summary>
    public static bool GlassActive { get; set; }
    /// <summary>Czarny kolor na „szkle” oznacza dla Windows pełną przezroczystość.</summary>
    public Color Chrome => Glass && GlassActive ? Color.Black : ChromeSolid;
    /// <summary>Kolor tekstu czytelny na danym tle (ciemny na jasnym, biały na ciemnym).</summary>
    public static Color ReadableOn(Color bg) =>
        (0.299 * bg.R + 0.587 * bg.G + 0.114 * bg.B) / 255.0 > 0.58 ? C("#06242C") : Color.White;

    private static Color C(string hex) => ColorTranslator.FromHtml(hex);
    private static Color A(int alpha, int r, int g, int b) => Color.FromArgb(alpha, r, g, b);

    /// <summary>Kopia motywu z innym kolorem akcentu (wybór koloru w Ustawieniach).</summary>
    public Theme WithAccent(Color accent)
    {
        var t = (Theme)MemberwiseClone();
        t.Accent = accent;
        return t;
    }

    /// <summary>Kopia motywu pod inną nazwą (używane przez motyw Systemowy).</summary>
    private Theme Renamed(string name)
    {
        var t = (Theme)MemberwiseClone();
        t.Name = name;
        return t;
    }

    /// <summary>Czy Windows ma włączony ciemny tryb aplikacji (0 = ciemny).</summary>
    private static bool SystemIsDark()
    {
        try
        {
            var v = Microsoft.Win32.Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1);
            return v is int i && i == 0;
        }
        catch { return false; }
    }

    /// <summary>
    /// Domyślny motyw Breezy: morski turkus i mięta. Paski są lekko jaśniejsze od tła; kolory są „wymieszane”
    /// z góry (prawdziwa przezroczystość działa tylko w motywie Szkło), a delikatny połysk szkła daje pasek adresu.
    /// </summary>
    public static readonly Theme Breezy = new()
    {
        Name = "Breezy",
        Dark = true,
        Wallpaper = "breezy",
        ChromeSolid = C("#0B3F4C"),
        TabHover = C("#115062"),
        TabActive = C("#136A7C"),
        Text = C("#EAFBFA"),
        TextDim = C("#A4D6D5"),
        Pill = C("#0D4C5B"),
        PillBorder = C("#2F8C9E"),
        Accent = C("#2DD4CF"),
        ButtonHover = A(46, 255, 255, 255),
        Chip = A(32, 255, 255, 255),
        ChipHover = A(64, 255, 255, 255),
        Menu = C("#0E4A59"),
        MenuHover = C("#18697C"),
        PageBack = C("#0E5A68"),
        Separator = C("#20879A"),
    };

    public static readonly Theme Windy = new()
    {
        Name = "Wietrzny",
        Wallpaper = "niebo",
        ChromeSolid = C("#CFE6F7"),
        TabHover = C("#DDEEFA"),
        TabActive = C("#F6FBFF"),
        Text = C("#0B2540"),
        TextDim = C("#4D6A85"),
        Pill = C("#FFFFFF"),
        PillBorder = C("#B3D2EA"),
        Accent = C("#0891D1"),
        ButtonHover = C("#B9DBF2"),
        Chip = C("#E2F0FA"),
        ChipHover = C("#C8E3F6"),
        Menu = C("#F3F9FE"),
        MenuHover = C("#D3E8F8"),
        PageBack = C("#EAF4FC"),
        Separator = C("#A9C9E2"),
    };
    public static readonly Theme Light = new()
    {
        Name = "Jasny",
        Wallpaper = "jasny",
        ChromeSolid = C("#E9ECF1"),
        TabHover = C("#DDE1E8"),
        TabActive = C("#FFFFFF"),
        Text = C("#1F2430"),
        TextDim = C("#667085"),
        Pill = C("#FFFFFF"),
        PillBorder = C("#D0D5DD"),
        Accent = C("#2563EB"),
        ButtonHover = C("#D6DBE4"),
        Chip = C("#DDE1E8"),
        ChipHover = C("#CDD3DD"),
        Menu = C("#FFFFFF"),
        MenuHover = C("#E8ECF3"),
        PageBack = C("#F4F6F9"),
        Separator = C("#CBD1DB"),
    };
    /// <summary>Ciemny motyw: grafitowo-szare paski, turkusowo-niebieski akcent.</summary>
    public static readonly Theme Night = new()
    {
        Name = "Ciemny",
        Dark = true,
        Wallpaper = "grafit",
        ChromeSolid = C("#1B1C1F"),
        TabHover = C("#26282C"),
        TabActive = C("#303236"),
        Text = C("#E6E7EA"),
        TextDim = C("#9A9DA5"),
        Pill = C("#2A2B30"),
        PillBorder = C("#3C3E45"),
        Accent = C("#4FC3F7"),
        ButtonHover = C("#34363B"),
        Chip = C("#2A2B30"),
        ChipHover = C("#36383E"),
        Menu = C("#25262A"),
        MenuHover = C("#34363C"),
        PageBack = C("#202124"),
        Separator = C("#3A3C42"),
    };
    public static readonly Theme Glass_ = new()
    {
        Name = "Szkło",
        Dark = true,
        Wallpaper = "szklo",
        Glass = true,
        ChromeSolid = C("#0F1824"),
        TabHover = A(46, 255, 255, 255),
        TabActive = A(110, 255, 255, 255),
        Text = C("#F2F6FB"),
        TextDim = C("#BAC6D6"),
        Pill = C("#131D2A"),
        PillBorder = C("#4A5B73"),
        Accent = C("#7DD3FC"),
        ButtonHover = A(56, 255, 255, 255),
        Chip = A(40, 255, 255, 255),
        ChipHover = A(78, 255, 255, 255),
        Menu = C("#16212E"),
        MenuHover = C("#2A3A50"),
        PageBack = C("#0F1824"),
        Separator = C("#33435A"),
    };
    /// <summary>Motyw Systemowy: przy starcie programu bierze Jasny albo Ciemny, zależnie od Windowsa.</summary>
    public static readonly Theme System_ = (SystemIsDark() ? Night : Light).Renamed("Systemowy");

    public static readonly Theme[] All = { Breezy, Windy, Light, Night, System_, Glass_ };
    public static Theme ByName(string? name) =>
        All.FirstOrDefault(t => t.Name == name) ?? Breezy;
}
