using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
namespace WindBrowser;
internal enum IconKind
{
    None, Back, Forward, Reload, Stop, Home, Star, Shield, Download, Menu, Plus, Lock, Search, Close, Bookmark
}
internal static class Gfx
{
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
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
namespace WindBrowser;
internal enum IconKind
{
    None, Back, Forward, Reload, Stop, Home, Star, Shield, Download, Menu, Plus, Lock, Search, Close, Bookmark
}
internal static class Gfx
{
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
        Color.FromArgb(0x25, 0x63, 0xEB), Color.FromArgb(0x0E, 0x9F, 0x6E), Color.FromArgb(0xE1, 0x4D, 0x4D),
        Color.FromArgb(0x9B, 0x51, 0xE0), Color.FromArgb(0xE0, 0x8A, 0x00), Color.FromArgb(0x0A, 0x9D, 0xC7),
        Color.FromArgb(0xD6, 0x3B, 0x8F), Color.FromArgb(0x5B, 0x6B, 0x7F),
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
        if (theme.Glass && BackdropSupported)
        {
            Set(h, SystemBackdropType, 3); // 3 = akryl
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
