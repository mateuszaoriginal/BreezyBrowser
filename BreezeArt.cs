using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace WindBrowser;

/// <summary>
/// Tło górnych pasków w motywie Breezy: miękkie plamy światła (efekt „matowego szkła”), ukośne promienie
/// i cienkie smugi wiatru. Obraz jest wspólny dla paska kart, paska adresu i zakładek (każdy rysuje swój wycinek,
/// więc promienie przechodzą przez wszystkie bez przerw). Liczony raz i trzymany w pamięci do zmiany szerokości okna.
/// </summary>
internal static class BreezeArt
{
    private static Bitmap? _art;
    private static (int Width, int Height, bool Dark, int Accent) _key;

    /// <summary>Rysuje wycinek tła dla kontrolki. shiftY = przesunięcie rysunku kontrolki w pionie (przeciągana karta).</summary>
    public static void Draw(Graphics g, Control control, Theme theme, float shiftY = 0f)
    {
        if (!theme.Breeze || theme.BreezeStrength < 0.02f) return;
        var form = control.FindForm();
        if (form == null) return;

        var offset = Point.Empty;
        for (Control? c = control; c != null && c != form; c = c.Parent) offset.Offset(c.Left, c.Top);

        var scale = control.DeviceDpi / 96f;
        var art = Get(form.ClientSize.Width, (int)(170 * scale), scale, theme);
        if (art == null) return;
        if (theme.BreezeStrength > 0.98f)
        {
            g.DrawImage(art, new RectangleF(-offset.X, -offset.Y - shiftY, art.Width, art.Height),
                new RectangleF(0, 0, art.Width, art.Height), GraphicsUnit.Pixel);
            return;
        }
        // płynna zmiana motywu: promienie pojawiają się albo gasną razem z kolorami
        using var fade = new ImageAttributes();
        fade.SetColorMatrix(new ColorMatrix { Matrix33 = theme.BreezeStrength });
        g.DrawImage(art, new Rectangle(-offset.X, -offset.Y - (int)shiftY, art.Width, art.Height),
            0, 0, art.Width, art.Height, GraphicsUnit.Pixel, fade);
    }

    private static Bitmap? Get(int width, int height, float scale, Theme theme)
    {
        if (width < 50 || height < 20) return null;
        var key = (width, height, theme.ArtDark, theme.ArtAccent.ToArgb());
        if (_art != null && _key == key) return _art;

        _art?.Dispose();
        _art = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        _key = key;
        using var g = Graphics.FromImage(_art);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var light = theme.ArtDark ? Color.FromArgb(214, 236, 234) : Color.White;
        var tint = theme.ArtAccent;
        // paski mają być spokojne: światło jest tylko lekkim muśnięciem (na jasnym tle biel musi być trochę mocniejsza)
        var k = theme.ArtDark ? 0.62f : 1.6f;
        int A(float a) => (int)Math.Min(255f, a * k);

        // plamy światła
        Glow(g, new RectangleF(-140f * scale, -110f * scale, 620f * scale, 230f * scale), Color.FromArgb(A(48), light));
        Glow(g, new RectangleF(width * 0.42f, -90f * scale, 700f * scale, 200f * scale), Color.FromArgb(theme.ArtDark ? 20 : 18, tint));
        Glow(g, new RectangleF(width - 460f * scale, 20f * scale, 640f * scale, 220f * scale), Color.FromArgb(A(30), light));

        // promienie: wychodzą zza lewego górnego rogu i z prawej strony
        Ray(g, width * 0.10f, 26f * scale, 110f * scale, height, scale, Color.FromArgb(A(30), light));
        Ray(g, width * 0.17f, 12f * scale, 60f * scale, height, scale, Color.FromArgb(A(20), light));
        Ray(g, width * 0.55f, 40f * scale, 170f * scale, height, scale, Color.FromArgb(A(16), light));
        Ray(g, width * 0.80f, 18f * scale, 90f * scale, height, scale, Color.FromArgb(A(24), light));

        // spokojne smugi wiatru
        Streak(g, width * 0.20f, 30f * scale, 420f * scale, 10f * scale, scale, Color.FromArgb(A(36), light));
        Streak(g, width * 0.62f, 88f * scale, 520f * scale, -12f * scale, scale, Color.FromArgb(A(26), light));
        return _art;
    }

    private static void Glow(Graphics g, RectangleF area, Color center)
    {
        using var path = new GraphicsPath();
        path.AddEllipse(area);
        using var brush = new PathGradientBrush(path)
        {
            CenterColor = center,
            SurroundColors = new[] { Color.FromArgb(0, center) },
        };
        g.FillPath(brush, path);
    }

    /// <summary>Ukośny, rozszerzający się snop światła o miękkich brzegach (kilka coraz węższych warstw).</summary>
    private static void Ray(Graphics g, float x, float topWidth, float bottomWidth, int height, float scale, Color color)
    {
        var slant = height * 1.5f;
        for (var layer = 0; layer < 3; layer++)
        {
            var part = 1f - layer * 0.3f;
            var top = topWidth * part;
            var bottom = bottomWidth * part;
            var points = new[]
            {
                new PointF(x - top / 2f, -2f), new PointF(x + top / 2f, -2f),
                new PointF(x + slant + bottom / 2f, height), new PointF(x + slant - bottom / 2f, height),
            };
            var box = new RectangleF(0, -4f, 1, height + 8f);
            using var brush = new LinearGradientBrush(box, Color.FromArgb(color.A / 2, color), Color.FromArgb(0, color), 90f);
            g.FillPolygon(brush, points);
        }
    }

    private static void Streak(Graphics g, float x, float y, float length, float wave, float scale, Color color)
    {
        var box = new RectangleF(x - 2f, y - 30f * scale, length + 4f, 60f * scale);
        using var brush = new LinearGradientBrush(box, Color.Transparent, Color.Transparent, 0f);
        brush.InterpolationColors = new ColorBlend
        {
            Colors = new[] { Color.FromArgb(0, color), color, Color.FromArgb(0, color) },
            Positions = new[] { 0f, 0.6f, 1f },
        };
        using var pen = new Pen(brush, 1.2f * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawBezier(pen, x, y, x + length * 0.33f, y - wave, x + length * 0.66f, y + wave, x + length, y);
    }
}
