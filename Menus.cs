using System.Drawing.Drawing2D;

namespace WindBrowser;

/// <summary>Małe ikony do menu, rysowane z tych samych wektorów co przyciski (z pamięcią podręczną).</summary>
internal static class MenuIcons
{
    private static readonly Dictionary<(IconKind, int, int), Bitmap> Cache = new();

    public static Image? Get(IconKind kind, Color color, float scale)
    {
        if (kind == IconKind.None) return null;
        var size = (int)Math.Round(16f * scale);
        var key = (kind, color.ToArgb(), size);
        if (Cache.TryGetValue(key, out var cached)) return cached;

        var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            Gfx.Smooth(g);
            g.Clear(Color.Transparent);
            Icons.Draw(g, kind, new RectangleF(0, 0, size, size), color);
        }
        Cache[key] = bmp;
        return bmp;
    }
}

/// <summary>
/// Wspólny wygląd wszystkich menu: ciemne tło motywu, zaokrąglone rogi, ikony i płynne pojawianie się.
/// </summary>
internal static class MenuStyle
{
    /// <summary>Skala DPI (1 = 96 dpi) – ustawia ją okno główne, żeby ikony w menu miały dobry rozmiar.</summary>
    public static float Scale { get; set; } = 1f;

    public static ContextMenuStrip Create(Theme theme)
    {
        var menu = new ContextMenuStrip
        {
            Renderer = new ThemedRenderer(theme),
            Font = new Font(UiFonts.Family, 10f),
            ShowImageMargin = true,
            ShowCheckMargin = false,
            BackColor = theme.Menu,
            ForeColor = theme.Text,
            Padding = new Padding(4, 6, 4, 6),
        };
        Attach(menu);
        return menu;
    }

    /// <summary>Podpina zaokrąglenie i animację pojawiania się pod menu lub podmenu.</summary>
    public static void Attach(ToolStripDropDown dropDown)
    {
        var fader = new MenuFader(dropDown);
        dropDown.Opening += (_, _) =>
        {
            if (AnimClock.Enabled) dropDown.Opacity = 0.0;
        };
        dropDown.Opened += (_, _) =>
        {
            Round(dropDown);
            fader.Start();
        };
        dropDown.SizeChanged += (_, _) => Round(dropDown);
    }

    private static void Round(ToolStripDropDown dropDown)
    {
        try
        {
            if (dropDown.Width < 20 || dropDown.Height < 20) return;
            var radius = 10f * dropDown.DeviceDpi / 96f;
            using var path = Gfx.Round(new RectangleF(0, 0, dropDown.Width, dropDown.Height), radius);
            dropDown.Region = new Region(path);
        }
        catch
        {
            // zwykły prostokątny kształt też jest w porządku
        }
    }

    public static ToolStripMenuItem Item(Theme theme, string text, Action onClick, string? shortcut = null,
        IconKind icon = IconKind.None, bool isChecked = false)
    {
        var item = new ToolStripMenuItem(text) { ShortcutKeyDisplayString = shortcut };
        var sc = Scale;
        item.Image = MenuIcons.Get(isChecked ? IconKind.Check : icon, isChecked ? theme.Accent : theme.TextDim, sc);
        item.ImageScaling = ToolStripItemImageScaling.None;
        item.Padding = new Padding(2, 5, 2, 5);
        item.Click += (_, _) => onClick();
        return item;
    }

    public static ToolStripMenuItem SubMenu(Theme theme, string text, IconKind icon = IconKind.None)
    {
        var item = new ToolStripMenuItem(text)
        {
            Image = MenuIcons.Get(icon, theme.TextDim, Scale),
            ImageScaling = ToolStripItemImageScaling.None,
            Padding = new Padding(2, 5, 2, 5),
        };
        item.DropDown.Renderer = new ThemedRenderer(theme);
        item.DropDown.BackColor = theme.Menu;
        item.DropDown.ForeColor = theme.Text;
        if (item.DropDown is ToolStripDropDownMenu menu)
        {
            menu.ShowImageMargin = true;
            menu.ShowCheckMargin = false;
            menu.Padding = new Padding(4, 6, 4, 6);
        }
        Attach(item.DropDown);
        return item;
    }
}
