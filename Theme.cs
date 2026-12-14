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
    /// <summary>Zmienne CSS dla strony startowej.</summary>
    public string Css { get; init; } = "";
    /// <summary>True, gdy przezroczystość Windows 11 jest aktualnie włączona (ustawia MainForm).</summary>
    public static bool GlassActive { get; set; }
    /// <summary>Czarny kolor na „szkle” oznacza dla Windows pełną przezroczystość.</summary>
    public Color Chrome => Glass && GlassActive ? Color.Black : ChromeSolid;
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
    /// Domyślny motyw Breezy: głęboki granat. Paski są szaroniebieskie i lekko jaśniejsze od tła
    /// (kolory są „wymieszane” z góry, bo prawdziwa przezroczystość działa tylko w motywie Szkło).
    /// </summary>
    public static readonly Theme Breezy = new()
    {
        Name = "Breezy",
        Dark = true,
        ChromeSolid = C("#0B1325"),
        TabHover = C("#131D33"),
        TabActive = C("#19243B"),
        Text = C("#E8EEFA"),
        TextDim = C("#93A3C0"),
        Pill = C("#243049"),
        PillBorder = C("#3A4B6E"),
        Accent = C("#4DA6FF"),
        ButtonHover = A(40, 255, 255, 255),
        Chip = A(26, 255, 255, 255),
        ChipHover = A(54, 255, 255, 255),
        Menu = C("#121C31"),
        MenuHover = C("#22314F"),
        PageBack = C("#0B1325"),
        Separator = C("#2A3857"),
        Css = "--bg:linear-gradient(160deg,#050d1f 0%,#0a1d3f 60%,#0d2a5c 100%);--text:#e8eefa;--dim:#93a3c0;" +
              "--card:rgba(255,255,255,.07);--cardb:rgba(255,255,255,.12);--accent:#4da6ff;" +
              "--streak:rgba(120,180,255,.30);--input:rgba(255,255,255,.08);--btnfg:#04122b",
    };

    public static readonly Theme Windy = new()
    {
        Name = "Wietrzny",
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
        Css = "--bg:linear-gradient(160deg,#bfe3fb 0%,#e6f4ff 48%,#ffffff 100%);--text:#0b2540;--dim:#4d6a85;" +
              "--card:rgba(255,255,255,.62);--cardb:rgba(11,37,64,.10);--accent:#0891d1;" +
              "--streak:rgba(8,145,209,.50);--input:rgba(255,255,255,.92);--btnfg:#ffffff",
    };
    public static readonly Theme Light = new()
    {
        Name = "Jasny",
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
        Css = "--bg:linear-gradient(160deg,#f6f8fb 0%,#eaeef5 100%);--text:#1f2430;--dim:#667085;" +
              "--card:rgba(255,255,255,.85);--cardb:rgba(31,36,48,.10);--accent:#2563eb;" +
              "--streak:rgba(37,99,235,.28);--input:#ffffff;--btnfg:#ffffff",
    };
    /// <summary>Ciemny motyw: grafitowo-szare paski, turkusowo-niebieski akcent.</summary>
    public static readonly Theme Night = new()
    {
        Name = "Ciemny",
        Dark = true,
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
        Css = "--bg:linear-gradient(160deg,#101113 0%,#1a1c20 60%,#111417 100%);--text:#e6e7ea;--dim:#9a9da5;" +
              "--card:rgba(255,255,255,.06);--cardb:rgba(255,255,255,.10);--accent:#4fc3f7;" +
              "--streak:rgba(79,195,247,.38);--input:rgba(255,255,255,.08);--btnfg:#04212c",
    };
    public static readonly Theme Glass_ = new()
    {
        Name = "Szkło",
        Dark = true,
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
        Css = "--bg:linear-gradient(155deg,#0f2740 0%,#1b3b6f 46%,#0f766e 100%);--text:#f2f6fb;--dim:#bcc8d8;" +
              "--card:rgba(255,255,255,.12);--cardb:rgba(255,255,255,.24);--accent:#7dd3fc;" +
              "--streak:rgba(255,255,255,.55);--input:rgba(255,255,255,.14);--btnfg:#06202a",
    };
    /// <summary>Motyw Systemowy: przy starcie programu bierze Jasny albo Ciemny, zależnie od Windowsa.</summary>
    public static readonly Theme System_ = (SystemIsDark() ? Night : Light).Renamed("Systemowy");

    public static readonly Theme[] All = { Breezy, Windy, Light, Night, System_, Glass_ };
    public static Theme ByName(string? name) =>
        All.FirstOrDefault(t => t.Name == name) ?? Breezy;
}
