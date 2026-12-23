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
    /// <summary>Własne tło pod kontrolką (np. w oknach dialogowych); gdy null, tło wynika z paska.</summary>
    public Color? Backdrop { get; set; }
    /// <summary>Kontrolka jest częścią górnych pasków okna: w motywie Breezy rysuje na tle promienie światła.</summary>
    public bool BreezeSurface { get; set; }
    /// <summary>Aktualny kolor pigułki pod kontrolką (pole adresu rozjaśnia się pod kursorem).</summary>
    public Color? PillFill { get; set; }

    protected Color BackFill =>
        Backdrop ?? (OnPill ? PillFill ?? _theme.Pill
        : UseTabBack && !_theme.Glass ? _theme.TabActive
        : _theme.Chrome);
    protected virtual void OnThemeChanged()
    {
    }
    protected void Begin(Graphics g)
    {
        Gfx.Smooth(g);
        g.Clear(BackFill);
        PaintSheen(g);
        if (BreezeSurface) BreezeArt.Draw(g, this, _theme);
    }

    /// <summary>
    /// Delikatny połysk „szarego szkła”: jasne światło u góry paska kart, które łagodnie znika w dół.
    /// Tylko motywy z Sheen; pasek narzędzi i zakładek są jednolite, żeby łączyły się z aktywną kartą bez szwu.
    /// </summary>
    private void PaintSheen(Graphics g)
    {
        if (!_theme.Sheen || _theme.Glass || Backdrop != null || OnPill || UseTabBack) return;
        if (Width < 4 || Height < 4) return;
        var rect = new Rectangle(0, 0, Width, Math.Max(2, (int)(Height * 0.8f)));
        using var brush = new LinearGradientBrush(rect, Color.FromArgb(30, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f);
        g.FillRectangle(brush, rect);
    }

    /// <summary>
    /// Rysowanie jest zabezpieczone: wyjątek w trakcie rysowania nie może wydostać się z OnPaint, bo WinForms
    /// zamalowuje wtedy kontrolkę na stałe białym polem z czerwonym krzyżem. Zamiast tego błąd trafia do dziennika,
    /// a kontrolka dostaje chociaż tło paska i odrysuje się przy następnej okazji.
    /// </summary>
    protected sealed override void OnPaint(PaintEventArgs e)
    {
        try
        {
            PaintChrome(e);
        }
        catch (Exception ex)
        {
            ErrorLog.Paint(ex, GetType().Name);
            try { e.Graphics.ResetClip(); e.Graphics.Clear(BackFill); } catch { /* nic więcej nie da się zrobić */ }
        }
    }

    protected abstract void PaintChrome(PaintEventArgs e);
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
    protected override void PaintChrome(PaintEventArgs e)
    {
        var g = e.Graphics;
        Begin(g);
        var r = new RectangleF(1f, 1f, Width - 2f, Height - 2f);
        if (Enabled && _hoverT > 0.01f)
        {
            using var b = new SolidBrush(AnimClock.Fade(Theme.ButtonHover, _hoverT));
            g.FillEllipse(b, r);
            using var ring = new Pen(AnimClock.Fade(Color.FromArgb(80, Theme.Accent), _hoverT), 1.1f * Sc);
            g.DrawEllipse(ring, r);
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
internal sealed class AddressBar : ChromeControl, IAnimated
{
    private AddressMode _mode = AddressMode.Search;
    private float _hoverT, _focusT;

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
            AnimClock.Request(this);
            Invalidate();
            BeginInvoke(new Action(() => Box.SelectAll()));
        };
        Box.LostFocus += (_, _) =>
        {
            AnimClock.Request(this);
            Invalidate();
        };
        foreach (Control c in new Control[] { this, Box, Star, SearchButton })
        {
            c.MouseEnter += (_, _) => AnimClock.Request(this);
            c.MouseLeave += (_, _) => AnimClock.Request(this);
        }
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

    /// <summary>Płynne przejścia obwódki: najechanie (turkusowo-biała) i fokus (akcent + poświata).</summary>
    public bool Step(float dt)
    {
        if (IsDisposed) return false;
        var hover = ClientRectangle.Contains(PointToClient(Cursor.Position));
        var more = AnimClock.Move(ref _hoverT, hover ? 1f : 0f, dt, 0.004f, 13f);
        more |= AnimClock.Move(ref _focusT, Box.Focused ? 1f : 0f, dt, 0.004f, 13f);
        ApplyFill();
        Invalidate();
        return more;
    }

    /// <summary>Kolor wnętrza pigułki: pod kursorem delikatnie jaśnieje (pole tekstowe i przyciski razem z nią).</summary>
    private Color FillNow => Theme.Mix(Theme.Flat(Theme.Pill), Theme.PillHover, _hoverT * (1f - _focusT));

    private void ApplyFill()
    {
        var fill = FillNow;
        if (Box.BackColor.ToArgb() == fill.ToArgb()) return;
        Box.BackColor = fill;
        Star.PillFill = fill;
        SearchButton.PillFill = fill;
        Star.Invalidate();
        SearchButton.Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) AnimClock.Cancel(this);
        base.Dispose(disposing);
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
        Box.BackColor = Theme.Flat(Theme.Pill);
        Box.ForeColor = Theme.Text;
        Star.PillFill = null;
        SearchButton.PillFill = null;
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

    protected override void PaintChrome(PaintEventArgs e)
    {
        var g = e.Graphics;
        Begin(g);

        var inset = 3f * Sc; // miejsce na poświatę
        var rect = new RectangleF(inset, inset, Width - 2f * inset, Height - 2f * inset);
        var radius = Gfx.Rad(rect.Height / 2f);
        using var path = Gfx.Round(rect, radius);
        var f = _focusT;
        var h = _hoverT * (1f - f);

        if (f > 0.01f)
        {
            // miękka poświata w kolorze akcentu (trzy cienkie obrysy o malejącej przezroczystości)
            foreach (var (w, a) in new[] { (6f, 22), (4f, 34), (2.5f, 50) })
            {
                using var glow = new Pen(AnimClock.Fade(Color.FromArgb(a, Theme.Accent), f), w * Sc) { LineJoin = LineJoin.Round };
                g.DrawPath(glow, path);
            }
        }
        else if (h > 0.01f)
        {
            foreach (var (w, a) in new[] { (6f, 18), (3.5f, 34) })
            {
                using var halo = new Pen(AnimClock.Fade(Color.FromArgb(a, Theme.Accent), h), w * Sc) { LineJoin = LineJoin.Round };
                g.DrawPath(halo, path);
            }
        }

        using (var fill = new SolidBrush(FillNow)) g.FillPath(fill, path);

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

        // obwódka: spokojna → turkusowo-biała przy najechaniu → akcent przy fokusie
        var rest = Theme.Dark ? Color.FromArgb(70, 255, 255, 255) : Theme.PillBorder;
        var borderColor = Theme.Mix(Theme.Mix(rest, Theme.HoverBorder, h), Theme.Accent, f);
        using (var border = new Pen(borderColor, (1f + 0.5f * f) * Sc))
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
        BreezeSurface = true;
        var all = new ChromeControl[]
        {
            Back, Forward, Reload, Home, Address, Shield, Downloads, Menu, Profile,
        };
        foreach (var c in all)
        {
            c.UseTabBack = true;
            c.BreezeSurface = true;
        }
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
        // przesunięta kontrolka musi odrysować swój wycinek promieni światła
        foreach (Control c in Controls) c.Invalidate();
    }

    protected override void PaintChrome(PaintEventArgs e) => Begin(e.Graphics);
}

/// <summary>Przycisk okna w pasku kart.</summary>
internal enum CaptionButton { Minimize, Maximize, Close }

/// <summary>
/// Pasek kart wstawiony w miejsce paska tytułu okna: po lewej ikona programu, potem zaokrąglone karty i „+”,
/// po prawej przyciski okna. Puste miejsce służy do przeciągania okna (obsługuje je MainForm przez WM_NCHITTEST).
/// Karty można przeciągać myszą w obie strony (przeciągana karta unosi się i podąża za kursorem), a otwieranie,
/// zamykanie i przesuwanie jest animowane miękką sprężyną. W motywie Breezy co kilka sekund przelatuje podmuch wiatru.
/// </summary>
internal sealed class TabStrip : ChromeControl, IAnimated
{
    public sealed class Item
    {
        public string Title { get; set; } = "Nowa karta";
        public Image? Icon { get; set; }
        public bool Loading { get; set; }
        /// <summary>Karta wewnętrzna (nowa karta, ustawienia): zamiast ikony strony pokazuje ikonę Breezy.</summary>
        public bool UseAppIcon { get; set; }

        // stan animacji (tylko dla paska)
        internal float X, W, Alpha, HoverT, ActiveT, TargetX, TargetW, SpeedX, SpeedW, OffsetY, Lift;
    }

    private const int WmNcHitTest = 0x0084;
    private const int GustFrameMs = 33, GustPauseMs = 8000, GustFirstMs = 1200;
    private const float GustSeconds = 2.8f;

    private readonly List<Item> _items = new();
    private readonly List<Item> _ghosts = new();   // karty, które właśnie się zamykają
    private readonly System.Windows.Forms.Timer _spin = new() { Interval = 70 };
    private readonly System.Windows.Forms.Timer _wind = new() { Interval = GustFirstMs };
    private readonly float[] _captionT = new float[3];
    private int _selected = -1, _angle;
    private Item? _hoverItem;
    private bool _hoverClose, _hoverPlus, _maximized, _windEnabled;
    private int _hoverCaption = -1, _pressedCaption = -1;
    private float _plusT, _gust = -1f;
    private Image? _appIcon;
    private Item? _drag;
    private bool _dragging;
    private float _dragOffset, _downX, _downY, _pullY;
    private string _shape = "semi";
    private int _topGap = 8;
    private string _badge = "";
    private bool _moving;                 // karty są właśnie w ruchu (tekst rysowany bez „przyklejania” do pikseli)

    // kreska akcentu, która przy przełączaniu kart płynnie przesuwa się ze starej karty na nową
    private Item? _markItem;
    private RectangleF _markFrom, _markNow;
    private float _markT = 1f;
    private const float MarkSeconds = 0.26f;

    public event Action<int>? TabSelected;
    public event Action<int>? TabCloseRequested;
    public event Action<int, Point>? TabContext;
    public event Action? NewTabRequested;
    public event Action<int, int>? TabMoved;
    public event Action<CaptionButton>? CaptionClicked;
    /// <summary>Puszczono kartę (po kliknięciu albo przeciąganiu) – teraz można przenieść fokus na stronę.</summary>
    public event Action? PressEnded;

    /// <summary>Lewy przycisk myszy trzyma kartę (wtedy nie przenosimy fokusu, żeby nie przerwać przeciągania).</summary>
    public bool Pressing { get; private set; }

    public TabStrip()
    {
        BreezeSurface = true;
        _spin.Tick += (_, _) =>
        {
            _angle = (_angle + 30) % 360;
            if (_items.Any(i => i.Loading)) Invalidate();
            else _spin.Stop();
        };
        _wind.Tick += (_, _) => WindTick();
    }

    public int Count => _items.Count;

    public int SelectedIndex
    {
        get => _selected;
        set
        {
            _selected = value;
            FollowSelection();
            AnimClock.Request(this);
            Invalidate();
        }
    }

    /// <summary>Krótki napis po prawej stronie paska (np. „Prywatne” w oknie prywatnym).</summary>
    public string Badge
    {
        get => _badge;
        set
        {
            if (_badge == value) return;
            _badge = value;
            ComputeTargets(true);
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

    /// <summary>Kształt kart: semi (półokrągłe), pill (okrągłe, jak pigułki), square (prostokątne).</summary>
    public string Shape
    {
        get => _shape;
        set
        {
            if (_shape == value) return;
            _shape = value;
            _markT = 1f;
            ComputeTargets(true);
            Invalidate();
        }
    }

    /// <summary>Odstęp kart od górnej krawędzi okna w pikselach (bez skalowania DPI).</summary>
    public int TopGap
    {
        get => _topGap;
        set
        {
            var v = Math.Clamp(value, 0, 14);
            if (_topGap == v) return;
            _topGap = v;
            ComputeTargets(true);
            Invalidate();
        }
    }

    /// <summary>Delikatny wiatr na pasku (włącza go MainForm tylko w motywie Breezy i w aktywnym oknie).</summary>
    public bool Wind
    {
        get => _windEnabled;
        set
        {
            if (_windEnabled == value) return;
            _windEnabled = value;
            _gust = -1f;
            _wind.Stop();
            if (value)
            {
                _wind.Interval = GustFirstMs;
                _wind.Start();
            }
            Invalidate();
        }
    }

    /// <summary>Wysokość paska potrzebna na kartę o wygodnej wysokości i wybrany odstęp od góry.</summary>
    public int PreferredHeight => (int)Math.Round((_topGap + 44) * Sc);

    private bool IsPill => _shape == "pill";
    private bool IsSquare => _shape == "square";
    /// <summary>Promień górnych rogów karty (pigułka ma promień równy połowie wysokości).</summary>
    private float TabRadius => IsSquare ? 0f : IsPill ? Math.Max(1f, (Height - TabTop - 8f * Sc) / 2f) : 11f * Sc;
    private float FlareSize => IsSquare || IsPill || Theme.Glass ? 0f : 7f * Sc;
    private float BadgeWidth => _badge.Length > 0 ? 92f * Sc : 0f;

    public void Insert(int index, Item item)
    {
        var previous = index > 0 && index - 1 < _items.Count ? _items[index - 1] : null;
        _items.Insert(index, item);
        ComputeTargets(false);
        item.SpeedX = item.SpeedW = 0f;
        if (AnimClock.Enabled)
        {
            // nowa karta wysuwa się zza sąsiada: rośnie, pojawia się i lekko unosi od dołu
            item.X = previous != null ? previous.X + previous.W + TabGap : item.TargetX;
            item.W = item.TargetW * 0.2f;
            item.Alpha = 0f;
        }
        else
        {
            item.X = item.TargetX;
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
        if (_drag == item) EndPress();
        _hoverClose = false;
        item.SpeedW = 0f;
        item.Lift = 0f;
        if (AnimClock.Enabled && item.W > 2f) _ghosts.Add(item);   // ikonę zwolni dopiero koniec animacji zamykania
        else ReleaseIcon(item);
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
            _wind.Dispose();
            ClearGhosts();
        }
        base.Dispose(disposing);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ComputeTargets(true);
    }

    // ---------- układ ----------

    private float TabsLeft => 46f * Sc;
    private float CaptionWidth => 46f * Sc;
    private float TabTop => _topGap * Sc;
    private float PlusSize => 32f * Sc;
    private float TabGap => (IsSquare ? 2f : 6f) * Sc;

    private float TabWidth()
    {
        if (_items.Count == 0) return 0f;
        var avail = Width - TabsLeft - 3f * CaptionWidth - PlusSize - 50f * Sc - BadgeWidth;
        return Math.Clamp(avail / _items.Count - TabGap, 40f * Sc, 268f * Sc);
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
            x += w + TabGap;
            if (snap)
            {
                item.X = item.TargetX;
                item.W = item.TargetW;
                item.Alpha = 1f;
                item.SpeedX = item.SpeedW = item.OffsetY = 0f;
            }
        }
        if (snap) ClearGhosts();
    }

    /// <summary>
    /// Ikona strony należy do paska od chwili usunięcia karty. Zamykana karta jest jeszcze przez ułamek sekundy
    /// rysowana jako „duch”, więc zwolnienie ikony od razu (jak w 1.1.1) kończyło się błędem „Parameter is not valid”.
    /// </summary>
    private static void ReleaseIcon(Item item)
    {
        var icon = item.Icon;
        item.Icon = null;
        try { icon?.Dispose(); } catch { /* już zwolniona */ }
    }

    private void ClearGhosts()
    {
        foreach (var ghost in _ghosts) ReleaseIcon(ghost);
        _ghosts.Clear();
    }

    private RectangleF TabRect(Item item) =>
        new(item.X, TabTop, Math.Max(0f, item.W), Height - TabTop);

    /// <summary>Miejsce na ikonę, tytuł i krzyżyk (w pigułce – dokładnie wnętrze pigułki).</summary>
    private RectangleF Content(RectangleF tab) => IsPill
        ? Card(tab)
        : new RectangleF(tab.X, tab.Y, tab.Width, tab.Height - 4f * Sc);

    /// <summary>„Wisząca” postać karty: pigułka oraz karta uniesiona podczas przeciągania.</summary>
    private RectangleF Card(RectangleF tab) => new(tab.X, tab.Y + 2f * Sc, tab.Width, tab.Height - 8f * Sc);

    private RectangleF PlusRect()
    {
        var x = TabsLeft;
        if (_dragging && _items.Count > 0) x = _items[^1].TargetX + _items[^1].TargetW + 6f * Sc;
        else if (_items.Count > 0) x = _items[^1].X + _items[^1].W + 6f * Sc;
        x = Math.Min(x, Width - 3f * CaptionWidth - PlusSize - 6f * Sc - BadgeWidth);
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
        var d = Math.Max(1f, Math.Min(radius * 2f, Math.Min(r.Width, r.Height * 2f)));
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
            var held = _dragging && it == _drag;
            if (!held)
            {
                busy |= AnimClock.Spring(ref it.X, ref it.SpeedX, it.TargetX, dt);
                busy |= AnimClock.Move(ref it.OffsetY, 0f, dt, 0.3f, 16f);
            }
            else
            {
                // w poziomie karta jest przyklejona do kursora, w pionie dogania go miękko
                busy |= AnimClock.Move(ref it.OffsetY, _pullY, dt, 0.2f, 30f);
            }
            busy |= AnimClock.Spring(ref it.W, ref it.SpeedW, it.TargetW, dt);
            busy |= AnimClock.Move(ref it.Alpha, 1f, dt, 0.004f, 12f);
            busy |= AnimClock.Move(ref it.HoverT, it == _hoverItem ? 1f : 0f, dt, 0.004f, 15f);
            busy |= AnimClock.Move(ref it.ActiveT, i == _selected ? 1f : 0f, dt, 0.004f, 15f);
            busy |= AnimClock.Move(ref it.Lift, held ? 1f : 0f, dt);
        }

        for (var i = _ghosts.Count - 1; i >= 0; i--)
        {
            var g = _ghosts[i];
            AnimClock.Spring(ref g.W, ref g.SpeedW, 0f, dt);
            AnimClock.Move(ref g.Alpha, 0f, dt, 0.004f, 13f);
            AnimClock.Move(ref g.HoverT, 0f, dt);
            if (g.W <= 1.5f || g.Alpha <= 0.02f)
            {
                ReleaseIcon(g);
                _ghosts.RemoveAt(i);
            }
            else busy = true;
        }

        for (var i = 0; i < 3; i++)
            busy |= AnimClock.Move(ref _captionT[i], _hoverCaption == i ? 1f : 0f, dt);
        busy |= AnimClock.Move(ref _plusT, _hoverPlus ? 1f : 0f, dt);

        if (_markT < 1f)
        {
            _markT = AnimClock.Enabled ? Math.Min(1f, _markT + dt / MarkSeconds) : 1f;
            busy = true;
        }

        _moving = busy;
        Invalidate();
        Update();          // klatka rysowana od razu, nie „przy okazji” – ruch jest równiejszy
        return busy;
    }

    /// <summary>Po zmianie zaznaczonej karty kreska akcentu startuje tam, gdzie właśnie jest.</summary>
    private void FollowSelection()
    {
        var item = _selected >= 0 && _selected < _items.Count ? _items[_selected] : null;
        if (ReferenceEquals(item, _markItem)) return;
        _markItem = item;
        _markFrom = _markNow;
        _markT = _markNow.IsEmpty || !AnimClock.Enabled ? 1f : 0f;
    }

    private void WindTick()
    {
        if (!AnimClock.Enabled)
        {
            _gust = -1f;
            _wind.Interval = GustPauseMs;
            return;
        }
        if (_gust < 0f)
        {
            _gust = 0f;
            _wind.Interval = GustFrameMs;
        }
        else
        {
            _gust += GustFrameMs / 1000f / GustSeconds;
            if (_gust >= 1f)
            {
                _gust = -1f;
                _wind.Interval = GustPauseMs;
            }
        }
        Invalidate();
    }

    // ---------- rysowanie ----------

    /// <summary>Podmuch wiatru: trzy cienkie, faliste smugi przelatujące za kartami.</summary>
    private void DrawWind(Graphics g)
    {
        if (_gust < 0f || !Theme.Breeze || Width < 100) return;
        var strength = MathF.Sin(MathF.PI * _gust);
        var ink = Theme.Dark ? Color.FromArgb(214, 255, 248) : Color.White;
        var lines = new (float Y, float Length, float Shift, float Alpha, float Wave)[]
        {
            (0.24f, 260f, 0f, 90f, 6f), (0.52f, 360f, -110f, 62f, -7f), (0.80f, 210f, -50f, 52f, 5f),
        };
        foreach (var line in lines)
        {
            var length = line.Length * Sc;
            var x = -length + (Width + length * 1.5f) * _gust + line.Shift * Sc;
            var y = Height * line.Y;
            var alpha = (int)Math.Min(255f, line.Alpha * strength * (Theme.Dark ? 1f : 2.6f));
            if (alpha < 2) continue;
            var box = new RectangleF(x - 2f, y - 14f * Sc, length + 4f, 28f * Sc);
            using var brush = new LinearGradientBrush(box, Color.Transparent, Color.Transparent, 0f);
            brush.InterpolationColors = new ColorBlend
            {
                Colors = new[] { Color.FromArgb(0, ink), Color.FromArgb(alpha, ink), Color.FromArgb(0, ink) },
                Positions = new[] { 0f, 0.68f, 1f },
            };
            using var pen = new Pen(brush, 1.5f * Sc) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            var wave = line.Wave * Sc;
            g.DrawBezier(pen, x, y, x + length * 0.33f, y - wave, x + length * 0.66f, y + wave, x + length, y);
        }
    }

    protected override void PaintChrome(PaintEventArgs e)
    {
        var g = e.Graphics;
        Begin(g);
        DrawWind(g);

        if (_moving) g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;

        foreach (var ghost in _ghosts) DrawTab(g, ghost, false);

        // najpierw karty nieaktywne, aktywna na końcu (żeby leżała na wierzchu), przeciągana nad wszystkimi
        var held = _dragging ? _drag : null;
        for (var i = 0; i < _items.Count; i++)
        {
            if (i != _selected && _items[i] != held) DrawTab(g, _items[i], i + 1 < _items.Count && i + 1 != _selected);
        }
        if (_selected >= 0 && _selected < _items.Count && _items[_selected] != held) DrawTab(g, _items[_selected], false);

        if (held == null) DrawMark(g);

        var plus = PlusRect();
        if (_plusT > 0.01f)
        {
            using var plusPath = Gfx.Round(plus, IsSquare ? 0f : plus.Height / 2f);
            using var b = new SolidBrush(AnimClock.Fade(Theme.ButtonHover, _plusT));
            g.FillPath(b, plusPath);
            using var ring = new Pen(AnimClock.Fade(Color.FromArgb(90, Theme.Accent), _plusT), 1.2f * Sc);
            g.DrawPath(ring, plusPath);
        }
        Icons.Draw(g, IconKind.Plus, RectangleF.Inflate(plus, -7f * Sc, -7f * Sc), Theme.Text);

        if (_appIcon != null)
        {
            var ir = IconRect();
            g.DrawImage(_appIcon, ir);
        }

        if (held != null)
        {
            DrawTab(g, held, false);
            DrawMark(g);
        }

        DrawBadge(g);
        DrawCaptionButtons(g);
    }

    /// <summary>
    /// Kreska akcentu pod/nad aktywną kartą. Stoi przy karcie (także podczas przeciągania i zmiany szerokości),
    /// a przy przełączaniu płynnie przejeżdża ze starej karty na nową.
    /// </summary>
    private void DrawMark(Graphics g)
    {
        if (_selected < 0 || _selected >= _items.Count) return;
        var item = _items[_selected];
        var r = TabRect(item);
        if (r.Width < 36f * Sc) return;

        var dy = item.OffsetY + (1f - item.Alpha) * 9f * Sc;
        RectangleF target;
        if (IsPill)
        {
            var w = Math.Min(22f * Sc, r.Width * 0.3f);
            target = new RectangleF(r.X + (r.Width - w) / 2f, Card(r).Bottom - 4f * Sc + dy, w, 2.4f * Sc);
        }
        else
        {
            var inset = IsSquare ? 1f * Sc : 14f * Sc;
            var top = (item.Lift > 0.35f ? Card(r).Y : r.Y) + (IsSquare ? 0.2f : 0.8f) * Sc;
            target = new RectangleF(r.X + inset, top + dy, r.Width - 2f * inset, 2.4f * Sc);
        }

        if (_markT < 1f && !_markFrom.IsEmpty)
        {
            var t = _markT < 0.5f ? 4f * _markT * _markT * _markT : 1f - MathF.Pow(-2f * _markT + 2f, 3f) / 2f;
            target = new RectangleF(
                _markFrom.X + (target.X - _markFrom.X) * t, _markFrom.Y + (target.Y - _markFrom.Y) * t,
                _markFrom.Width + (target.Width - _markFrom.Width) * t, target.Height);
        }
        _markNow = target;

        using var path = Gfx.Round(target, IsSquare ? 0f : target.Height / 2f);
        using var brush = new SolidBrush(AnimClock.Fade(Theme.Accent, item.Alpha));
        g.FillPath(brush, path);
    }

    private void DrawBadge(Graphics g)
    {
        if (_badge.Length == 0) return;
        var h = 24f * Sc;
        var rect = new RectangleF(Width - 3f * CaptionWidth - BadgeWidth, TabTop + (Height - TabTop - h) / 2f - 2f * Sc,
            BadgeWidth - 8f * Sc, h);
        using var path = Gfx.Round(rect, h / 2f);
        using var fill = new SolidBrush(Color.FromArgb(70, Theme.Accent));
        g.FillPath(fill, path);
        using var edge = new Pen(Color.FromArgb(160, Theme.Accent), 1f);
        g.DrawPath(edge, path);
        using var tb = new SolidBrush(Theme.Text);
        g.DrawString(_badge, UiFonts.Small, tb, rect, Gfx.CenterFmt);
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

        // przesunięcie w pionie: karta pojawiająca się lub znikająca podjeżdża od dołu, przeciągana idzie za myszą
        var dy = item.OffsetY + (1f - item.Alpha) * 9f * Sc;
        var state = g.Save();
        g.TranslateTransform(0f, dy);
        if (item.Lift > 0.01f)
        {
            // przeciągana karta leciutko rośnie („unosi się”)
            var scale = 1f + 0.025f * item.Lift;
            var cx = r.X + r.Width / 2f;
            var cy = r.Y + r.Height / 2f;
            g.TranslateTransform(cx, cy);
            g.ScaleTransform(scale, scale);
            g.TranslateTransform(-cx, -cy);
        }
        try
        {
            PaintTab(g, item, r, dy, separatorAfter);
        }
        finally
        {
            g.Restore(state);
        }
    }

    private void PaintTab(Graphics g, Item item, RectangleF r, float dy, bool separatorAfter)
    {
        var content = Content(r);
        var a = item.ActiveT;
        var h = item.HoverT * (1f - a);
        var alpha = item.Alpha;
        var lift = item.Lift;
        var radius = TabRadius;
        var card = Card(r);

        if (lift > 0.02f)
        {
            // miękki cień pod uniesioną kartą
            for (var i = 3; i >= 1; i--)
            {
                var shadowRect = RectangleF.Inflate(card, i * 1.6f * Sc, i * 1.2f * Sc);
                shadowRect.Offset(0f, 2f * Sc);
                using var shadowPath = Gfx.Round(shadowRect, radius + i * Sc);
                using var shadow = new SolidBrush(Color.FromArgb((int)(20f * lift), 0, 0, 0));
                g.FillPath(shadow, shadowPath);
            }
        }

        if (a > 0.01f)
        {
            var floating = IsPill || lift > 0.35f;
            using var path = floating ? Gfx.Round(card, radius)
                : IsSquare ? Gfx.Round(r, 0f)
                : TabPath(r, radius, FlareSize);
            using var fill = new SolidBrush(AnimClock.Fade(Theme.TabActive, a * alpha));
            g.FillPath(fill, path);
            if (a * alpha > 0.9f && Theme.Breeze)
            {
                // te same promienie światła co na pasku narzędzi – karta łączy się z nim bez szwu
                var clip = g.Save();
                g.SetClip(path, CombineMode.Intersect);
                BreezeArt.Draw(g, this, Theme, dy);
                g.Restore(clip);
            }
            if (Theme.Sheen)
            {
                // jasny połysk szkła u góry aktywnej karty
                var shineState = g.Save();
                g.SetClip(new RectangleF(r.X, r.Y, r.Width, r.Height * 0.45f), CombineMode.Intersect);
                using var shine = new SolidBrush(AnimClock.Fade(Color.FromArgb(22, 255, 255, 255), a * alpha));
                g.FillPath(shine, path);
                g.Restore(shineState);
            }
            if (IsPill)
            {
                // pigułka nie łączy się z paskiem, więc dostaje cienką szklaną obwódkę
                using var rim = new Pen(AnimClock.Fade(Color.FromArgb(110, Theme.Accent), a * alpha), 1f);
                g.DrawPath(rim, path);
            }
        }
        if (h > 0.01f)
        {
            var hr = IsPill ? card : new RectangleF(r.X, r.Y, r.Width, r.Height - 6f * Sc);
            using var path = Gfx.Round(hr, IsSquare ? 0f : IsPill ? radius : 10f * Sc);
            using var fill = new SolidBrush(AnimClock.Fade(Theme.TabHover, h * alpha));
            g.FillPath(fill, path);
            // delikatna poświata i cienka turkusowo-biała obwódka przy najechaniu
            using var halo = new Pen(AnimClock.Fade(Color.FromArgb(34, Theme.Accent), h * alpha), 3.4f * Sc) { LineJoin = LineJoin.Round };
            g.DrawPath(halo, path);
            using var edge = new Pen(AnimClock.Fade(Color.FromArgb(140, Theme.HoverBorder), h * alpha), 1f);
            g.DrawPath(edge, path);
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
            else if (item.UseAppIcon && _appIcon != null)
            {
                // nowa karta i ustawienia: ikona Breezy (nigdy kółko z kreską)
                try { DrawImageAlpha(g, _appIcon, icon, alpha); }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.Runtime.InteropServices.ExternalException) { }
            }
            else if (item.Icon != null)
            {
                try
                {
                    DrawImageAlpha(g, item.Icon, icon, alpha);
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.Runtime.InteropServices.ExternalException)
                {
                    item.Icon = null; // uszkodzona lub zwolniona ikona: karta zostaje bez ikony
                }
            }
            // strona bez ikony (jeszcze się ładuje albo jej nie ma): miejsce zostaje puste, ikona pojawi się po załadowaniu
        }

        var closeAmount = Math.Max(a, item.HoverT);
        var showClose = closeAmount > 0.05f && r.Width > 70f * Sc;
        var textLeft = x + s + 8f * Sc;
        var textRight = r.Right - 8f * Sc - (showClose ? 20f * Sc : 0f);
        if (textRight - textLeft > 10f * Sc)
        {
            using var tb = new SolidBrush(AnimClock.Fade(Mix(Theme.TextDim, Theme.Text, a), alpha));
            g.DrawString(item.Title, UiFonts.For(item.Title, a > 0.5f ? UiFonts.TabActive : UiFonts.Tab), tb,
                new RectangleF(textLeft, content.Y, textRight - textLeft, content.Height), Gfx.LeftFmt);
        }

        if (showClose)
        {
            var cr = CloseRect(content);
            if (_hoverClose && item == _hoverItem)
            {
                using var b = new SolidBrush(AnimClock.Fade(Theme.ButtonHover, alpha));
                using var closePath = Gfx.Round(cr, IsSquare ? 0f : cr.Height / 2f);
                g.FillPath(b, closePath);
            }
            Icons.Draw(g, IconKind.Close, RectangleF.Inflate(cr, -3.5f * Sc, -3.5f * Sc),
                AnimClock.Fade(Mix(Theme.TextDim, Theme.Text, a), closeAmount * alpha));
        }
    }

    // ---------- mysz ----------

    private void DragTo(Point mouse)
    {
        if (_drag == null) return;
        var from = _items.IndexOf(_drag);
        if (from < 0 || _items.Count == 0) return;

        var slot = TabWidth() + TabGap;                  // szerokość jednego miejsca na pasku (karta + odstęp)
        var minX = TabsLeft;
        var maxX = TabsLeft + slot * (_items.Count - 1); // ostatnie miejsce
        _drag.X = Math.Clamp(mouse.X - _dragOffset, minX, maxX);
        _drag.SpeedX = 0f;
        // w pionie karta też idzie za kursorem, ale miękko i tylko w granicach paska
        var pull = 14f * Sc * MathF.Tanh((mouse.Y - _downY) / (30f * Sc));
        _pullY = Math.Max(pull, -TabTop);
        if (!AnimClock.Enabled) _drag.OffsetY = _pullY;

        // Zasada: gdy przeciągana karta wejdzie na sąsiednią i minie jej środek (czyli przesunie się o ponad pół miejsca),
        // karty zamieniają się miejscami. Mały zapas (hysteresis) nie pozwala im migotać tam i z powrotem na granicy.
        var rel = (_drag.X - TabsLeft) / Math.Max(1f, slot);   // pozycja w „miejscach” (0 = pierwsze)
        var to = from;
        const float hyst = 0.06f;
        while (to < _items.Count - 1 && rel > to + 0.5f + hyst) to++;
        while (to > 0 && rel < to - 0.5f - hyst) to--;

        if (to != from)
        {
            var selectedItem = _selected >= 0 && _selected < _items.Count ? _items[_selected] : null;
            var keepX = _drag.X;
            _items.RemoveAt(from);
            _items.Insert(to, _drag);
            _selected = selectedItem == null ? -1 : _items.IndexOf(selectedItem);
            ComputeTargets(false);   // sąsiedzi dostają nowe miejsca i płynnie się do nich przesuwają
            _drag.X = keepX;         // przeciągana karta nadal podąża za myszą
            TabMoved?.Invoke(from, to);
        }
        AnimClock.Request(this);
        Invalidate();
    }

    /// <summary>Puszczenie karty: wskakuje płynnie na swoje miejsce.</summary>
    private void EndPress()
    {
        if (!Pressing && _drag == null) return;
        _drag = null;
        _dragging = false;
        _pullY = 0f;
        Pressing = false;
        AnimClock.Request(this);
        Invalidate();
        PressEnded?.Invoke();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (_drag != null)
        {
            if ((e.Button & MouseButtons.Left) == 0)
            {
                EndPress(); // przycisk puszczono poza paskiem i zdarzenie nie dotarło
            }
            else
            {
                if (!_dragging && (Math.Abs(e.X - _downX) > 5f * Sc || Math.Abs(e.Y - _downY) > 5f * Sc)) _dragging = true;
                if (_dragging) DragTo(e.Location);
                return;
            }
        }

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
                if (onClose)
                {
                    TabCloseRequested?.Invoke(idx);
                }
                else
                {
                    var item = _items[idx];
                    Pressing = true;
                    TabSelected?.Invoke(idx);
                    if (_items.Contains(item))
                    {
                        _drag = item;
                        _dragging = false;
                        _downX = e.X;
                        _downY = e.Y;
                        _dragOffset = e.X - item.X;
                        Capture = true; // przełączenie karty nie może „zgubić” myszy w trakcie przeciągania
                    }
                    else
                    {
                        EndPress();
                    }
                }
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
        EndPress();
        var pressed = _pressedCaption;
        _pressedCaption = -1;
        if (pressed >= 0 && CaptionAt(e.Location) == pressed)
            CaptionClicked?.Invoke((CaptionButton)pressed);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (_drag != null && !Capture) EndPress();
    }
}

/// <summary>Jedna pozycja paska zakładek: zakładka na pasku, folder albo „Inne zakładki”.</summary>
internal sealed class BarEntry
{
    public Bookmark? Bookmark { get; init; }
    public string? Folder { get; init; }
    public string Key => Bookmark != null ? "b:" + Bookmark.Url : "f:" + Folder;
}

/// <summary>
/// Pasek zakładek: półokrągłe „pigułki” z ikonami stron, foldery i „Inne zakładki”, płynne podświetlenie,
/// zmiana kolejności przeciąganiem oraz upuszczanie na pasek linków (np. z paska adresu lub strony).
/// </summary>
internal sealed class BookmarkBar : ChromeControl, IAnimated
{
    private BookmarkStore? _store;
    private readonly List<(RectangleF Rect, BarEntry Entry)> _hits = new();
    private readonly Dictionary<string, float> _hoverT = new();
    private RectangleF _overflowRect = RectangleF.Empty;
    private List<BarEntry> _overflowEntries = new();
    private string? _hoverKey;
    private bool _hoverOverflow;

    // przeciąganie zakładki
    private Bookmark? _press;
    private Point _pressPoint;
    private bool _dragging;
    private Bookmark? _dropBefore;
    private bool _dropAtEnd;
    private string? _dropFolder;
    private float _dropX = -1f;

    public event Action<Bookmark, bool>? Opened;
    public event Action<Bookmark, Point>? ContextRequested;
    public event Action<string, Point>? FolderRequested;
    public event Action<string, Point>? FolderContextRequested;
    public event Action<List<BarEntry>, Point>? OverflowRequested;
    public event Action<string>? UrlDropped;
    public event Action<Bookmark, string>? DroppedOnFolder;

    public BookmarkBar()
    {
        UseTabBack = true;
        BreezeSurface = true;
        AllowDrop = true;
    }

    public void Bind(BookmarkStore store)
    {
        _store = store;
        store.Changed += Redraw;
        IconCache.Saved += () => { if (!IsDisposed) BeginInvoke(new Action(Redraw)); };
    }

    private void Redraw() => Invalidate();

    protected override void Dispose(bool disposing)
    {
        if (disposing) AnimClock.Cancel(this);
        base.Dispose(disposing);
    }

    /// <summary>Kolejność na pasku: zakładki bez folderu i foldery (w kolejności pierwszej zakładki), a na końcu „Inne zakładki”.</summary>
    private List<BarEntry> BuildEntries()
    {
        var list = new List<BarEntry>();
        var seen = new HashSet<string>();
        var hasOther = false;
        foreach (var bm in _store?.Items ?? new List<Bookmark>())
        {
            if (bm.Folder.Length == 0) list.Add(new BarEntry { Bookmark = bm });
            else if (bm.Folder == BookmarkStore.OtherFolder) hasOther = true;
            else if (seen.Add(bm.Folder)) list.Add(new BarEntry { Folder = bm.Folder });
        }
        if (hasOther) list.Add(new BarEntry { Folder = BookmarkStore.OtherFolder });
        return list;
    }

    // ---------- animacja podświetlenia ----------

    public bool Step(float dt)
    {
        if (IsDisposed) return false;
        var busy = false;
        foreach (var key in _hoverT.Keys.ToList())
        {
            var v = _hoverT[key];
            busy |= AnimClock.Move(ref v, key == _hoverKey ? 1f : 0f, dt, 0.004f, 14f);
            if (v <= 0.001f && key != _hoverKey) _hoverT.Remove(key);
            else _hoverT[key] = v;
        }
        Invalidate();
        return busy;
    }

    private float HoverOf(string key) => _hoverT.TryGetValue(key, out var v) ? v : 0f;

    private void SetHover(string? key, bool overflow)
    {
        if (key == _hoverKey && overflow == _hoverOverflow) return;
        _hoverKey = key;
        _hoverOverflow = overflow;
        if (key != null && !_hoverT.ContainsKey(key)) _hoverT[key] = 0f;
        AnimClock.Request(this);
        Invalidate();
    }

    // ---------- rysowanie ----------

    private void DrawChip(Graphics g, RectangleF rect, float t, bool dimmed)
    {
        using var path = Gfx.Round(rect, Gfx.Rad(rect.Height / 2f));
        using var baseFill = new SolidBrush(Theme.Chip);
        g.FillPath(baseFill, path);
        if (t > 0.01f)
        {
            using var hover = new SolidBrush(AnimClock.Fade(Theme.ChipHover, t));
            g.FillPath(hover, path);
            using var glow = new Pen(AnimClock.Fade(Color.FromArgb(90, Theme.Accent), t), 1.1f * Sc);
            g.DrawPath(glow, path);
        }
        if (dimmed)
        {
            using var veil = new SolidBrush(Color.FromArgb(120, BackFill));
            g.FillPath(veil, path);
        }
    }

    private void DrawSiteIcon(Graphics g, RectangleF dot, string url, string text)
    {
        var icon = IconCache.Get(url);
        if (icon != null)
        {
            try
            {
                g.DrawImage(icon, dot);
                return;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                // uszkodzona ikona: rysujemy literę
            }
        }
        using var db = new SolidBrush(Gfx.ColorFor(text));
        g.FillEllipse(db, dot);
        g.DrawString(text.Trim().Length > 0 ? text.Trim()[..1].ToUpperInvariant() : "?", UiFonts.BookmarkInitial,
            Brushes.White, dot, Gfx.CenterFmt);
    }

    protected override void PaintChrome(PaintEventArgs e)
    {
        var g = e.Graphics;
        Begin(g);

        _hits.Clear();
        _overflowRect = RectangleF.Empty;
        _overflowEntries = new List<BarEntry>();

        var font = UiFonts.Bookmark;
        var entries = BuildEntries();
        if (entries.Count == 0)
        {
            using var hint = new SolidBrush(Theme.TextDim);
            g.DrawString("Kliknij gwiazdkę w pasku adresu (Ctrl+D) albo przeciągnij tu link, aby dodać zakładkę.", font, hint,
                new RectangleF(14f * Sc, 0, Width - 28f * Sc, Height), Gfx.LeftFmt);
            return;
        }

        var h = Height - 10f * Sc;
        var y = 5f * Sc;
        var x = 12f * Sc;
        var reserve = 36f * Sc;
        _dropX = -1f;

        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var isFolder = entry.Folder != null;
            var text = isFolder ? entry.Folder! : string.IsNullOrWhiteSpace(entry.Bookmark!.Title) ? entry.Bookmark.Url : entry.Bookmark.Title;
            var textFont = UiFonts.For(text, font);
            var tw = g.MeasureString(text, textFont).Width;
            var w = Math.Min(180f * Sc, 14f * Sc + 16f * Sc + 8f * Sc + tw + (isFolder ? 14f * Sc : 6f * Sc));
            var needsReserve = i < entries.Count - 1;
            if (x + w > Width - 10f * Sc - (needsReserve ? reserve : 0f))
            {
                _overflowEntries = entries.Skip(i).ToList();
                break;
            }

            var rect = new RectangleF(x, y, w, h);
            _hits.Add((rect, entry));

            var dimmed = _dragging && entry.Bookmark == _press;
            var dropTarget = _dragging && isFolder && _dropFolder == entry.Folder;
            DrawChip(g, rect, Math.Max(HoverOf(entry.Key), dropTarget ? 1f : 0f), dimmed);

            var dot = new RectangleF(rect.X + 8f * Sc, rect.Y + (h - 16f * Sc) / 2f, 16f * Sc, 16f * Sc);
            if (isFolder) Icons.Draw(g, IconKind.Folder, dot, Theme.Accent);
            else DrawSiteIcon(g, dot, entry.Bookmark!.Url, text);

            using (var tb = new SolidBrush(Theme.Text))
                g.DrawString(text, textFont, tb,
                    new RectangleF(dot.Right + 7f * Sc, rect.Y, rect.Right - dot.Right - (isFolder ? 20f : 12f) * Sc, h), Gfx.LeftFmt);
            if (isFolder)
            {
                using var pen = new Pen(Theme.TextDim, 1.4f * Sc) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                var cx = rect.Right - 12f * Sc;
                var cy = rect.Y + h / 2f;
                g.DrawLines(pen, new[] { new PointF(cx - 3f * Sc, cy - 1.5f * Sc), new PointF(cx, cy + 1.5f * Sc), new PointF(cx + 3f * Sc, cy - 1.5f * Sc) });
            }

            // znacznik miejsca, w które wpadnie przeciągana zakładka
            if (_dragging && _dropFolder == null && !isFolder && entry.Bookmark == _dropBefore && _dropBefore != _press)
                _dropX = rect.X - 3f * Sc;

            x += w + 6f * Sc;
        }

        if (_dragging && _dropFolder == null && _dropAtEnd) _dropX = x - 3f * Sc;
        if (_dropX >= 0f)
        {
            using var pen = new Pen(Theme.Accent, 2.5f * Sc) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(pen, _dropX, y + 3f * Sc, _dropX, y + h - 3f * Sc);
        }

        if (_overflowEntries.Count > 0)
        {
            _overflowRect = new RectangleF(x, y, 32f * Sc, h);
            using var path = Gfx.Round(_overflowRect, Gfx.Rad(h / 2f));
            using var fill = new SolidBrush(_hoverOverflow ? Theme.ChipHover : Theme.Chip);
            g.FillPath(fill, path);
            using var tb = new SolidBrush(Theme.Text);
            g.DrawString("»", UiFonts.UiBold, tb, _overflowRect, Gfx.CenterFmt);
        }
    }

    // ---------- mysz ----------

    private int HitIndex(Point p)
    {
        for (var i = 0; i < _hits.Count; i++)
        {
            if (_hits[i].Rect.Contains(p)) return i;
        }
        return -1;
    }

    private void UpdateDropTarget(Point p)
    {
        _dropFolder = null;
        _dropBefore = null;
        _dropAtEnd = false;

        var idx = HitIndex(p);
        if (idx >= 0 && _hits[idx].Entry.Folder != null)
        {
            _dropFolder = _hits[idx].Entry.Folder;
            return;
        }
        foreach (var (rect, entry) in _hits)
        {
            if (entry.Bookmark == null) continue;
            if (p.X < rect.X + rect.Width / 2f)
            {
                _dropBefore = entry.Bookmark;
                return;
            }
        }
        _dropAtEnd = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (_press != null && (e.Button & MouseButtons.Left) != 0)
        {
            if (!_dragging && (Math.Abs(e.X - _pressPoint.X) > 6 * Sc || Math.Abs(e.Y - _pressPoint.Y) > 6 * Sc))
                _dragging = true;
            if (_dragging)
            {
                UpdateDropTarget(e.Location);
                Cursor = Cursors.SizeWE;
                Invalidate();
                return;
            }
        }

        var idx = HitIndex(e.Location);
        var over = !_overflowRect.IsEmpty && _overflowRect.Contains(e.Location);
        SetHover(idx >= 0 ? _hits[idx].Entry.Key : null, over);
        Cursor = idx >= 0 || over ? Cursors.Hand : Cursors.Default;
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (!_dragging) SetHover(null, false);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        var idx = HitIndex(e.Location);
        if (idx >= 0)
        {
            var entry = _hits[idx].Entry;
            if (entry.Bookmark != null)
            {
                if (e.Button == MouseButtons.Left)
                {
                    _press = entry.Bookmark;
                    _pressPoint = e.Location;
                    _dragging = false;
                }
                else if (e.Button == MouseButtons.Middle) Opened?.Invoke(entry.Bookmark, true);
                else if (e.Button == MouseButtons.Right) ContextRequested?.Invoke(entry.Bookmark, PointToScreen(e.Location));
            }
            else if (entry.Folder != null)
            {
                var at = PointToScreen(new Point((int)_hits[idx].Rect.X, Height));
                if (e.Button == MouseButtons.Left) FolderRequested?.Invoke(entry.Folder, at);
                else if (e.Button == MouseButtons.Right) FolderContextRequested?.Invoke(entry.Folder, PointToScreen(e.Location));
            }
        }
        else if (e.Button == MouseButtons.Left && !_overflowRect.IsEmpty && _overflowRect.Contains(e.Location))
        {
            OverflowRequested?.Invoke(_overflowEntries, PointToScreen(new Point((int)_overflowRect.X, Height)));
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || _press == null) return;

        var pressed = _press;
        var wasDragging = _dragging;
        var dropBefore = _dropBefore;
        var dropFolder = _dropFolder;
        _press = null;
        _dragging = false;
        _dropFolder = null;
        _dropBefore = null;
        _dropAtEnd = false;
        Cursor = Cursors.Default;

        if (wasDragging)
        {
            if (dropFolder != null) DroppedOnFolder?.Invoke(pressed, dropFolder);
            else _store?.MoveBefore(pressed, dropBefore);
            Invalidate();
        }
        else
        {
            var idx = HitIndex(e.Location);
            if (idx >= 0 && _hits[idx].Entry.Bookmark == pressed) Opened?.Invoke(pressed, false);
            Invalidate();
        }
    }

    // ---------- upuszczanie linków na pasek ----------

    private static string? UrlFrom(IDataObject? data)
    {
        if (data == null) return null;
        try
        {
            foreach (var format in new[] { DataFormats.UnicodeText, DataFormats.Text })
            {
                if (data.GetDataPresent(format) && data.GetData(format) is string text)
                {
                    var first = text.Trim().Split('\n', '\r')[0].Trim();
                    if (Uri.TryCreate(first, UriKind.Absolute, out var u) && (u.Scheme == "http" || u.Scheme == "https"))
                        return first;
                }
            }
        }
        catch
        {
            // nietypowy format danych
        }
        return null;
    }

    protected override void OnDragEnter(DragEventArgs drgevent)
    {
        base.OnDragEnter(drgevent);
        drgevent.Effect = UrlFrom(drgevent.Data) != null ? DragDropEffects.Copy : DragDropEffects.None;
    }

    protected override void OnDragOver(DragEventArgs drgevent)
    {
        base.OnDragOver(drgevent);
        drgevent.Effect = UrlFrom(drgevent.Data) != null ? DragDropEffects.Copy : DragDropEffects.None;
    }

    protected override void OnDragDrop(DragEventArgs drgevent)
    {
        base.OnDragDrop(drgevent);
        var url = UrlFrom(drgevent.Data);
        if (url != null) UrlDropped?.Invoke(url);
    }
}
