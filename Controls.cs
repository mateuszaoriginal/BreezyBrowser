using System.Drawing.Drawing2D;
namespace WindBrowser;
/// <summary>Podstawa dla własnoręcznie rysowanych kontrolek paska (bez migotania, z obsługą motywów).</summary>
internal abstract class ChromeControl : Control
{
    private Theme _theme = Theme.Windy;
    protected ChromeControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
    }
    public Theme Theme
    {
        get => _theme;
        set
        {
            _theme = value;
            OnThemeChanged();
            Invalidate();
        }
    }
    /// <summary>Kontrolka leży na „pigułce” paska adresu, a nie na tle paska.</summary>
    public bool OnPill { get; set; }
    /// <summary>Kontrolka leży na pasku w kolorze aktywnej karty (pasek narzędzi i zakładek).</summary>
    public bool UseTabBack { get; set; }
    protected float Sc => DeviceDpi / 96f;
    protected Color BackFill =>
        OnPill ? _theme.Pill
        : UseTabBack && !_theme.Glass ? _theme.TabActive
        : _theme.Chrome;
    protected virtual void OnThemeChanged()
    {
    }
    protected void Begin(Graphics g)
    {
        Gfx.Smooth(g);
        g.Clear(BackFill);
    }
}
/// <summary>Okrągły przycisk z ikoną wektorową (lub literą – przycisk profilu).</summary>
internal sealed class RoundButton : ChromeControl
{
    private IconKind _icon;
    private bool _filled, _accent, _hover;
    private string _badge = "", _letter = "";
    private Color _letterColor = Color.Gray;
    private System.Windows.Forms.Timer? _popTimer;
    private float _pop = 1f; // 1 = animacja skończona
    public RoundButton()
    {
        Cursor = Cursors.Hand;
    }
    public IconKind Icon { get => _icon; set { _icon = value; Invalidate(); } }
    public bool Filled
    {
        get => _filled;
        set
        {
            if (_filled == value) return;
            _filled = value;
            if (value) StartPop();
            Invalidate();
        }
    }
    public bool Accent { get => _accent; set { if (_accent == value) return; _accent = value; Invalidate(); } }
    public string Badge { get => _badge; set { if (_badge != value) { _badge = value; Invalidate(); } } }
    public string Letter { get => _letter; set { _letter = value; Invalidate(); } }
    /// <summary>Nieużywane – kółko profilu ma teraz kolor akcentu motywu.</summary>
    public Color LetterColor { get => _letterColor; set { _letterColor = value; Invalidate(); } }
    /// <summary>Krótka animacja „pop” (powiększenie i powrót) – timer działa tylko w trakcie animacji.</summary>
    private void StartPop()
    {
        _pop = 0f;
        _popTimer ??= new System.Windows.Forms.Timer { Interval = 16 };
        _popTimer.Tick -= PopTick;
        _popTimer.Tick += PopTick;
        _popTimer.Start();
    }
    private void PopTick(object? sender, EventArgs e)
    {
        _pop += 0.09f;
        if (_pop >= 1f)
        {
            _pop = 1f;
            _popTimer?.Stop();
        }
        Invalidate();
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) _popTimer?.Dispose();
        base.Dispose(disposing);
    }
    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }
    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        Invalidate();
        base.OnMouseLeave(e);
    }
    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
    }
    /// <summary>Kolor tekstu czytelny na tle w kolorze akcentu.</summary>
    private static Color OnAccent(Color c)
    {
        var l = (0.299f * c.R + 0.587f * c.G + 0.114f * c.B) / 255f;
        return l > 0.6f ? Color.FromArgb(11, 26, 36) : Color.White;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Begin(g);
        var r = new RectangleF(1f, 1f, Width - 2f, Height - 2f);
        if (Enabled && _hover)
        {
            using var b = new SolidBrush(Theme.ButtonHover);
            g.FillEllipse(b, r);
        }
        var bookmarkLike = _icon == IconKind.Bookmark || _icon == IconKind.Star;
        var color = !Enabled
            ? Color.FromArgb(110, Theme.TextDim)
            : _accent || (_filled && bookmarkLike) ? Theme.Accent : Theme.Text;
        if (_letter.Length > 0)
        {
            var d = Math.Min(Width, Height) - 8f * Sc;
            var circle = new RectangleF((Width - d) / 2f, (Height - d) / 2f, d, d);
            using var fill = new SolidBrush(Theme.Accent);
            g.FillEllipse(fill, circle);
            using var tb = new SolidBrush(OnAccent(Theme.Accent));
            g.DrawString(_letter, UiFonts.Letter, tb, circle, Gfx.CenterFmt);
        }
        else
        {
            var scale = 1f + 0.3f * MathF.Sin(MathF.PI * _pop);
            var s = 18f * Sc * scale;
            var box = new RectangleF((Width - s) / 2f, (Height - s) / 2f, s, s);
            Icons.Draw(g, _icon, box, color, _filled);
        }
        if (_badge.Length > 0)
        {
            var f = UiFonts.Badge;
            var size = g.MeasureString(_badge, f);
            var bw = Math.Max(size.Width + 4f * Sc, 14f * Sc);
            var bh = 13f * Sc;
            var br = new RectangleF(Width - bw - 1f * Sc, 1f * Sc, bw, bh);
            using var path = Gfx.Round(br, bh / 2f);
            using var bb = new SolidBrush(Theme.Accent);
            g.FillPath(bb, path);
            using var tb = new SolidBrush(OnAccent(Theme.Accent));
            g.DrawString(_badge, f, tb, br, Gfx.CenterFmt);
        }
    }
}
/// <summary>Co pokazuje ikona po lewej w pasku adresu.</summary>
internal enum AddressMode { Search, Secure, Insecure }

/// <summary>
/// Pasek adresu w stylu szkła: ikona bezpieczeństwa po lewej, pole tekstowe, przycisk wyszukiwania
/// i ikona zakładki po prawej. Układ jest stały, więc adres zawsze jest w tym samym miejscu.
/// </summary>
internal sealed class AddressBar : ChromeControl
{
    private AddressMode _mode = AddressMode.Search;

    public TextBox Box { get; } = new() { BorderStyle = BorderStyle.None };
    public RoundButton Star { get; } = new() { Icon = IconKind.Bookmark, OnPill = true };
    public RoundButton SearchButton { get; } = new() { Icon = IconKind.Search, OnPill = true };

    public event Action<string>? Submitted;
    public event Action? EscapePressed;

    public AddressBar()
    {
        Controls.Add(Box);
        Controls.Add(Star);
        Controls.Add(SearchButton);

        Box.PlaceholderText = "Wpisz adres lub wyszukaj w internecie";
        SearchButton.Click += (_, _) => Submitted?.Invoke(Box.Text);
        Box.GotFocus += (_, _) =>
        {
            Invalidate();
            BeginInvoke(new Action(() => Box.SelectAll()));
        };
        Box.LostFocus += (_, _) => Invalidate();
        Box.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.Handled = e.SuppressKeyPress = true;
                Submitted?.Invoke(Box.Text);
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.Handled = e.SuppressKeyPress = true;
                EscapePressed?.Invoke();
            }
        };
    }

    public AddressMode Mode
    {
        get => _mode;
        set
        {
            if (_mode == value) return;
            _mode = value;
            Invalidate();
        }
    }

    protected override void OnThemeChanged()
    {
        Box.BackColor = Theme.Pill;
        Box.ForeColor = Theme.Text;
        Star.Theme = Theme;
        SearchButton.Theme = Theme;
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        var sc = Sc;
        var size = Math.Max(10, Height - (int)(14 * sc));
        Star.SetBounds(Width - size - (int)(12 * sc), (Height - size) / 2, size, size);
        SearchButton.SetBounds(Star.Left - size - (int)(2 * sc), (Height - size) / 2, size, size);

        var left = (int)(44 * sc);
        var width = Math.Max(20, SearchButton.Left - left - (int)(4 * sc));
        Box.Width = width;
        Box.Left = left;
        Box.Top = (Height - Box.Height) / 2;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Box.Focus();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Begin(g);

        var inset = 3f * Sc; // miejsce na poświatę
        var rect = new RectangleF(inset, inset, Width - 2f * inset, Height - 2f * inset);
        var focused = Box.Focused;
        var radius = Gfx.Rad(rect.Height / 2f);
        using var path = Gfx.Round(rect, radius);

        if (focused)
        {
            // miękka poświata w kolorze akcentu (trzy cienkie obrysy o malejącej przezroczystości)
            foreach (var (w, a) in new[] { (6f, 22), (4f, 34), (2.5f, 50) })
            {
                using var glow = new Pen(Color.FromArgb(a, Theme.Accent), w * Sc) { LineJoin = LineJoin.Round };
                g.DrawPath(glow, path);
            }
        }

        using (var fill = new SolidBrush(Theme.Pill)) g.FillPath(fill, path);

        if (Theme.Dark)
        {
            // delikatny połysk szkła na górnej krawędzi
            var state = g.Save();
            g.SetClip(new RectangleF(rect.X, rect.Y, rect.Width, rect.Height / 2f));
            using var inner = Gfx.Round(RectangleF.Inflate(rect, -1.5f * Sc, -1.5f * Sc),
                Math.Max(0f, radius - 1.5f * Sc));
            using var hp = new Pen(Color.FromArgb(28, 255, 255, 255), 1f * Sc);
            g.DrawPath(hp, inner);
            g.Restore(state);
        }

        var borderColor = focused ? Theme.Accent
            : Theme.Dark ? Color.FromArgb(70, 255, 255, 255) : Theme.PillBorder;
        using (var border = new Pen(borderColor, focused ? 1.5f * Sc : 1f))
            g.DrawPath(border, path);

        // ikona bezpieczeństwa: kłódka (https), ostrzeżenie (http) albo lupa (strona startowa, puste)
        var s = 16f * Sc;
        var icon = new RectangleF(inset + 12f * Sc, (Height - s) / 2f, s, s);
        switch (_mode)
        {
            case AddressMode.Secure:
                Icons.Draw(g, IconKind.Lock, icon, Theme.Accent);
                break;
            case AddressMode.Insecure:
                Icons.Draw(g, IconKind.Warning, icon, Color.FromArgb(0xE0, 0x9A, 0x2B));
                break;
            default:
                Icons.Draw(g, IconKind.Search, icon, Theme.TextDim);
                break;
        }
    }
}

/// <summary>Pasek narzędzi: nawigacja, pasek adresu i przyciski po prawej.</summary>
internal sealed class Toolbar : ChromeControl
{
    public RoundButton Back { get; } = new() { Icon = IconKind.Back };
    public RoundButton Forward { get; } = new() { Icon = IconKind.Forward };
    public RoundButton Reload { get; } = new() { Icon = IconKind.Reload };
    public RoundButton Home { get; } = new() { Icon = IconKind.Home };
    public AddressBar Address { get; } = new();
    public RoundButton Shield { get; } = new() { Icon = IconKind.Shield };
    public RoundButton Downloads { get; } = new() { Icon = IconKind.Download };
    public RoundButton Menu { get; } = new() { Icon = IconKind.Menu };
    public RoundButton Profile { get; } = new();
    private bool _profileOnLeft;

    /// <summary>Przycisk profilu po lewej (przed strzałkami) zamiast po prawej.</summary>
    public bool ProfileOnLeft
    {
        get => _profileOnLeft;
        set
        {
            if (_profileOnLeft == value) return;
            _profileOnLeft = value;
            PerformLayout();
        }
    }

    public Toolbar()
    {
        UseTabBack = true;
        var all = new ChromeControl[]
        {
            Back, Forward, Reload, Home, Address, Shield, Downloads, Menu, Profile,
        };
        foreach (var c in all) c.UseTabBack = true;
        Controls.AddRange(all);
    }

    protected override void OnThemeChanged()
    {
        foreach (Control c in Controls)
        {
            if (c is ChromeControl cc) cc.Theme = Theme;
        }
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        var sc = Sc;
        var bs = (int)(36 * sc);
        var gap = (int)(2 * sc);
        var pad = (int)(10 * sc);
        var y = (Height - bs) / 2;

        // lewa strona: (profil) + wstecz, dalej, odśwież, strona główna
        var x = pad;
        if (_profileOnLeft)
        {
            Profile.SetBounds(x, y, bs, bs);
            x += bs + gap + (int)(6 * sc);
        }
        foreach (var b in new[] { Back, Forward, Reload, Home })
        {
            b.SetBounds(x, y, bs, bs);
            x += bs + gap;
        }
        var leftEnd = x;

        // prawa strona: tarcza, pobrane, menu (i profil, jeśli jest po prawej)
        var right = _profileOnLeft
            ? new[] { Menu, Downloads, Shield }
            : new[] { Profile, Menu, Downloads, Shield };
        var r = Width - pad;
        foreach (var b in right)
        {
            r -= bs;
            b.SetBounds(r, y, bs, bs);
            r -= gap;
        }
        var rightWidth = Width - (r + gap);

        // pasek adresu leży dokładnie na środku okna: z obu stron zostawiamy tyle samo miejsca
        var side = Math.Max(leftEnd, rightWidth) + (int)(10 * sc);
        var ah = Math.Min((int)(40 * sc), Height - (int)(4 * sc));
        var w = Math.Min(Math.Max(120, Width - 2 * side), (int)(900 * sc));
        Address.SetBounds((Width - w) / 2, (Height - ah) / 2, w, ah);
    }

    protected override void OnPaint(PaintEventArgs e) => Begin(e.Graphics);
}

/// <summary>Pasek kart: karty z zaokrąglonymi górnymi rogami, ikony stron, przycisk zamykania i „+”.</summary>
internal sealed class TabStrip : ChromeControl
{
    public sealed class Item
    {
        public string Title { get; set; } = "Nowa karta";
        public Image? Icon { get; set; }
        public bool Loading { get; set; }
    }
    private readonly List<Item> _items = new();
    private readonly System.Windows.Forms.Timer _spin = new() { Interval = 70 };
    private int _selected = -1, _hover = -1, _angle;
    private bool _hoverClose, _hoverPlus;
    public event Action<int>? TabSelected;
    public event Action<int>? TabCloseRequested;
    public event Action<int, Point>? TabContext;
    public event Action? NewTabRequested;
    public TabStrip()
    {
        _spin.Tick += (_, _) =>
        {
            _angle = (_angle + 30) % 360;
            if (_items.Any(i => i.Loading)) Invalidate();
            else _spin.Stop();
        };
    }
    public int Count => _items.Count;
    public int SelectedIndex
    {
        get => _selected;
        set
        {
            _selected = value;
            Invalidate();
        }
    }
    public void Insert(int index, Item item)
    {
        _items.Insert(index, item);
        Touch();
    }
    public void RemoveAt(int index)
    {
        _items.RemoveAt(index);
        _hover = -1;
        _hoverClose = false;
        Touch();
    }
    /// <summary>Odświeża pasek i uruchamia animację ładowania, jeśli któraś karta się ładuje.</summary>
    public void Touch()
    {
        if (_items.Any(i => i.Loading) && !_spin.Enabled) _spin.Start();
        Invalidate();
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) _spin.Dispose();
        base.Dispose(disposing);
    }
    // ---------- układ ----------
    private float TabWidth()
    {
        if (_items.Count == 0) return 0f;
        var avail = Width - Sc * (10f + 8f) - Sc * 36f;
        return Math.Clamp(avail / _items.Count - Sc * 2f, Sc * 40f, Sc * 220f);
    }
    /// <summary>Karta sięga do samego dołu paska, żeby zlała się z paskiem narzędzi.</summary>
    private RectangleF TabRect(int i)
    {
        var w = TabWidth();
        var top = 6f * Sc;
        return new RectangleF(10f * Sc + i * (w + 2f * Sc), top, w, Height - top);
    }
    /// <summary>Część karty, w której leżą ikona, tytuł i X (bez dolnego marginesu).</summary>
    private RectangleF Content(RectangleF tab) =>
        new(tab.X, tab.Y, tab.Width, tab.Height - 4f * Sc);
    private RectangleF PlusRect()
    {
        var size = 30f * Sc;
        var last = TabRect(Math.Max(0, _items.Count - 1));
        var x = Math.Min(last.Right + 4f * Sc, Width - size - 6f * Sc);
        return new RectangleF(x, (Height - size) / 2f + 2f * Sc, size, size);
    }
    private RectangleF CloseRect(RectangleF content)
    {
        var s = 18f * Sc;
        return new RectangleF(content.Right - s - 8f * Sc, content.Y + (content.Height - s) / 2f, s, s);
    }
    private int HitTab(Point p, out bool onClose)
    {
        onClose = false;
        for (var i = 0; i < _items.Count; i++)
        {
            var r = TabRect(i);
            if (!r.Contains(p)) continue;
            onClose = (i == _selected || i == _hover) && CloseRect(Content(r)).Contains(p);
            return i;
        }
        return -1;
    }
    /// <summary>Kształt aktywnej karty: zaokrąglone górne rogi i małe łuki u dołu (jak w Chrome).</summary>
    private static GraphicsPath TabPath(RectangleF r, float radius, float flare)
    {
        var p = new GraphicsPath();
        var d = radius * 2f;
        var bottom = r.Bottom;
        if (flare > 0.5f)
            p.AddArc(r.X - 2f * flare, bottom - 2f * flare, 2f * flare, 2f * flare, 90, -90);
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        if (flare > 0.5f)
            p.AddArc(r.Right, bottom - 2f * flare, 2f * flare, 2f * flare, 180, -90);
        p.CloseFigure();
        return p;
    }
    // ---------- rysowanie ----------
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Begin(g);
        // najpierw karty nieaktywne, aktywna na końcu (żeby leżała na wierzchu)
        for (var i = 0; i < _items.Count; i++)
        {
            if (i != _selected) DrawTab(g, i);
        }
        if (_selected >= 0 && _selected < _items.Count) DrawTab(g, _selected);
        if (_items.Count > 0)
        {
            var plus = PlusRect();
            if (_hoverPlus)
            {
                using var b = new SolidBrush(Theme.ButtonHover);
                g.FillEllipse(b, plus);
            }
            Icons.Draw(g, IconKind.Plus, RectangleF.Inflate(plus, -7f * Sc, -7f * Sc), Theme.Text);
        }
    }
    private void DrawTab(Graphics g, int i)
    {
        var item = _items[i];
        var r = TabRect(i);
        var content = Content(r);
        var selected = i == _selected;
        var hover = i == _hover;
        if (selected)
        {
            using var path = TabPath(r, Gfx.Rad(10f * Sc), Theme.Glass ? 0f : 7f * Sc);
            using var fill = new SolidBrush(Theme.TabActive);
            g.FillPath(fill, path);

            // cienka linia w kolorze akcentu u góry – aktywna karta jest wyraźnie widoczna w każdym motywie
            using var mark = new Pen(Theme.Accent, 2.2f * Sc) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(mark, r.X + 14f * Sc, r.Y + 1.8f * Sc, r.Right - 14f * Sc, r.Y + 1.8f * Sc);
        }
        else if (hover)
        {
            var hr = new RectangleF(r.X, r.Y, r.Width, r.Height - 6f * Sc);
            using var path = Gfx.Round(hr, Gfx.Rad(9f * Sc));
            using var fill = new SolidBrush(Theme.TabHover);
            g.FillPath(fill, path);
        }
        else if (i < _items.Count - 1 && i + 1 != _selected && i + 1 != _hover)
        {
            // cienka kreska między sąsiednimi kartami nieaktywnymi
            var lx = r.Right + 1f * Sc;
            using var pen = new Pen(Color.FromArgb(120, Theme.Separator), 1f);
            g.DrawLine(pen, lx, content.Y + 8f * Sc, lx, content.Bottom - 8f * Sc);
        }
        var x = r.X + 12f * Sc;
        var s = 16f * Sc;
        var icon = new RectangleF(x, content.Y + (content.Height - s) / 2f, s, s);
        if (item.Loading)
        {
            using var pen = new Pen(Theme.Accent, 2f * Sc) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(pen, icon.X + 2f * Sc, icon.Y + 2f * Sc, s - 4f * Sc, s - 4f * Sc, _angle, 100);
        }
        else if (item.Icon != null)
        {
            g.DrawImage(item.Icon, icon);
        }
        else
        {
            using var pen = new Pen(Theme.TextDim, 1.4f * Sc);
            var c = RectangleF.Inflate(icon, -2f * Sc, -2f * Sc);
            g.DrawEllipse(pen, c);
            g.DrawLine(pen, c.X, c.Y + c.Height / 2f, c.Right, c.Y + c.Height / 2f);
        }
        var showClose = selected || hover;
        var textLeft = x + s + 8f * Sc;
        var textRight = r.Right - 8f * Sc - (showClose ? 20f * Sc : 0f);
        if (textRight - textLeft > 10f * Sc)
        {
            using var tb = new SolidBrush(selected ? Theme.Text : Theme.TextDim);
            g.DrawString(item.Title, Font, tb,
                new RectangleF(textLeft, content.Y, textRight - textLeft, content.Height), Gfx.LeftFmt);
        }
        if (showClose)
        {
            var cr = CloseRect(content);
            if (hover && _hoverClose)
            {
                using var b = new SolidBrush(Theme.ButtonHover);
                g.FillEllipse(b, cr);
            }
            Icons.Draw(g, IconKind.Close, RectangleF.Inflate(cr, -3.5f * Sc, -3.5f * Sc),
                selected ? Theme.Text : Theme.TextDim);
        }
    }
    // ---------- mysz ----------
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var idx = HitTab(e.Location, out var onClose);
        var plus = _items.Count > 0 && PlusRect().Contains(e.Location);
        if (idx != _hover || onClose != _hoverClose || plus != _hoverPlus)
        {
            _hover = idx;
            _hoverClose = onClose;
            _hoverPlus = plus;
            Invalidate();
        }
    }
    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = -1;
        _hoverClose = false;
        _hoverPlus = false;
        Invalidate();
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        var idx = HitTab(e.Location, out var onClose);
        if (e.Button == MouseButtons.Left)
        {
            if (idx >= 0)
            {
                if (onClose) TabCloseRequested?.Invoke(idx);
                else TabSelected?.Invoke(idx);
            }
            else if (_items.Count > 0 && PlusRect().Contains(e.Location))
            {
                NewTabRequested?.Invoke();
            }
        }
        else if (e.Button == MouseButtons.Middle && idx >= 0)
        {
            TabCloseRequested?.Invoke(idx);
        }
        else if (e.Button == MouseButtons.Right && idx >= 0)
        {
            TabContext?.Invoke(idx, PointToScreen(e.Location));
        }
    }
    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button != MouseButtons.Left) return;
        var idx = HitTab(e.Location, out _);
        if (idx < 0 && !(_items.Count > 0 && PlusRect().Contains(e.Location)))
            NewTabRequested?.Invoke();
    }
}
/// <summary>Pasek zakładek: półokrągłe „pigułki”, a nadmiar trafia do menu »</summary>
internal sealed class BookmarkBar : ChromeControl
{
    private BookmarkStore? _store;
    private readonly List<(RectangleF Rect, Bookmark Bookmark)> _hits = new();
    private RectangleF _overflowRect = RectangleF.Empty;
    private int _overflowFrom = -1;
    private int _hover = -1;
    private bool _hoverOverflow;
    public event Action<Bookmark, bool>? Opened;
    public event Action<Bookmark, Point>? ContextRequested;
    public event Action<List<Bookmark>, Point>? OverflowRequested;
    public BookmarkBar()
    {
        UseTabBack = true;
    }
    public void Bind(BookmarkStore store)
    {
        _store = store;
        store.Changed += Redraw;
    }
    private void Redraw() => Invalidate();
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Begin(g);
        _hits.Clear();
        _overflowRect = RectangleF.Empty;
        _overflowFrom = -1;
        var font = UiFonts.Bookmark;
        var items = _store?.Items ?? new List<Bookmark>();
        if (items.Count == 0)
        {
            using var hint = new SolidBrush(Theme.TextDim);
            g.DrawString("Kliknij ikonę zakładki w pasku adresu (Ctrl+D), aby dodać zakładkę.", font, hint,
                new RectangleF(14f * Sc, 0, Width - 28f * Sc, Height), Gfx.LeftFmt);
            return;
        }
        var h = Height - 8f * Sc;
        var y = 4f * Sc;
        var x = 12f * Sc;
        var reserve = 34f * Sc;
        for (var i = 0; i < items.Count; i++)
        {
            var bm = items[i];
            var text = string.IsNullOrWhiteSpace(bm.Title) ? bm.Url : bm.Title;
            var tw = g.MeasureString(text, font).Width;
            var w = Math.Min(170f * Sc, 12f * Sc + 16f * Sc + 6f * Sc + tw + 6f * Sc);
            var needsReserve = i < items.Count - 1;
            if (x + w > Width - 10f * Sc - (needsReserve ? reserve : 0f))
            {
                _overflowFrom = i;
                break;
            }
            var rect = new RectangleF(x, y, w, h);
            _hits.Add((rect, bm));
            using (var path = Gfx.Round(rect, Gfx.Rad(h / 2f)))
            using (var fill = new SolidBrush(i == _hover ? Theme.ChipHover : Theme.Chip))
                g.FillPath(fill, path);
            // kolorowa kropka z pierwszą literą (zamiast ikony strony)
            var dot = new RectangleF(rect.X + 7f * Sc, rect.Y + (h - 16f * Sc) / 2f, 16f * Sc, 16f * Sc);
            using (var db = new SolidBrush(Gfx.ColorFor(text)))
                g.FillEllipse(db, dot);
            g.DrawString(text.Trim().Length > 0 ? text.Trim()[..1].ToUpperInvariant() : "?", UiFonts.BookmarkInitial,
                Brushes.White, dot, Gfx.CenterFmt);
            using (var tb = new SolidBrush(Theme.Text))
                g.DrawString(text, font, tb,
                    new RectangleF(dot.Right + 6f * Sc, rect.Y, rect.Right - dot.Right - 10f * Sc, h), Gfx.LeftFmt);
            x += w + 6f * Sc;
        }
        if (_overflowFrom >= 0)
        {
            _overflowRect = new RectangleF(x, y, 30f * Sc, h);
            using var path = Gfx.Round(_overflowRect, Gfx.Rad(h / 2f));
            using var fill = new SolidBrush(_hoverOverflow ? Theme.ChipHover : Theme.Chip);
            g.FillPath(fill, path);
            using var tb = new SolidBrush(Theme.Text);
            g.DrawString("»", Font, tb, _overflowRect, Gfx.CenterFmt);
        }
    }
    private int HitIndex(Point p)
    {
        for (var i = 0; i < _hits.Count; i++)
        {
            if (_hits[i].Rect.Contains(p)) return i;
        }
        return -1;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var idx = HitIndex(e.Location);
        var over = !_overflowRect.IsEmpty && _overflowRect.Contains(e.Location);
        if (idx != _hover || over != _hoverOverflow)
        {
            _hover = idx;
            _hoverOverflow = over;
            Invalidate();
        }
        Cursor = idx >= 0 || over ? Cursors.Hand : Cursors.Default;
    }
    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = -1;
        _hoverOverflow = false;
        Invalidate();
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        var idx = HitIndex(e.Location);
        if (idx >= 0)
        {
            var bm = _hits[idx].Bookmark;
            if (e.Button == MouseButtons.Left) Opened?.Invoke(bm, false);
            else if (e.Button == MouseButtons.Middle) Opened?.Invoke(bm, true);
            else if (e.Button == MouseButtons.Right) ContextRequested?.Invoke(bm, PointToScreen(e.Location));
        }
        else if (e.Button == MouseButtons.Left && !_overflowRect.IsEmpty &&
                 _overflowRect.Contains(e.Location) && _store != null && _overflowFrom >= 0)
        {
            var rest = _store.Items.Skip(_overflowFrom).ToList();
            OverflowRequested?.Invoke(rest, PointToScreen(new Point((int)_overflowRect.X, Height)));
        }
    }
}
