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
    /// <summary>Kolor widoczny za stroną, zanim się załaduje (tło karty, WebView2). Domyślnie PageBack.</summary>
    public Color PageBase { get; init; }
    /// <summary>Delikatny połysk szkła na paskach (jasne światło u góry).</summary>
    public bool Sheen { get; init; }
    /// <summary>Motyw Breezy: na paskach rysowane są promienie i smugi światła, a po pasku kart przelatuje wiatr.</summary>
    public bool Breeze { get; init; }
    /// <summary>Wypełnienie pola adresu pod kursorem (odrobina akcentu).</summary>
    public Color PillHover => Mix(Flat(Pill), Accent, Dark ? 0.09 : 0.06);
    /// <summary>Cienka obwódka przy najechaniu i fokusie: akcent rozjaśniony prawie do bieli („turkusowo-biała”).</summary>
    public Color HoverBorder => Mix(Accent, Color.White, 0.55);
    /// <summary>Kolor za stroną (PageBase, a gdy go nie ustawiono – PageBack).</summary>
    public Color Behind => PageBase.IsEmpty ? PageBack : PageBase;
    /// <summary>Klucz tapety strony startowej dobranej do motywu (patrz start.html).</summary>
    public string Wallpaper { get; init; } = "breezy";
    /// <summary>True, gdy przezroczystość Windows 11 jest aktualnie włączona (ustawia MainForm).</summary>
    public static bool GlassActive { get; set; }
    /// <summary>Czarny kolor na „szkle” oznacza dla Windows pełną przezroczystość.</summary>
    public Color Chrome => Glass && GlassActive ? Color.Black : ChromeSolid;
    /// <summary>Kolor tekstu czytelny na danym tle (ciemny na jasnym, biały na ciemnym).</summary>
    public static Color ReadableOn(Color bg) =>
        (0.299 * bg.R + 0.587 * bg.G + 0.114 * bg.B) / 255.0 > 0.58 ? C("#06242C") : Color.White;

    /// <summary>Miesza dwa kolory (t = 0 daje a, t = 1 daje b); wynik jest nieprzezroczysty.</summary>
    public static Color Mix(Color a, Color b, double t) =>
        Color.FromArgb(255, (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    /// <summary>Kolor półprzezroczysty „nałożony” na tło – daje zwykły, nieprzezroczysty kolor (do obliczania kontrastu).</summary>
    public static Color Over(Color top, Color bg)
    {
        var a = top.A / 255.0;
        return Color.FromArgb(255, (int)(top.R * a + bg.R * (1 - a)), (int)(top.G * a + bg.G * (1 - a)), (int)(top.B * a + bg.B * (1 - a)));
    }

    /// <summary>Kolor bez przezroczystości: półprzezroczysty jest „nałożony” na kolor paska (do Ustawień, okien i obliczeń kontrastu).</summary>
    public Color Flat(Color c) => c.A == 255 ? c : Over(c, ChromeSolid);

    /// <summary>Jasność względna wg WCAG (0–1).</summary>
    public static double Luminance(Color c)
    {
        static double Lin(int v)
        {
            var x = v / 255.0;
            return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
    }

    /// <summary>Współczynnik kontrastu dwóch kolorów (1–21); do czytelnego tekstu potrzeba co najmniej 4,5.</summary>
    public static double Contrast(Color a, Color b)
    {
        var la = Luminance(a);
        var lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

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
    private static bool ReadSystemDark()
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

    /// <summary>Tryb Windows odczytany przy starcie (i po zmianie w Windows, patrz RefreshSystem).</summary>
    public static bool SystemDark { get; private set; } = ReadSystemDark();

    /// <summary>Ponownie czyta tryb Windows; true, gdy się zmienił.</summary>
    public static bool RefreshSystem()
    {
        var dark = ReadSystemDark();
        if (dark == SystemDark) return false;
        SystemDark = dark;
        return true;
    }

    /// <summary>
    /// Domyślny motyw Breezy: bardzo subtelne, szaroturkusowe „szkło” z promieniami światła i turkusowymi dodatkami.
    /// Ma dwie odmiany i sam bierze tę, która pasuje do trybu Windows (jasny albo ciemny).
    /// </summary>
    public static Theme Breezy => SystemDark ? BreezyDark : BreezyLight;

    private static readonly Theme BreezyDark = new()
    {
        Name = "Breezy",
        Dark = true,
        Sheen = true,
        Breeze = true,
        Wallpaper = "breezy",
        ChromeSolid = C("#2B3E42"),
        TabHover = C("#3A5156"),
        TabActive = C("#44595E"),
        Text = C("#F2F9F8"),
        TextDim = C("#C3D7D8"),
        Pill = C("#26373B"),
        PillBorder = C("#6A888D"),
        Accent = C("#62E0D6"),
        ButtonHover = A(44, 255, 255, 255),
        Chip = A(28, 255, 255, 255),
        ChipHover = A(58, 255, 255, 255),
        Menu = C("#32474B"),
        MenuHover = C("#47615F"),
        PageBack = C("#2A3D41"),
        PageBase = C("#2A474D"),
        Separator = C("#57737A"),
    };

    private static readonly Theme BreezyLight = new()
    {
        Name = "Breezy",
        Sheen = true,
        Breeze = true,
        Wallpaper = "breezy",
        ChromeSolid = C("#D2E2E3"),
        TabHover = C("#E2EEEF"),
        TabActive = C("#F1F8F8"),
        Text = C("#102D30"),
        TextDim = C("#436063"),
        Pill = C("#FCFEFE"),
        PillBorder = C("#A9C5C7"),
        Accent = C("#0E9488"),
        ButtonHover = A(34, 10, 96, 100),
        Chip = A(20, 14, 110, 112),
        ChipHover = A(42, 14, 120, 120),
        Menu = C("#F0F7F7"),
        MenuHover = C("#D7EAEA"),
        PageBack = C("#ECF4F4"),
        PageBase = C("#DBEAEB"),
        Separator = C("#ADC5C7"),
    };

    public static readonly Theme Windy = new()
    {
        Name = "Wietrzny",
        Wallpaper = "niebo",
        PageBase = C("#CFEAFF"),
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
        PageBase = C("#EEF2F7"),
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
        PageBase = C("#181B20"),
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
        PageBase = C("#12597A"),
        ChromeSolid = C("#0F1824"),
        TabHover = A(40, 255, 255, 255),
        TabActive = A(72, 255, 255, 255),
        Text = C("#F2F6FB"),
        TextDim = C("#BAC6D6"),
        Pill = C("#131D2A"),
        PillBorder = C("#4A5B73"),
        Accent = C("#7DD3FC"),
        ButtonHover = A(50, 255, 255, 255),
        Chip = A(34, 255, 255, 255),
        ChipHover = A(66, 255, 255, 255),
        Menu = C("#16212E"),
        MenuHover = C("#2A3A50"),
        PageBack = C("#0F1824"),
        Separator = C("#33435A"),
    };
    /// <summary>Motyw Systemowy: Jasny albo Ciemny, zależnie od Windowsa.</summary>
    public static Theme System_ => (SystemDark ? Night : Light).Renamed("Systemowy");

    public static Theme[] All => new[] { Breezy, Windy, Light, Night, System_, Glass_ };
    public static Theme ByName(string? name) =>
        All.FirstOrDefault(t => t.Name == name) ?? Breezy;
}
