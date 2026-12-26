using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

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
/// Pilnuje otwartych menu. Zwykłe menu Windows nie widzi kliknięć wewnątrz strony (silnik Chromium ma własne okno),
/// więc same się nie zamykały. Ten strażnik co 40 ms (tylko gdy jakieś menu jest otwarte) sprawdza, czy nie naciśnięto
/// przycisku myszy poza menu albo Esc, i wtedy zamyka wszystko. Zapamiętuje też, kiedy menu się zamknęło,
/// żeby ponowne kliknięcie przycisku „…” menu zamykało, a nie otwierało od nowa.
/// </summary>
internal static class MenuGuard
{
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private static readonly List<ToolStripDropDown> Open = new();
    private static readonly System.Windows.Forms.Timer Poll = new() { Interval = 40 };
    private static bool _mouseWasDown;
    private static long _closedAt;
    private static string _closedKey = "";

    static MenuGuard()
    {
        Poll.Tick += (_, _) => Check();
    }

    public static bool AnyOpen => Open.Count > 0;

    public static void Register(ToolStripDropDown dropDown)
    {
        if (!Open.Contains(dropDown)) Open.Add(dropDown);
        if (!Poll.Enabled)
        {
            _mouseWasDown = Control.MouseButtons != MouseButtons.None;
            Poll.Start();
        }
    }

    public static void Unregister(ToolStripDropDown dropDown)
    {
        Open.Remove(dropDown);
        if (Open.Count == 0) Poll.Stop();
    }

    /// <summary>Zamyka wszystkie otwarte menu (zmiana karty, dezaktywacja okna, kliknięcie poza menu, Esc).</summary>
    public static void CloseAll(string key = "")
    {
        foreach (var dropDown in Open.ToList())
        {
            try
            {
                if (!dropDown.IsDisposed && dropDown.Visible) dropDown.Close(ToolStripDropDownCloseReason.AppClicked);
            }
            catch
            {
                // menu już się zamyka
            }
        }
        if (key.Length > 0) NoteClosed(key);
    }

    /// <summary>Zapamiętuje zamknięcie ostatnio otwieranego menu (kliknięcie poza nim, w tym w jego przycisk).</summary>
    public static void NoteClosedLast()
    {
        if (_lastKey.Length > 0) NoteClosed(_lastKey);
    }

    /// <summary>Zapamiętuje, że menu o danym kluczu (np. „main”) właśnie się zamknęło.</summary>
    public static void NoteClosed(string key)
    {
        _closedAt = Environment.TickCount64;
        _closedKey = key;
    }

    /// <summary>True, gdy menu o tym kluczu zamknęło się przed chwilą (kliknięcie przycisku nie ma go wtedy otwierać ponownie).</summary>
    public static bool ClosedJustNow(string key, int ms = 450) =>
        _closedKey == key && Environment.TickCount64 - _closedAt < ms;

    private static void Check()
    {
        if (Open.Count == 0)
        {
            Poll.Stop();
            return;
        }

        try
        {
            if ((GetAsyncKeyState(0x1B) & 0x8000) != 0)
            {
                CloseAll(_lastKey);
                return;
            }

            var down = Control.MouseButtons != MouseButtons.None;
            if (down && !_mouseWasDown)
            {
                var p = Cursor.Position;
                var inside = Open.Any(d => !d.IsDisposed && d.Visible && d.Bounds.Contains(p));
                if (!inside) CloseAll(_lastKey);
            }
            _mouseWasDown = down;
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex, "strażnik menu");
            Open.Clear();
            Poll.Stop();
        }
    }

    private static string _lastKey = "";

    /// <summary>Klucz menu, które właśnie otwieramy (potem służy do rozpoznania ponownego kliknięcia tego samego przycisku).</summary>
    public static void SetKey(string key) => _lastKey = key;
}

/// <summary>Podpowiedź (dymek) w kolorach motywu, z czcionką programu.</summary>
internal sealed class BreezyTip : ToolTip
{
    public Theme Theme { get; set; } = Theme.Light;

    public BreezyTip()
    {
        OwnerDraw = true;
        InitialDelay = 550;
        ReshowDelay = 150;
        AutoPopDelay = 8000;
        Popup += (_, e) =>
        {
            var text = e.AssociatedControl == null ? "" : GetToolTip(e.AssociatedControl);
            if (string.IsNullOrEmpty(text))
            {
                e.Cancel = true;
                return;
            }
            var sc = (e.AssociatedControl?.DeviceDpi ?? 96) / 96f;
            var size = TextRenderer.MeasureText(text, UiFonts.Small);
            e.ToolTipSize = new Size(Math.Min(size.Width, (int)(420 * sc)) + (int)(20 * sc), size.Height + (int)(12 * sc));
        };
        Draw += (_, e) =>
        {
            using (var back = new SolidBrush(Theme.Menu)) e.Graphics.FillRectangle(back, e.Bounds);
            using (var edge = new Pen(Theme.Separator)) e.Graphics.DrawRectangle(edge, 0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1);
            TextRenderer.DrawText(e.Graphics, e.ToolTipText, UiFonts.For(e.ToolTipText, UiFonts.Small), Rectangle.Inflate(e.Bounds, -8, -2), Theme.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
    }
}

/// <summary>Płynne podświetlanie pozycji menu: kolor tła pozycji narasta i znika w ok. 120 ms zamiast przeskakiwać.</summary>
internal sealed class MenuHighlight : IAnimated
{
    private sealed class Box
    {
        public float T;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ToolStripItem, Box> Values = new();
    private readonly List<ToolStripItem> _tracked = new();

    /// <summary>Jak mocno (0–1) pozycja ma być teraz podświetlona; dla pozycji, której nie śledzimy (klawiatura), 1 gdy zaznaczona.</summary>
    public static float Amount(ToolStripItem item)
    {
        if (Values.TryGetValue(item, out var box)) return box.T;
        return item.Selected ? 1f : 0f;
    }

    public void Watch(ToolStripItem item)
    {
        item.MouseEnter += (_, _) => Track(item);
        item.MouseLeave += (_, _) => Track(item);
    }

    private void Track(ToolStripItem item)
    {
        if (!Values.TryGetValue(item, out _)) Values.Add(item, new Box());
        if (!_tracked.Contains(item)) _tracked.Add(item);
        AnimClock.Request(this);
    }

    public bool Step(float dt)
    {
        var busy = false;
        for (var i = _tracked.Count - 1; i >= 0; i--)
        {
            var item = _tracked[i];
            if (item.IsDisposed || item.Owner == null)
            {
                _tracked.RemoveAt(i);
                continue;
            }
            if (!Values.TryGetValue(item, out var box)) continue;
            var target = item.Selected || item.Pressed ? 1f : 0f;
            var more = AnimClock.Move(ref box.T, target, dt);
            try { item.Invalidate(); } catch { /* menu się zamyka */ }
            if (more) busy = true;
            else if (target == 0f) _tracked.RemoveAt(i);
        }
        return busy;
    }
}

/// <summary>
/// Wspólny wygląd wszystkich menu: szare szkło motywu, zaokrąglone rogi, cień, ikony i płynne pojawianie się.
/// </summary>
internal static class MenuStyle
{
    /// <summary>Skala DPI (1 = 96 dpi) – ustawia ją okno główne, żeby ikony w menu miały dobry rozmiar.</summary>
    public static float Scale { get; set; } = 1f;

    /// <summary>Motyw, według którego rysowane są menu (potrzebny do ramki i cienia okna).</summary>
    public static Theme? Current { get; set; }

    private static readonly Font MenuFont = UiFonts.Create(10f);

    public static ContextMenuStrip Create(Theme theme)
    {
        var menu = new ContextMenuStrip
        {
            Renderer = new ThemedRenderer(theme),
            Font = MenuFont,
            ShowImageMargin = true,
            ShowCheckMargin = false,
            BackColor = theme.Menu,
            ForeColor = theme.Text,
            Padding = new Padding(4, 6, 4, 6),
        };
        Attach(menu, theme);

        // menu nie zostaje w pamięci po zamknięciu (pozycje wykonują się przed zdarzeniem Closed)
        menu.Closed += (_, _) => SynchronizationContext.Current?.Post(_ =>
        {
            try { menu.Dispose(); } catch { /* już zwolnione */ }
        }, null);
        return menu;
    }

    /// <summary>Podpina zaokrąglenie, cień, strażnika zamykania i animację pod menu lub podmenu.</summary>
    public static void Attach(ToolStripDropDown dropDown, Theme? theme = null)
    {
        theme ??= Current;
        var fader = new MenuFader(dropDown);
        var highlight = new MenuHighlight();
        var nativeRound = false;

        dropDown.ItemAdded += (_, e) =>
        {
            if (e.Item != null) highlight.Watch(e.Item);
        };
        // Windows 11: zaokrąglenie, cień i ramkę rysuje system. Starszy Windows: kształt wycinamy sami (bez cienia).
        try { dropDown.DropShadowEnabled = Dwm.Win11; } catch { /* tylko wygląd */ }
        dropDown.HandleCreated += (_, _) =>
        {
            if (theme != null) nativeRound = Dwm.RoundPopup(dropDown.Handle, theme);
        };
        dropDown.Opening += (_, _) =>
        {
            if (AnimClock.Enabled) fader.Prime();
        };
        dropDown.Opened += (_, _) =>
        {
            MenuGuard.Register(dropDown);
            if (!nativeRound) Round(dropDown);
            fader.Start();
        };
        dropDown.Closed += (_, e) =>
        {
            MenuGuard.Unregister(dropDown);
            fader.Finish();
            if (e.CloseReason == ToolStripDropDownCloseReason.AppClicked) MenuGuard.NoteClosedLast();
        };
        dropDown.SizeChanged += (_, _) =>
        {
            if (!nativeRound) Round(dropDown);
        };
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
        item.ImageAlign = ContentAlignment.MiddleCenter;
        item.Padding = new Padding(2, 5, 2, 5);
        item.Click += (_, _) =>
        {
            try { onClick(); }
            catch (Exception ex) { ErrorLog.Report(ex, "pozycja menu"); }
        };
        return item;
    }

    public static ToolStripMenuItem SubMenu(Theme theme, string text, IconKind icon = IconKind.None)
    {
        var item = new ToolStripMenuItem(text)
        {
            Image = MenuIcons.Get(icon, theme.TextDim, Scale),
            ImageScaling = ToolStripItemImageScaling.None,
            ImageAlign = ContentAlignment.MiddleCenter,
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
        Attach(item.DropDown, theme);
        return item;
    }
}
