using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
namespace WindBrowser;
internal enum IconKind
{
    None, Back, Forward, Reload, Stop, Home, Star, Shield, Download, Menu, Plus, Lock, Search, Close, Bookmark, Warning,
    Minimize, Maximize, Restore, History, Gear, Print, Globe, Code, Fullscreen, Info, Check, Copy, Folder, Theme,
    Private, Zoom, Pin, Sound, Muted, ChevronDown, ChevronRight, Cookie, Key, Broom, Sparkle, Wind, Tabs, Edit, WifiOff, Broken
}
/// <summary>
/// Czcionka interfejsu: Manrope (SIL OFL 1.1, patrz LICENSE-Manrope.txt), wkompilowana w program.
/// Gdyby nie dało się jej wczytać (albo brakuje plików .ttf), zostaje systemowa Segoe UI.
/// Czcionki do pasków są tworzone raz, nie przy każdym odświeżeniu.
/// </summary>
internal static class UiFonts
{
    [DllImport("gdi32.dll")]
    private static extern IntPtr AddFontMemResourceEx(IntPtr data, uint size, IntPtr reserved, out uint count);

    private const string RegularFile = "Manrope-Regular.ttf";
    private const string StrongFile = "Manrope-SemiBold.ttf";

    /// <summary>Nazwa czcionki na stronie startowej i w Ustawieniach (patrz CssFontFace).</summary>
    public const string CssFamily = "BreezyUI";

    // Kolejność pól ma znaczenie: najpierw wczytanie plików, potem tworzenie czcionek.
    private static readonly PrivateFontCollection Private = new();
    private static readonly string SystemFamily = ResolveSystem();
    private static readonly bool Loaded = Load(RegularFile) & Load(StrongFile);
    private static readonly FontFamily? RegularFamily = Find("Manrope");
    private static readonly FontFamily? StrongFamily = Find("Manrope SemiBold");
    private static string? _css;

    private static string ResolveSystem()
    {
        try
        {
            using var f = new FontFamily("Segoe UI Variable Text");
            return f.Name;
        }
        catch
        {
            return "Segoe UI";
        }
    }

    private static byte[]? Resource(string name)
    {
        try
        {
            using var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
            if (stream == null) return null;
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            return ms.ToArray();
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Wczytuje czcionkę z programu do pamięci. Potrzebne są dwa zgłoszenia: GDI+ (rysowanie pasków)
    /// i GDI (pola tekstowe, menu). Pamięć zostaje zajęta do końca działania programu (tego wymaga Windows).
    /// </summary>
    private static bool Load(string file)
    {
        try
        {
            var data = Resource(file);
            if (data == null) return false;
            var memory = Marshal.AllocCoTaskMem(data.Length);
            Marshal.Copy(data, 0, memory, data.Length);
            Private.AddMemoryFont(memory, data.Length);
            AddFontMemResourceEx(memory, (uint)data.Length, IntPtr.Zero, out _);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static FontFamily? Find(string name)
    {
        try
        {
            return Loaded ? Private.Families.FirstOrDefault(f => f.Name == name) : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Nowa czcionka interfejsu w podanym rozmiarze (strong = półgruba).</summary>
    public static Font Create(float size, bool strong = false)
    {
        var family = strong ? StrongFamily : RegularFamily;
        if (family != null)
        {
            try { return new Font(family, size, FontStyle.Regular); }
            catch (ArgumentException) { /* niżej czcionka systemowa */ }
        }
        return new Font(SystemFamily, size, strong ? FontStyle.Bold : FontStyle.Regular);
    }

    /// <summary>
    /// Tytuły stron i nazwy plików mogą mieć znaki, których Manrope nie ma (np. japońskie, arabskie, emoji).
    /// Wtedy używamy czcionki systemowej, żeby zamiast liter nie było kwadratów.
    /// </summary>
    public static Font For(string? text, Font preferred)
    {
        foreach (var ch in text ?? "")
        {
            var covered = ch < 0x0530 || (ch >= 0x1E00 && ch <= 0x20CF);
            if (!covered) return preferred == TabActive || preferred == UiBold ? SystemStrong : SystemRegular;
        }
        return preferred;
    }

    /// <summary>Reguły @font-face dla stron wbudowanych (czcionka jest wstawiana w stronę, nic nie idzie z internetu).</summary>
    public static string CssFontFace()
    {
        if (_css != null) return _css;
        var regular = Resource(RegularFile);
        var strong = Resource(StrongFile);
        if (regular == null || strong == null) return _css = "";

        static string Face(byte[] data, string weight) =>
            "@font-face{font-family:\"" + CssFamily + "\";font-style:normal;font-weight:" + weight +
            ";font-display:swap;src:url(data:font/ttf;base64," + Convert.ToBase64String(data) + ") format(\"truetype\")}\n";

        return _css = Face(regular, "100 500") + Face(strong, "501 900");
    }

    private static readonly Font SystemRegular = new(SystemFamily, 9.5f);
    private static readonly Font SystemStrong = new(SystemFamily, 9.5f, FontStyle.Bold);

    public static readonly Font Letter = Create(9.5f, true);
    public static readonly Font Badge = Create(7f, true);
    public static readonly Font Bookmark = Create(9.25f);
    public static readonly Font BookmarkInitial = Create(7.5f, true);
    /// <summary>Tytuły kart: odrobinę większe, czytelne.</summary>
    public static readonly Font Tab = Create(9.5f);
    public static readonly Font TabActive = Create(9.5f, true);
    public static readonly Font Ui = Create(9.5f);
    public static readonly Font UiBold = Create(9.5f, true);
    public static readonly Font Title = Create(15f, true);
    public static readonly Font Small = Create(8.5f);
    /// <summary>Adres strony w pasku adresu.</summary>
    public static readonly Font Address = Create(10.5f);
    public static readonly Font Heading = Create(11f, true);
    /// <summary>Duży nagłówek (ekran błędu strony).</summary>
    public static readonly Font Hero = Create(21f, true);
    public static readonly Font Body = Create(10.5f);
}

internal static class Gfx
{
    /// <summary>Zaokrąglenie rogów całego interfejsu: 1 = pigułki (domyślnie), mniej = bardziej kanciaste.</summary>
    public static float Roundness { get; set; } = 1f;

    public static float RoundnessFor(string? setting) => setting switch
    {
        "small" => 0.3f,
        "medium" => 0.62f,
        _ => 1f,
    };

    /// <summary>Promień rogu po uwzględnieniu ustawienia zaokrąglenia.</summary>
    public static float Rad(float radius) => radius * Roundness;

    public static readonly StringFormat CenterFmt = new()
    {
        Alignment = StringAlignment.Center,
        LineAlignment = StringAlignment.Center,
        Trimming = StringTrimming.EllipsisCharacter,
        FormatFlags = StringFormatFlags.NoWrap,
    };
    public static readonly StringFormat LeftFmt = new()
    {
        Alignment = StringAlignment.Near,
        LineAlignment = StringAlignment.Center,
        Trimming = StringTrimming.EllipsisCharacter,
        FormatFlags = StringFormatFlags.NoWrap,
    };
    public static readonly StringFormat RightFmt = new()
    {
        Alignment = StringAlignment.Far,
        LineAlignment = StringAlignment.Center,
        Trimming = StringTrimming.EllipsisCharacter,
        FormatFlags = StringFormatFlags.NoWrap,
    };
    /// <summary>Jedna linia ucinana bez wielokropka (koniec tekstu miękko zanika, patrz TabStrip.DrawTitle).</summary>
    public static readonly StringFormat ClipFmt = new(StringFormat.GenericTypographic)
    {
        Alignment = StringAlignment.Near,
        LineAlignment = StringAlignment.Center,
        Trimming = StringTrimming.None,
        FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces,
    };
    public static readonly StringFormat WrapFmt = new()
    {
        Alignment = StringAlignment.Near,
        LineAlignment = StringAlignment.Near,
        Trimming = StringTrimming.EllipsisWord,
    };
    public static void Smooth(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        // GDI+ (a nie GDI) – tylko ono poprawnie rysuje tekst na przezroczystym „szkle”
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
    }
    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        var d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
        if (d <= 0.5f)
        {
            path.AddRectangle(r);
            return path;
        }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
    private static readonly Color[] Palette =
    {
        // stonowane barwy, te same co litery kafelków na nowej karcie
        Color.FromArgb(0x5E, 0x82, 0x9B), Color.FromArgb(0x4F, 0x8F, 0x81), Color.FromArgb(0x9A, 0x72, 0x5F),
        Color.FromArgb(0x7D, 0x71, 0x9E), Color.FromArgb(0x6C, 0x8C, 0x5C), Color.FromArgb(0x9C, 0x6C, 0x7B),
        Color.FromArgb(0x4F, 0x86, 0x9C), Color.FromArgb(0x8A, 0x82, 0x50),
    };
    /// <summary>Stały kolor dla danego tekstu (np. nazwy profilu lub domeny).</summary>
    public static Color ColorFor(string? key)
    {
        var h = 17;
        foreach (var ch in key ?? "") h = unchecked(h * 31 + ch);
        return Palette[(h & 0x7fffffff) % Palette.Length];
    }
}
/// <summary>Ikony rysowane wektorowo (bez czcionek symboli), ostre przy każdym DPI.</summary>
internal static class Icons
{
    public static void Draw(Graphics g, IconKind kind, RectangleF box, Color color, bool filled = false)
    {
        var cx = box.X + box.Width / 2f;
        var cy = box.Y + box.Height / 2f;
        var u = Math.Min(box.Width, box.Height) / 20f; // siatka projektowa 20 x 20
        using var pen = new Pen(color, Math.Max(1.3f, 1.5f * u))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };
        using var brush = new SolidBrush(color);
        PointF P(float x, float y) => new(cx + x * u, cy + y * u);
        switch (kind)
        {
            case IconKind.Back:
                g.DrawLine(pen, P(7f, 0f), P(-7f, 0f));
                g.DrawLines(pen, new[] { P(-1.5f, -5.5f), P(-7f, 0f), P(-1.5f, 5.5f) });
                break;
            case IconKind.Forward:
                g.DrawLine(pen, P(-7f, 0f), P(7f, 0f));
                g.DrawLines(pen, new[] { P(1.5f, -5.5f), P(7f, 0f), P(1.5f, 5.5f) });
                break;
            case IconKind.Reload:
            {
                var r = 6.5f * u;
                g.DrawArc(pen, cx - r, cy - r, 2 * r, 2 * r, 30, 290);
                var a = 320f * MathF.PI / 180f;
                var pe = new PointF(cx + r * MathF.Cos(a), cy + r * MathF.Sin(a));
                var t = new PointF(-MathF.Sin(a), MathF.Cos(a));
                var n = new PointF(MathF.Cos(a), MathF.Sin(a));
                var len = 4.2f * u;
                var tip = new PointF(pe.X + t.X * len, pe.Y + t.Y * len);
                var b1 = new PointF(pe.X + n.X * len * 0.8f, pe.Y + n.Y * len * 0.8f);
                var b2 = new PointF(pe.X - n.X * len * 0.8f, pe.Y - n.Y * len * 0.8f);
                g.FillPolygon(brush, new[] { tip, b1, b2 });
                break;
            }
            case IconKind.Stop:
            case IconKind.Close:
                g.DrawLine(pen, P(-5f, -5f), P(5f, 5f));
                g.DrawLine(pen, P(5f, -5f), P(-5f, 5f));
                break;
            case IconKind.Home:
                g.DrawLines(pen, new[] { P(-7.5f, 0.5f), P(0f, -6.5f), P(7.5f, 0.5f) });
                g.DrawLines(pen, new[] { P(-5f, -1f), P(-5f, 6.5f), P(5f, 6.5f), P(5f, -1f) });
                break;
            case IconKind.Star:
            {
                var pts = new PointF[10];
                for (var i = 0; i < 10; i++)
                {
                    var ang = -MathF.PI / 2f + i * MathF.PI / 5f;
                    var rad = (i % 2 == 0 ? 8.2f : 3.4f) * u;
                    pts[i] = new PointF(cx + rad * MathF.Cos(ang), cy + rad * MathF.Sin(ang) + 0.6f * u);
                }
                if (filled) g.FillPolygon(brush, pts);
                g.DrawPolygon(pen, pts);
                break;
            }
            case IconKind.Bookmark:
            {
                // wstążka z trójkątnym wcięciem na dole
                var pts = new[]
                {
                    P(-4.8f, -7.8f), P(4.8f, -7.8f), P(4.8f, 7.8f), P(0f, 3.6f), P(-4.8f, 7.8f),
                };
                if (filled) g.FillPolygon(brush, pts);
                g.DrawPolygon(pen, pts);
                break;
            }
            case IconKind.Warning:
            {
                var tri = new[] { P(0f, -7.5f), P(8f, 6.5f), P(-8f, 6.5f) };
                g.DrawPolygon(pen, tri);
                g.DrawLine(pen, P(0f, -2f), P(0f, 2f));
                var dot = P(0f, 4.6f);
                g.FillEllipse(brush, dot.X - 0.9f * u, dot.Y - 0.9f * u, 1.8f * u, 1.8f * u);
                break;
            }
            case IconKind.Shield:
            {
                var pts = new[]
                {
                    P(0f, -8f), P(6.5f, -5.5f), P(6.5f, 1f), P(0f, 8f), P(-6.5f, 1f), P(-6.5f, -5.5f),
                };
                if (filled) g.FillPolygon(brush, pts);
                g.DrawPolygon(pen, pts);
                break;
            }
            case IconKind.Download:
                g.DrawLine(pen, P(0f, -7f), P(0f, 3.5f));
                g.DrawLines(pen, new[] { P(-4.5f, -1f), P(0f, 3.5f), P(4.5f, -1f) });
                g.DrawLine(pen, P(-6.5f, 7.5f), P(6.5f, 7.5f));
                break;
            case IconKind.Menu:
            {
                var r = 1.8f * u;
                foreach (var x in new[] { -6.5f, 0f, 6.5f })
                {
                    var p = P(x, 0f);
                    g.FillEllipse(brush, p.X - r, p.Y - r, 2 * r, 2 * r);
                }
                break;
            }
            case IconKind.Plus:
                g.DrawLine(pen, P(-6f, 0f), P(6f, 0f));
                g.DrawLine(pen, P(0f, -6f), P(0f, 6f));
                break;
            case IconKind.Lock:
            {
                var body = new RectangleF(cx - 5f * u, cy - 1f * u, 10f * u, 8f * u);
                using (var path = Gfx.Round(body, 1.8f * u)) g.FillPath(brush, path);
                g.DrawArc(pen, cx - 3.5f * u, cy - 7f * u, 7f * u, 9f * u, 180, 180);
                break;
            }
            case IconKind.Minimize:
                g.DrawLine(pen, P(-5f, 0f), P(5f, 0f));
                break;
            case IconKind.Maximize:
                g.DrawRectangle(pen, cx - 5f * u, cy - 5f * u, 10f * u, 10f * u);
                break;
            case IconKind.Restore:
                g.DrawRectangle(pen, cx - 5f * u, cy - 2f * u, 8f * u, 8f * u);
                g.DrawLines(pen, new[] { P(-2f, -2f), P(-2f, -5f), P(6f, -5f), P(6f, 3f), P(3f, 3f) });
                break;
            case IconKind.History:
                g.DrawEllipse(pen, cx - 7f * u, cy - 7f * u, 14f * u, 14f * u);
                g.DrawLines(pen, new[] { P(0f, -3.5f), P(0f, 0.5f), P(3f, 2.5f) });
                break;
            case IconKind.Gear:
            {
                g.DrawEllipse(pen, cx - 2.6f * u, cy - 2.6f * u, 5.2f * u, 5.2f * u);
                for (var i = 0; i < 8; i++)
                {
                    var a = i * MathF.PI / 4f;
                    var c = MathF.Cos(a);
                    var sn = MathF.Sin(a);
                    g.DrawLine(pen, cx + c * 5.4f * u, cy + sn * 5.4f * u, cx + c * 7.8f * u, cy + sn * 7.8f * u);
                }
                g.DrawEllipse(pen, cx - 5.4f * u, cy - 5.4f * u, 10.8f * u, 10.8f * u);
                break;
            }
            case IconKind.Print:
                g.DrawRectangle(pen, cx - 4f * u, cy - 7f * u, 8f * u, 5f * u);
                g.DrawRectangle(pen, cx - 7f * u, cy - 2f * u, 14f * u, 6f * u);
                g.DrawRectangle(pen, cx - 4f * u, cy + 1.5f * u, 8f * u, 5.5f * u);
                break;
            case IconKind.Globe:
                g.DrawEllipse(pen, cx - 7.5f * u, cy - 7.5f * u, 15f * u, 15f * u);
                g.DrawEllipse(pen, cx - 3.2f * u, cy - 7.5f * u, 6.4f * u, 15f * u);
                g.DrawLine(pen, P(-7.5f, 0f), P(7.5f, 0f));
                break;
            case IconKind.Code:
                g.DrawLines(pen, new[] { P(-3f, -4.5f), P(-7.5f, 0f), P(-3f, 4.5f) });
                g.DrawLines(pen, new[] { P(3f, -4.5f), P(7.5f, 0f), P(3f, 4.5f) });
                g.DrawLine(pen, P(1.5f, -5.5f), P(-1.5f, 5.5f));
                break;
            case IconKind.Fullscreen:
                g.DrawLines(pen, new[] { P(-7f, -2.5f), P(-7f, -7f), P(-2.5f, -7f) });
                g.DrawLines(pen, new[] { P(2.5f, -7f), P(7f, -7f), P(7f, -2.5f) });
                g.DrawLines(pen, new[] { P(7f, 2.5f), P(7f, 7f), P(2.5f, 7f) });
                g.DrawLines(pen, new[] { P(-2.5f, 7f), P(-7f, 7f), P(-7f, 2.5f) });
                break;
            case IconKind.Info:
            {
                g.DrawEllipse(pen, cx - 7.5f * u, cy - 7.5f * u, 15f * u, 15f * u);
                g.DrawLine(pen, P(0f, -0.5f), P(0f, 4f));
                var dot = P(0f, -3.8f);
                g.FillEllipse(brush, dot.X - 0.9f * u, dot.Y - 0.9f * u, 1.8f * u, 1.8f * u);
                break;
            }
            case IconKind.Check:
                g.DrawLines(pen, new[] { P(-5.5f, 0.5f), P(-2f, 4f), P(5.5f, -4f) });
                break;
            case IconKind.Copy:
                g.DrawRectangle(pen, cx - 6f * u, cy - 2f * u, 9f * u, 9f * u);
                g.DrawLines(pen, new[] { P(-3f, -2f), P(-3f, -6.5f), P(6.5f, -6.5f), P(6.5f, 2.5f), P(3f, 2.5f) });
                break;
            case IconKind.Folder:
                g.DrawLines(pen, new[]
                {
                    P(-7.5f, -4.5f), P(-7.5f, 6f), P(7.5f, 6f), P(7.5f, -2.5f), P(0.5f, -2.5f), P(-1.5f, -4.5f), P(-7.5f, -4.5f),
                });
                break;
            case IconKind.Private:
                // kapelusz i okulary – znak okna prywatnego
                g.DrawLine(pen, P(-8f, -1f), P(8f, -1f));
                g.DrawLines(pen, new[] { P(-5f, -1.2f), P(-3.4f, -7f), P(0f, -5.8f), P(3.4f, -7f), P(5f, -1.2f) });
                g.DrawEllipse(pen, cx - 6.6f * u, cy + 2f * u, 5f * u, 5f * u);
                g.DrawEllipse(pen, cx + 1.6f * u, cy + 2f * u, 5f * u, 5f * u);
                g.DrawLine(pen, P(-1.6f, 3.8f), P(1.6f, 3.8f));
                break;
            case IconKind.Zoom:
            {
                var r = 5.4f * u;
                var c = P(-1.5f, -1.5f);
                g.DrawEllipse(pen, c.X - r, c.Y - r, 2 * r, 2 * r);
                g.DrawLine(pen, P(2.5f, 2.5f), P(7f, 7f));
                g.DrawLine(pen, P(-4f, -1.5f), P(1f, -1.5f));
                g.DrawLine(pen, P(-1.5f, -4f), P(-1.5f, 1f));
                break;
            }
            case IconKind.Pin:
                g.DrawLines(pen, new[] { P(-4f, -7f), P(4f, -7f) });
                g.DrawLines(pen, new[] { P(-2.6f, -7f), P(-2.6f, -1.6f), P(-5.4f, 1.8f), P(5.4f, 1.8f), P(2.6f, -1.6f), P(2.6f, -7f) });
                g.DrawLine(pen, P(0f, 1.8f), P(0f, 7.6f));
                break;
            case IconKind.Sound:
            case IconKind.Muted:
                g.DrawPolygon(pen, new[] { P(-7f, -2.4f), P(-3.8f, -2.4f), P(0.4f, -6f), P(0.4f, 6f), P(-3.8f, 2.4f), P(-7f, 2.4f) });
                if (kind == IconKind.Sound)
                {
                    g.DrawArc(pen, cx - 2.2f * u, cy - 3.4f * u, 6.8f * u, 6.8f * u, -48, 96);
                    g.DrawArc(pen, cx - 4.8f * u, cy - 6.4f * u, 12.8f * u, 12.8f * u, -46, 92);
                }
                else
                {
                    g.DrawLine(pen, P(3.4f, -2.6f), P(8f, 2.6f));
                    g.DrawLine(pen, P(8f, -2.6f), P(3.4f, 2.6f));
                }
                break;
            case IconKind.ChevronDown:
                g.DrawLines(pen, new[] { P(-5f, -2.5f), P(0f, 2.5f), P(5f, -2.5f) });
                break;
            case IconKind.ChevronRight:
                g.DrawLines(pen, new[] { P(-2.5f, -5f), P(2.5f, 0f), P(-2.5f, 5f) });
                break;
            case IconKind.Cookie:
            {
                g.DrawArc(pen, cx - 7.5f * u, cy - 7.5f * u, 15f * u, 15f * u, -20, 290);
                g.DrawLines(pen, new[] { P(0.1f, -7.5f), P(1.6f, -4.2f), P(4.6f, -3.6f), P(7f, -2.6f) });
                foreach (var (x, y) in new[] { (-3.4f, -1.6f), (1.4f, 0.8f), (-1.8f, 4f), (4.2f, 3.4f) })
                {
                    var c = P(x, y);
                    g.FillEllipse(brush, c.X - 1.1f * u, c.Y - 1.1f * u, 2.2f * u, 2.2f * u);
                }
                break;
            }
            case IconKind.Key:
                g.DrawEllipse(pen, cx - 7.6f * u, cy - 0.6f * u, 7.6f * u, 7.6f * u);
                g.DrawLine(pen, P(-1.2f, 0.4f), P(7f, -7f));
                g.DrawLine(pen, P(3.6f, -4f), P(6.2f, -1.4f));
                break;
            case IconKind.Broom:
                g.DrawLine(pen, P(6.8f, -7.4f), P(0.6f, -1f));
                g.DrawLines(pen, new[] { P(-1.8f, -2.6f), P(2.4f, 1.4f), P(-1.6f, 7.2f), P(-7.4f, 1.8f), P(-1.8f, -2.6f) });
                g.DrawLine(pen, P(-4.4f, 4.6f), P(-2.4f, 2.4f));
                break;
            case IconKind.Sparkle:
                g.DrawLines(pen, new[] { P(-1f, -7.5f), P(0.8f, -2.2f), P(6f, -0.4f), P(0.8f, 1.4f), P(-1f, 6.7f), P(-2.8f, 1.4f), P(-8f, -0.4f), P(-2.8f, -2.2f), P(-1f, -7.5f) });
                g.DrawLine(pen, P(6f, 4.4f), P(6f, 7.6f));
                g.DrawLine(pen, P(4.4f, 6f), P(7.6f, 6f));
                break;
            case IconKind.Wind:
                g.DrawLine(pen, P(-7.5f, -2.4f), P(2f, -2.4f));
                g.DrawArc(pen, cx - 0.6f * u, cy - 7.4f * u, 5f * u, 5f * u, -170, 260);
                g.DrawLine(pen, P(-7.5f, 1.2f), P(4.6f, 1.2f));
                g.DrawArc(pen, cx + 2f * u, cy + 1.2f * u, 5.2f * u, 5.2f * u, -90, 255);
                g.DrawLine(pen, P(-5f, 4.8f), P(-0.6f, 4.8f));
                break;
            case IconKind.Tabs:
                g.DrawRectangle(pen, cx - 7f * u, cy - 3f * u, 11f * u, 10f * u);
                g.DrawLines(pen, new[] { P(-3.6f, -6.4f), P(7f, -6.4f), P(7f, 3.6f) });
                break;
            case IconKind.Edit:
                g.DrawPolygon(pen, new[] { P(-7f, 7f), P(-6f, 2.6f), P(3.6f, -7f), P(7f, -3.6f), P(-2.6f, 6f) });
                break;
            case IconKind.WifiOff:
                g.DrawArc(pen, cx - 8f * u, cy - 6f * u, 16f * u, 16f * u, 218, 104);
                g.DrawArc(pen, cx - 4.4f * u, cy - 1.6f * u, 8.8f * u, 8.8f * u, 222, 96);
                g.FillEllipse(brush, cx - 1.1f * u, cy + 3.8f * u, 2.2f * u, 2.2f * u);
                g.DrawLine(pen, P(-6.5f, -7f), P(6.5f, 7f));
                break;
            case IconKind.Broken:
                g.DrawLines(pen, new[] { P(-6f, 7.5f), P(-6f, -7.5f), P(2f, -7.5f), P(6f, -3.5f), P(6f, 7.5f), P(-6f, 7.5f) });
                g.DrawLine(pen, P(-2.6f, -1.2f), P(-2.4f, -1.2f));
                g.DrawLine(pen, P(2.4f, -1.2f), P(2.6f, -1.2f));
                g.DrawArc(pen, cx - 2.6f * u, cy + 1.8f * u, 5.2f * u, 4f * u, 200, 140);
                break;
            case IconKind.Theme:
                g.DrawEllipse(pen, cx - 7f * u, cy - 7f * u, 14f * u, 14f * u);
                g.FillPie(brush, cx - 7f * u, cy - 7f * u, 14f * u, 14f * u, 90, 180);
                break;
            case IconKind.Search:
            {
                var r = 4.6f * u;
                var c = P(-1.5f, -1.5f);
                g.DrawEllipse(pen, c.X - r, c.Y - r, 2 * r, 2 * r);
                g.DrawLine(pen, P(2f, 2f), P(6.5f, 6.5f));
                break;
            }
        }
    }
}
/// <summary>Efekty okna Windows 11: ciemny pasek tytułu, kolor paska, przezroczystość (akryl).</summary>
internal static class Dwm
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);
    [StructLayout(LayoutKind.Sequential)]
    private struct Margins
    {
        public int Left, Right, Top, Bottom;
    }
    private const int UseImmersiveDarkMode = 20;
    private const int CaptionColor = 35;
    private const int TextColor = 36;
    private const int WindowCornerPreference = 33;
    private const int BorderColor = 34;
    private const int SystemBackdropType = 38;
    public static bool Win11 => Environment.OSVersion.Version.Build >= 22000;
    public static bool BackdropSupported => Environment.OSVersion.Version.Build >= 22621;
    private static int ColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);
    private static void Set(IntPtr hwnd, int attr, int value)
    {
        try
        {
            DwmSetWindowAttribute(hwnd, attr, ref value, sizeof(int));
        }
        catch
        {
            // starszy system – efekt po prostu się nie pojawi
        }
    }
    /// <summary>
    /// Wyskakujące okna (menu, panele): na Windows 11 zaokrąglone rogi, cień i cienka ramka robi sam system.
    /// Zwraca true, gdy to się udało (wtedy nie trzeba ręcznie wycinać kształtu okna).
    /// </summary>
    public static bool RoundPopup(IntPtr hwnd, Theme theme)
    {
        if (!Win11 || hwnd == IntPtr.Zero) return false;
        Set(hwnd, UseImmersiveDarkMode, theme.Dark ? 1 : 0);
        Set(hwnd, WindowCornerPreference, 2);
        Set(hwnd, BorderColor, ColorRef(theme.Separator));
        return true;
    }

    /// <summary>Tylko pasek tytułu (okna dialogowe).</summary>
    public static void ApplyTitle(Form form, Theme theme)
    {
        if (!form.IsHandleCreated) return;
        var h = form.Handle;
        Set(h, UseImmersiveDarkMode, theme.Dark ? 1 : 0);
        if (Win11)
        {
            Set(h, CaptionColor, ColorRef(theme.PageBack));
            Set(h, TextColor, ColorRef(theme.Text));
        }
    }
    /// <summary>Okno główne: pasek tytułu w kolorze motywu albo akryl pod paskami (motyw Szkło).</summary>
    public static void ApplyMain(Form form, Theme theme, int glassTopPx)
    {
        if (!form.IsHandleCreated) return;
        var h = form.Handle;
        var margins = new Margins();
        Set(h, UseImmersiveDarkMode, theme.Dark ? 1 : 0);
        if (Win11)
        {
            Set(h, WindowCornerPreference, 2);              // 2 = zaokrąglone rogi okna
            Set(h, BorderColor, ColorRef(theme.Frame));     // cienka ramka 1 px na wszystkich czterech krawędziach
        }
        if (theme.Glass && BackdropSupported)
        {
            // 4 = Mica Alt: matowe szkło lekko zabarwione tapetą pulpitu. Akryl (3) bywał jasny i biały tekst znikał.
            Set(h, SystemBackdropType, 4);
            Set(h, CaptionColor, unchecked((int)0xFFFFFFFE));
            Set(h, TextColor, unchecked((int)0xFFFFFFFE));
            margins.Top = Math.Max(0, glassTopPx);
        }
        else
        {
            if (BackdropSupported) Set(h, SystemBackdropType, 1); // 1 = brak
            if (Win11)
            {
                Set(h, CaptionColor, ColorRef(theme.ChromeSolid));
                Set(h, TextColor, ColorRef(theme.Text));
            }
        }
        try
        {
            DwmExtendFrameIntoClientArea(h, ref margins);
        }
        catch
        {
            // ignorujemy – tylko wygląd
        }
    }
}
