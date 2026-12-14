using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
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
internal sealed class RoundButton : ChromeControl, IAnimated
{
    private IconKind _icon;
    private bool _filled, _accent, _hover;
    private float _hoverT; // 0–1: płynne pojawianie się podświetlenia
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
        if (disposing)
        {
            AnimClock.Cancel(this);
            _popTimer?.Dispose();
        }
        base.Dispose(disposing);
    }
    public bool Step(float dt)
    {
        if (IsDisposed) return false;
        var more = AnimClock.Move(ref _hoverT, _hover ? 1f : 0f, dt);
        Invalidate();
        return more;
    }
    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        AnimClock.Request(this);
        Invalidate();
        base.OnMouseEnter(e);
    }
    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        AnimClock.Request(this);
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
        if (Enabled && _hoverT > 0.01f)
        {
            using var b = new SolidBrush(AnimClock.Fade(Theme.ButtonHover, _hoverT));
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

/// <summary>Przycisk okna w pasku kart.</summary>
internal enum CaptionButton { Minimize, Maximize, Close }

/// <summary>
/// Pasek kart wstawiony w miejsce paska tytułu okna: po lewej ikona programu, potem zaokrąglone karty i „+”,
/// po prawej przyciski okna. Puste miejsce służy do przeciągania okna (obsługuje je MainForm przez WM_NCHITTEST).
/// Karty animują się płynnie (pojawianie, znikanie, przesuwanie sąsiadów, podświetlenia).
/// </summary>
internal sealed class TabStrip : ChromeControl, IAnimated
{
    public sealed class Item
    {
        public string Title { get; set; } = "Nowa karta";
        public Image? Icon { get; set; }
        public bool Loading { get; set; }

        // stan animacji (tylko dla paska)
        internal float X, W, Alpha, HoverT, ActiveT, TargetX, TargetW;
    }

    private const int WmNcHitTest = 0x0084;

    private readonly List<Item> _items = new();
    private readonly List<Item> _ghosts = new();   // karty, które właśnie się zamykają
    private readonly System.Windows.Forms.Timer _spin = new() { Interval = 70 };
    private readonly float[] _captionT = new float[3];
    private int _selected = -1, _angle;
    private Item? _hoverItem;
    private bool _hoverClose, _hoverPlus, _maximized;
    private int _hoverCaption = -1, _pressedCaption = -1;
    private float _plusT;
    private Image? _appIcon;

    public event Action<int>? TabSelected;
    public event Action<int>? TabCloseRequested;
    public event Action<int, Point>? TabContext;
    public event Action? NewTabRequested;
    public event Action<CaptionButton>? CaptionClicked;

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
            AnimClock.Request(this);
            Invalidate();
        }
    }

    /// <summary>Mała ikona programu po lewej stronie paska.</summary>
    public Image? AppIcon
    {
        get => _appIcon;
        set
        {
            _appIcon = value;
            Invalidate();
        }
    }

    /// <summary>Okno zmaksymalizowane: karty sięgają krawędzi, a przycisk pokazuje „przywróć”.</summary>
    public bool Maximized
    {
        get => _maximized;
        set
        {
            if (_maximized == value) return;
            _maximized = value;
            ComputeTargets(true);
            Invalidate();
        }
    }

    public void Insert(int index, Item item)
    {
        _items.Insert(index, item);
        ComputeTargets(false);
        item.X = item.TargetX;
        if (AnimClock.Enabled)
        {
            item.W = 0f;
            item.Alpha = 0f;
        }
        else
        {
            item.W = item.TargetW;
            item.Alpha = 1f;
        }
        Touch();
        AnimClock.Request(this);
    }

    public void RemoveAt(int index)
    {
        var item = _items[index];
        _items.RemoveAt(index);
        if (_hoverItem == item) _hoverItem = null;
        _hoverClose = false;
        if (AnimClock.Enabled && item.W > 2f) _ghosts.Add(item);
        ComputeTargets(false);
        AnimClock.Request(this);
        Invalidate();
    }

    /// <summary>Odświeża pasek i uruchamia animację ładowania, jeśli któraś karta się ładuje.</summary>
    public void Touch()
    {
        if (_items.Any(i => i.Loading) && !_spin.Enabled) _spin.Start();
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            AnimClock.Cancel(this);
            _spin.Dispose();
        }
        base.Dispose(disposing);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ComputeTargets(true);
    }

    // ---------- układ ----------

    private float TabsLeft => 38f * Sc;
    private float CaptionWidth => 46f * Sc;
    private float TabTop => (_maximized ? 2f : 5f) * Sc;
    private float PlusSize => 28f * Sc;

    private float TabWidth()
    {
        if (_items.Count == 0) return 0f;
        var avail = Width - TabsLeft - 3f * CaptionWidth - PlusSize - 44f * Sc;
        return Math.Clamp(avail / _items.Count - 2f * Sc, 36f * Sc, 220f * Sc);
    }

    /// <summary>Wylicza, gdzie ma stać każda karta. Z snap=true karty od razu stają na miejscu (bez animacji).</summary>
    private void ComputeTargets(bool snap)
    {
        var w = TabWidth();
        var x = TabsLeft;
        foreach (var item in _items)
        {
            item.TargetX = x;
            item.TargetW = w;
            x += w + 2f * Sc;
            if (snap)
            {
                item.X = item.TargetX;
                item.W = item.TargetW;
                item.Alpha = 1f;
            }
        }
        if (snap) _ghosts.Clear();
    }

    private RectangleF TabRect(Item item) =>
        new(item.X, TabTop, Math.Max(0f, item.W), Height - TabTop);

    private RectangleF Content(RectangleF tab) => new(tab.X, tab.Y, tab.Width, tab.Height - 4f * Sc);

    private RectangleF PlusRect()
    {
        var x = _items.Count > 0 ? _items[^1].X + _items[^1].W + 4f * Sc : TabsLeft;
        x = Math.Min(x, Width - 3f * CaptionWidth - PlusSize - 6f * Sc);
        return new RectangleF(x, TabTop + (Height - TabTop - PlusSize) / 2f, PlusSize, PlusSize);
    }

    private RectangleF CaptionRect(int i) =>
        new(Width - (3 - i) * CaptionWidth, 0f, CaptionWidth, Height);

    private int CaptionAt(Point p)
    {
        for (var i = 0; i < 3; i++)
        {
            if (CaptionRect(i).Contains(p)) return i;
        }
        return -1;
    }

    private RectangleF IconRect()
    {
        var s = 16f * Sc;
        return new RectangleF(12f * Sc, (Height - s) / 2f, s, s);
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
            var r = TabRect(_items[i]);
            if (!r.Contains(p)) continue;
            onClose = (i == _selected || _items[i] == _hoverItem) && r.Width > 70f * Sc && CloseRect(Content(r)).Contains(p);
            return i;
        }
        return -1;
    }

    /// <summary>Puste miejsce paska (nie karta, nie „+”, nie przyciski okna) – tu przeciąga się okno.</summary>
    public bool IsDragArea(Point p) =>
        ClientRectangle.Contains(p) && HitTab(p, out _) < 0 && !PlusRect().Contains(p) &&
        CaptionAt(p) < 0 && !IconRect().Contains(p);

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmNcHitTest)
        {
            // „przezroczyste” miejsce: Windows pyta wtedy okno główne, które odpowie HTCAPTION (przeciąganie)
            var l = m.LParam.ToInt64();
            var screen = new Point((short)(l & 0xFFFF), (short)((l >> 16) & 0xFFFF));
            if (IsDragArea(PointToClient(screen)))
            {
                m.Result = new IntPtr(-1);
                return;
            }
        }
        base.WndProc(ref m);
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

    // ---------- animacja ----------

    public bool Step(float dt)
    {
        if (IsDisposed) return false;
        var busy = false;

        for (var i = 0; i < _items.Count; i++)
        {
            var it = _items[i];
            busy |= AnimClock.Move(ref it.X, it.TargetX, dt, 0.3f);
            busy |= AnimClock.Move(ref it.W, it.TargetW, dt, 0.3f);
            busy |= AnimClock.Move(ref it.Alpha, 1f, dt);
            busy |= AnimClock.Move(ref it.HoverT, it == _hoverItem ? 1f : 0f, dt);
            busy |= AnimClock.Move(ref it.ActiveT, i == _selected ? 1f : 0f, dt);
        }

        for (var i = _ghosts.Count - 1; i >= 0; i--)
        {
            var g = _ghosts[i];
            AnimClock.Move(ref g.W, 0f, dt, 0.3f);
            AnimClock.Move(ref g.Alpha, 0f, dt);
            AnimClock.Move(ref g.HoverT, 0f, dt);
            if (g.W <= 0.6f || g.Alpha <= 0.02f) _ghosts.RemoveAt(i);
            else busy = true;
        }

        for (var i = 0; i < 3; i++)
            busy |= AnimClock.Move(ref _captionT[i], _hoverCaption == i ? 1f : 0f, dt);
        busy |= AnimClock.Move(ref _plusT, _hoverPlus ? 1f : 0f, dt);

        Invalidate();
        return busy;
    }

    // ---------- rysowanie ----------

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Begin(g);

        foreach (var ghost in _ghosts) DrawTab(g, ghost, false);

        // najpierw karty nieaktywne, aktywna na końcu (żeby leżała na wierzchu)
        for (var i = 0; i < _items.Count; i++)
        {
            if (i != _selected) DrawTab(g, _items[i], i + 1 < _items.Count && i + 1 != _selected);
        }
        if (_selected >= 0 && _selected < _items.Count) DrawTab(g, _items[_selected], false);

        var plus = PlusRect();
        if (_plusT > 0.01f)
        {
            using var b = new SolidBrush(AnimClock.Fade(Theme.ButtonHover, _plusT));
            g.FillEllipse(b, plus);
        }
        Icons.Draw(g, IconKind.Plus, RectangleF.Inflate(plus, -7f * Sc, -7f * Sc), Theme.Text);

        if (_appIcon != null)
        {
            var ir = IconRect();
            g.DrawImage(_appIcon, ir);
        }

        DrawCaptionButtons(g);
    }

    private static Color Mix(Color a, Color b, float t) =>
        Color.FromArgb(
            (int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    private void DrawCaptionButtons(Graphics g)
    {
        var kinds = new[] { IconKind.Minimize, _maximized ? IconKind.Restore : IconKind.Maximize, IconKind.Close };
        for (var i = 0; i < 3; i++)
        {
            var r = CaptionRect(i);
            var t = _captionT[i];
            var close = i == 2;
            if (t > 0.01f)
            {
                var hover = close
                    ? Color.FromArgb(255, 232, 17, 35)
                    : Theme.Dark ? Color.FromArgb(46, 255, 255, 255) : Color.FromArgb(34, 0, 0, 0);
                using var b = new SolidBrush(AnimClock.Fade(hover, t));
                g.FillRectangle(b, r);
            }
            var glyph = close ? Mix(Theme.Text, Color.White, t) : Theme.Text;
            var s = 16f * Sc;
            var box = new RectangleF(r.X + (r.Width - s) / 2f, r.Y + (r.Height - s) / 2f, s, s);
            Icons.Draw(g, kinds[i], box, glyph);
        }
    }

    private static void DrawImageAlpha(Graphics g, Image img, RectangleF dest, float alpha)
    {
        if (alpha >= 0.98f)
        {
            g.DrawImage(img, dest);
            return;
        }
        var cm = new ColorMatrix { Matrix33 = Math.Clamp(alpha, 0f, 1f) };
        using var ia = new ImageAttributes();
        ia.SetColorMatrix(cm);
        g.DrawImage(img, Rectangle.Round(dest), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
    }

    private void DrawTab(Graphics g, Item item, bool separatorAfter)
    {
        var r = TabRect(item);
        if (r.Width < 3f * Sc) return;
        var content = Content(r);
        var a = item.ActiveT;
        var h = item.HoverT * (1f - a);
        var alpha = item.Alpha;

        if (a > 0.01f)
        {
            using var path = TabPath(r, Gfx.Rad(10f * Sc), Theme.Glass ? 0f : 7f * Sc);
            using var fill = new SolidBrush(AnimClock.Fade(Theme.TabActive, a * alpha));
            g.FillPath(fill, path);

            // cienka linia w kolorze akcentu u góry – aktywna karta jest wyraźnie widoczna w każdym motywie
            if (r.Width > 36f * Sc)
            {
                using var mark = new Pen(AnimClock.Fade(Theme.Accent, a * alpha), 2.2f * Sc)
                { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLine(mark, r.X + 14f * Sc, r.Y + 1.8f * Sc, r.Right - 14f * Sc, r.Y + 1.8f * Sc);
            }
        }
        if (h > 0.01f)
        {
            var hr = new RectangleF(r.X, r.Y, r.Width, r.Height - 6f * Sc);
            using var path = Gfx.Round(hr, Gfx.Rad(9f * Sc));
            using var fill = new SolidBrush(AnimClock.Fade(Theme.TabHover, h * alpha));
            g.FillPath(fill, path);
        }
        if (a < 0.05f && h < 0.05f && separatorAfter)
        {
            // cienka kreska między sąsiednimi kartami nieaktywnymi
            var lx = r.Right + 1f * Sc;
            using var pen = new Pen(AnimClock.Fade(Color.FromArgb(120, Theme.Separator), alpha), 1f);
            g.DrawLine(pen, lx, content.Y + 8f * Sc, lx, content.Bottom - 8f * Sc);
        }

        var x = r.X + 12f * Sc;
        var s = 16f * Sc;
        var icon = new RectangleF(x, content.Y + (content.Height - s) / 2f, s, s);
        if (r.Width > 30f * Sc)
        {
            if (item.Loading)
            {
                using var pen = new Pen(AnimClock.Fade(Theme.Accent, alpha), 2f * Sc)
                { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawArc(pen, icon.X + 2f * Sc, icon.Y + 2f * Sc, s - 4f * Sc, s - 4f * Sc, _angle, 100);
            }
            else if (item.Icon != null)
            {
                DrawImageAlpha(g, item.Icon, icon, alpha);
            }
            else
            {
                using var pen = new Pen(AnimClock.Fade(Theme.TextDim, alpha), 1.4f * Sc);
                var c = RectangleF.Inflate(icon, -2f * Sc, -2f * Sc);
                g.DrawEllipse(pen, c);
                g.DrawLine(pen, c.X, c.Y + c.Height / 2f, c.Right, c.Y + c.Height / 2f);
            }
        }

        var closeAmount = Math.Max(a, item.HoverT);
        var showClose = closeAmount > 0.05f && r.Width > 70f * Sc;
        var textLeft = x + s + 8f * Sc;
        var textRight = r.Right - 8f * Sc - (showClose ? 20f * Sc : 0f);
        if (textRight - textLeft > 10f * Sc)
        {
            using var tb = new SolidBrush(AnimClock.Fade(Mix(Theme.TextDim, Theme.Text, a), alpha));
            g.DrawString(item.Title, Font, tb,
                new RectangleF(textLeft, content.Y, textRight - textLeft, content.Height), Gfx.LeftFmt);
        }

        if (showClose)
        {
            var cr = CloseRect(content);
            if (_hoverClose && item == _hoverItem)
            {
                using var b = new SolidBrush(AnimClock.Fade(Theme.ButtonHover, alpha));
                g.FillEllipse(b, cr);
            }
            Icons.Draw(g, IconKind.Close, RectangleF.Inflate(cr, -3.5f * Sc, -3.5f * Sc),
                AnimClock.Fade(Mix(Theme.TextDim, Theme.Text, a), closeAmount * alpha));
        }
    }

    // ---------- mysz ----------

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var idx = HitTab(e.Location, out var onClose);
        var item = idx >= 0 ? _items[idx] : null;
        var plus = PlusRect().Contains(e.Location);
        var caption = CaptionAt(e.Location);
        if (item != _hoverItem || onClose != _hoverClose || plus != _hoverPlus || caption != _hoverCaption)
        {
            _hoverItem = item;
            _hoverClose = onClose;
            _hoverPlus = plus;
            _hoverCaption = caption;
            AnimClock.Request(this);
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hoverItem = null;
        _hoverClose = false;
        _hoverPlus = false;
        _hoverCaption = -1;
        AnimClock.Request(this);
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        var idx = HitTab(e.Location, out var onClose);
        if (e.Button == MouseButtons.Left)
        {
            var caption = CaptionAt(e.Location);
            if (caption >= 0)
            {
                _pressedCaption = caption;
            }
            else if (idx >= 0)
            {
                if (onClose) TabCloseRequested?.Invoke(idx);
                else TabSelected?.Invoke(idx);
            }
            else if (PlusRect().Contains(e.Location))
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

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        var pressed = _pressedCaption;
        _pressedCaption = -1;
        if (pressed >= 0 && CaptionAt(e.Location) == pressed)
            CaptionClicked?.Invoke((CaptionButton)pressed);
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
