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
    /// <summary>Siła promieni światła na paskach (0–1); między 0 a 1 tylko w trakcie płynnej zmiany motywu.</summary>
    public float BreezeStrength { get; private set; }
    /// <summary>Akcent, w którym namalowano promienie (w trakcie zmiany motywu zostaje stały, żeby nie malować ich co klatkę).</summary>
    public Color ArtAccent { get; private set; }
    public bool ArtDark { get; private set; }
    /// <summary>Wypełnienie pola adresu pod kursorem (odrobina akcentu).</summary>
    public Color PillHover => Mix(Flat(Pill), Accent, Dark ? 0.09 : 0.06);
    /// <summary>Cienka obwódka przy najechaniu i fokusie: akcent rozjaśniony prawie do bieli („turkusowo-biała”).</summary>
    public Color HoverBorder => Mix(Accent, Color.White, 0.55);
    /// <summary>Kolor za stroną (PageBase, a gdy go nie ustawiono – PageBack).</summary>
    public Color Behind => PageBase.IsEmpty ? PageBack : PageBase;
    /// <summary>Klucz tapety strony startowej dobranej do motywu (patrz start.html).</summary>
    public string Wallpaper { get; init; } = "breezy";
    /// <summary>Żywy kolor motywu do kółek wyboru w menu (paski są celowo przygaszone, więc nie nadają się na próbkę).</summary>
    public Color Swatch { get; private set; }
    /// <summary>Jak mocno odcień motywu barwi szare szkło pasków (0 = czysta szarość).</summary>
    private double TintAmount { get; init; }
    /// <summary>Subtelna, cienka ramka wokół okna: odcina je od pulpitu w każdym motywie.</summary>
    public Color Frame => Mix(ChromeSolid, Dark ? Color.White : C("#1B2430"), Dark ? 0.22 : 0.24);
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
        // własny akcent (np. różowy albo zielony) daje szaro-różowe albo szaro-zielone szkło pasków
        var t = Build(Name, Dark, accent, Math.Max(TintAmount, Dark ? 0.10 : 0.08), accent,
            Wallpaper, PageBase, Swatch, Breeze, Glass);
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
    /// Nakłada odcień na neutralną szarość: zmienia tylko barwę, a jasność zostaje, więc tekst jest czytelny
    /// w każdym motywie, a paski nie konkurują ze stroną (np. z YouTube).
    /// </summary>
    private static Color Tinted(string neutral, Color tint, double amount)
    {
        var n = C(neutral);
        var gray = 0.299 * tint.R + 0.587 * tint.G + 0.114 * tint.B;
        int Channel(int b, int t) => (int)Math.Max(0, Math.Min(255, b + (t - gray) * amount));
        return Color.FromArgb(255, Channel(n.R, tint.R), Channel(n.G, tint.G), Channel(n.B, tint.B));
    }

    /// <summary>
    /// Buduje motyw: paski i menu to przydymione szare szkło z lekkim odcieniem (tint), a wyrazisty kolor
    /// zostaje na stronie startowej (wallpaper), w akcencie i w próbce motywu.
    /// </summary>
    private static Theme Build(string name, bool dark, Color tint, double amount, Color accent,
        string wallpaper, Color pageBase, Color swatch, bool breeze = false, bool glass = false)
    {
        Color T(string darkHex, string lightHex, double k = 1.0) => Tinted(dark ? darkHex : lightHex, tint, amount * k);
        // Breezy ma paski nieco głębsze i wyraźnie szaroturkusowe, a nie prawie białe albo prawie czarne
        var mist = C(dark ? "#4C7074" : "#94B4B3");
        Color M(Color c, double k) => breeze ? Mix(c, mist, dark ? k : k * 0.9) : c;

        return new Theme
        {
            Name = name,
            Dark = dark,
            Glass = glass,
            Sheen = !glass,
            Breeze = breeze,
            BreezeStrength = breeze ? 1f : 0f,
            ArtAccent = accent,
            ArtDark = dark,
            Wallpaper = wallpaper,
            Swatch = swatch,
            TintAmount = amount,
            Accent = accent,
            PageBase = pageBase,
            ChromeSolid = M(T("#222528", "#DADDE1"), 0.24),
            TabHover = glass ? A(36, 255, 255, 255) : M(T("#2B2F33", "#E5E8EB"), 0.22),
            TabActive = glass ? A(62, 255, 255, 255) : M(T("#303438", "#EDEFF2"), 0.20),
            Text = C(dark ? "#EDF0F2" : "#1B222A"),
            TextDim = C(dark ? "#B0B7BE" : "#505A65"),
            Pill = M(T("#26292D", "#FAFBFC", 0.6), 0.09),
            PillBorder = M(T("#545B62", "#B9C0C7"), 0.25),
            ButtonHover = dark ? A(40, 255, 255, 255) : A(28, 20, 30, 45),
            Chip = dark ? A(22, 255, 255, 255) : A(15, 20, 30, 45),
            ChipHover = dark ? A(48, 255, 255, 255) : A(32, 20, 30, 45),
            Menu = M(T("#2A2E32", "#F0F2F4"), 0.12),
            MenuHover = M(T("#3B4146", "#DEE2E6", 1.3), 0.18),
            PageBack = M(T("#222528", "#EEF0F3", 0.7), 0.14),
            Separator = M(T("#484E54", "#C5CAD0"), 0.22),
        };
    }

    /// <summary>
    /// Autorski motyw Breezy: stonowany szary turkus, przydymione „szkło” na paskach i ta sama barwa na stronie startowej.
    /// Ma dwie odmiany i sam bierze tę, która pasuje do trybu Windows (jasny albo ciemny).
    /// </summary>
    public static Theme Breezy => SystemDark ? BreezyDark : BreezyLight;

    /// <summary>Jasna albo ciemna odmiana Breezy, niezależnie od trybu Windows (akcent dla tapety Breezy).</summary>
    public static Theme BreezyFor(bool dark) => dark ? BreezyDark : BreezyLight;

    private static readonly Theme BreezyDark = Build("Breezy", true, C("#74B0AA"), 0.20, C("#93CFCA"),
        "breezy", C("#41606A"), C("#7FAFAD"), breeze: true);

    private static readonly Theme BreezyLight = Build("Breezy", false, C("#5E9A92"), 0.15, C("#2C7875"),
        "breezy", C("#C6D8D7"), C("#8DB9B7"), breeze: true);

    public static readonly Theme Windy = Build("Wietrzny", false, C("#1E9BE0"), 0.065, C("#0879B6"),
        "niebo", C("#A9DDFF"), C("#4FB4F4"));

    public static readonly Theme Light = Build("Jasny", false, C("#3867B0"), 0.03, C("#3867B0"),
        "jasny", C("#EEF3FA"), C("#F4F7FD"));

    /// <summary>Ciemny motyw: grafitowo-szare paski, niebieski akcent.</summary>
    public static readonly Theme Night = Build("Ciemny", true, C("#6FA3D0"), 0.035, C("#86BEE0"),
        "grafit", C("#161A21"), C("#1B212B"));

    public static readonly Theme Glass_ = Build("Szkło", true, C("#38BDF8"), 0.07, C("#7DD3FC"),
        "szklo", C("#0E739C"), C("#0E8FB0"), glass: true);

    /// <summary>Motyw Systemowy: Jasny albo Ciemny, zależnie od Windowsa.</summary>
    public static Theme System_ => (SystemDark ? Night : Light).Renamed("Systemowy");

    /// <summary>Najpierw cztery główne motywy (Systemowy jest domyślny), potem dodatkowe.</summary>
    public static Theme[] All => new[] { System_, Light, Night, Breezy, Windy, Glass_ };
    public static Theme ByName(string? name) =>
        All.FirstOrDefault(t => t.Name == name) ?? System_;

    /// <summary>Kolor pośredni razem z przezroczystością (do płynnej zmiany motywu).</summary>
    private static Color Between(Color a, Color b, float t)
    {
        if (a.IsEmpty) return b;
        if (b.IsEmpty) return a;
        int L(int x, int y) => (int)MathF.Round(x + (y - x) * t);
        return Color.FromArgb(L(a.A, b.A), L(a.R, b.R), L(a.G, b.G), L(a.B, b.B));
    }

    /// <summary>
    /// Motyw „w połowie drogi” między dwoma motywami. Dzięki niemu paski, karty i przyciski przechodzą płynnie
    /// z jednych barw w drugie zamiast przeskakiwać. Nie dotyczy motywu Szkło (tam tło rysuje Windows).
    /// </summary>
    public static Theme Blend(Theme a, Theme b, float t)
    {
        var art = b.BreezeStrength > 0f ? b : a;
        return new Theme
        {
            Name = b.Name,
            Dark = t < 0.5f ? a.Dark : b.Dark,
            Sheen = b.Sheen,
            Breeze = a.Breeze || b.Breeze,
            BreezeStrength = a.BreezeStrength + (b.BreezeStrength - a.BreezeStrength) * t,
            ArtAccent = art.ArtAccent,
            ArtDark = art.ArtDark,
            Wallpaper = b.Wallpaper,
            Swatch = b.Swatch,
            TintAmount = b.TintAmount,
            Accent = Between(a.Accent, b.Accent, t),
            PageBase = Between(a.Behind, b.Behind, t),
            ChromeSolid = Between(a.ChromeSolid, b.ChromeSolid, t),
            TabHover = Between(a.TabHover, b.TabHover, t),
            TabActive = Between(a.TabActive, b.TabActive, t),
            Text = Between(a.Text, b.Text, t),
            TextDim = Between(a.TextDim, b.TextDim, t),
            Pill = Between(a.Pill, b.Pill, t),
            PillBorder = Between(a.PillBorder, b.PillBorder, t),
            ButtonHover = Between(a.ButtonHover, b.ButtonHover, t),
            Chip = Between(a.Chip, b.Chip, t),
            ChipHover = Between(a.ChipHover, b.ChipHover, t),
            Menu = Between(a.Menu, b.Menu, t),
            MenuHover = Between(a.MenuHover, b.MenuHover, t),
            PageBack = Between(a.PageBack, b.PageBack, t),
            Separator = Between(a.Separator, b.Separator, t),
        };
    }

    /// <summary>Czy dwa motywy wyglądają tak samo (wtedy nie ma czego animować).</summary>
    public static bool Same(Theme a, Theme b) =>
        a.Dark == b.Dark && a.Glass == b.Glass && a.Wallpaper == b.Wallpaper && a.Accent == b.Accent &&
        a.ChromeSolid == b.ChromeSolid && a.TabActive == b.TabActive && a.Menu == b.Menu && a.Behind == b.Behind;
}
