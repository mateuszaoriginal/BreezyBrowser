using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
namespace WindBrowser;
/// <summary>Podstawa dla własnoręcznie rysowanych kontrolek paska (bez migotania, z obsługą motywów).</summary>
internal abstract class ChromeControl : Control
{
    private Theme _theme = Theme.Light;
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
    private bool _filled, _accent, _hover, _down;
    private float _hoverT, _pressT; // 0–1: płynne podświetlenie i lekkie ugięcie po naciśnięciu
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
    /// <summary>Własny kolor ikony (np. kłódka w pasku adresu); Color.Empty = kolor motywu.</summary>
    public Color Tint { get => _tint; set { if (_tint == value) return; _tint = value; Invalidate(); } }
    private Color _tint = Color.Empty;
    /// <summary>Nieużywane – kółko profilu ma teraz kolor akcentu motywu.</summary>
    public Color LetterColor { get => _letterColor; set { _letterColor = value; Invalidate(); } }
    /// <summary>Krótka animacja „pop” (powiększenie i powrót) – timer działa tylko w trakcie animacji.</summary>
    private void StartPop()
    {
        if (!AnimClock.Enabled) return;
        _pop = 0f;
        _popTimer ??= new System.Windows.Forms.Timer { Interval = 16 };
        _popTimer.Tick -= PopTick;
        _popTimer.Tick += PopTick;
        _popTimer.Start();
    }
    private void PopTick(object? sender, EventArgs e)
    {
        _pop += 0.055f;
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
        more |= AnimClock.Move(ref _pressT, _down ? 1f : 0f, dt, 0.004f, _down ? 26f : 11f);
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
        _hover = _down = false;
        AnimClock.Request(this);
        Invalidate();
        base.OnMouseLeave(e);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        _down = e.Button == MouseButtons.Left;
        AnimClock.Request(this);
        base.OnMouseDown(e);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        _down = false;
        AnimClock.Request(this);
        base.OnMouseUp(e);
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
        var press = _pressT * 1.6f * Sc;
        var r = new RectangleF(1f + press, 1f + press, Width - 2f - 2f * press, Height - 2f - 2f * press);
        if (Enabled && _hoverT > 0.01f)
        {
            using var b = new SolidBrush(AnimClock.Fade(Theme.ButtonHover, _hoverT));
            g.FillEllipse(b, r);
            using var ring = new Pen(AnimClock.Fade(Color.FromArgb(56, Theme.Accent), _hoverT), 1f * Sc);
            g.DrawEllipse(ring, r);
        }
        var bookmarkLike = _icon == IconKind.Bookmark || _icon == IconKind.Star;
        var color = !_tint.IsEmpty ? _tint
            : !Enabled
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
            var scale = (1f + 0.22f * MathF.Sin(MathF.PI * _pop)) * (1f - 0.08f * _pressT);
            var s = (OnPill ? 16f : 18f) * Sc * scale;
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
/// Adres pokazywany, gdy pole nie jest edytowane: nazwa strony wyraźnie, reszta adresu przygaszona.
/// Leży na polu tekstowym; kliknięcie przenosi do edycji pełnego adresu.
/// </summary>
internal sealed class AddressLabel : ChromeControl
{
    private string _host = "", _rest = "", _whole = "";

    public AddressLabel()
    {
        OnPill = true;
        Cursor = Cursors.IBeam;
    }

    public void SetAddress(string url)
    {
        if (_whole == url) return;
        _whole = url;
        (_host, _rest) = Split(url);
        Invalidate();
    }

    public bool HasText => _whole.Length > 0;

    /// <summary>https://www.example.com/a/b → „example.com” i „/a/b” (http zostaje widoczne jako ostrzeżenie).</summary>
    internal static (string Host, string Tail) Split(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "http" && u.Scheme != "https") || u.Host.Length == 0)
            return (url, "");
        var host = u.IdnHost.StartsWith("xn--", StringComparison.OrdinalIgnoreCase) || u.IdnHost.Contains(".xn--") ? u.IdnHost : u.Host;
        if (host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) host = host[4..];
        if (!u.IsDefaultPort) host += ":" + u.Port;
        var rest = u.PathAndQuery + u.Fragment;
        if (rest == "/") rest = "";
        try { rest = Uri.UnescapeDataString(rest); } catch { /* zostaje zakodowany */ }
        return (host, rest.Replace('\n', ' ').Replace('\r', ' '));
    }

    protected override void PaintChrome(PaintEventArgs e)
    {
        var g = e.Graphics;
        Begin(g);
        if (_whole.Length == 0) return;
        var font = UiFonts.For(_host, UiFonts.Address);
        var hostWidth = Math.Min(Width, g.MeasureString(_host, font, int.MaxValue, Gfx.ClipFmt).Width);
        using (var strong = new SolidBrush(Theme.Text))
            g.DrawString(_host, font, strong, new RectangleF(0, 0, Width, Height), Gfx.ClipFmt);
        var left = hostWidth - 1f * Sc;
        if (_rest.Length == 0 || Width - left < 12f * Sc) return;
        var area = new RectangleF(left, 0, Width - left, Height);
        var fade = Math.Min(0.6f, 40f * Sc / area.Width);
        using var dim = new LinearGradientBrush(RectangleF.Inflate(area, 1f, 0f), Theme.TextDim, Theme.TextDim, 0f);
        dim.InterpolationColors = new ColorBlend
        {
            Colors = new[] { Theme.TextDim, Theme.TextDim, Color.FromArgb(0, Theme.TextDim) },
            Positions = new[] { 0f, 1f - fade, 1f },
        };
        g.DrawString(_rest, UiFonts.For(_rest, UiFonts.Address), dim, area, Gfx.ClipFmt);
    }
}

/// <summary>
/// Pasek adresu w stylu szkła: przycisk informacji o stronie po lewej (kłódka), pole tekstowe, strzałka „Przejdź”
/// podczas pisania i ikona zakładki po prawej. Układ jest stały, więc adres zawsze jest w tym samym miejscu.
/// Podczas ładowania strony po dolnej krawędzi biegnie cienka linia postępu.
/// </summary>
internal sealed class AddressBar : ChromeControl, IAnimated
{
    private AddressMode _mode = AddressMode.Search;
    private float _hoverT, _focusT, _progress, _progressTarget, _progressAlpha;
    private bool _loading, _quiet;

    public TextBox Box { get; } = new() { BorderStyle = BorderStyle.None };
    public RoundButton Star { get; } = new() { Icon = IconKind.Bookmark, OnPill = true };
    public RoundButton SearchButton { get; } = new() { Icon = IconKind.Forward, OnPill = true, Visible = false };
    /// <summary>Kłódka: informacje o stronie, jej ciasteczka i uprawnienia.</summary>
    public RoundButton SiteButton { get; } = new() { Icon = IconKind.Search, OnPill = true, Enabled = false };
    private readonly AddressLabel _label = new() { Visible = false };

    public event Action<string>? Submitted;
    public event Action? EscapePressed;
    /// <summary>Użytkownik sam zmienił tekst (nie program) – pora na podpowiedzi.</summary>
    public event Action<string>? Typed;
    /// <summary>Strzałka w dół (+1) albo w górę (-1): wybór podpowiedzi.</summary>
    public event Action<int>? Browse;
    public event Action? FocusLost;

    public AddressBar()
    {
        Controls.Add(_label);
        Controls.Add(Box);
        Controls.Add(Star);
        Controls.Add(SearchButton);
        Controls.Add(SiteButton);

        Box.PlaceholderText = "Szukaj lub wpisz adres";
        SearchButton.Click += (_, _) => Submitted?.Invoke(Box.Text);
        _label.MouseDown += (_, _) => Box.Focus();
        Box.GotFocus += (_, _) =>
        {
            UpdateParts();
            AnimClock.Request(this);
            Invalidate();
            BeginInvoke(new Action(() => Box.SelectAll()));
        };
        Box.LostFocus += (_, _) =>
        {
            UpdateParts();
            AnimClock.Request(this);
            Invalidate();
            FocusLost?.Invoke();
        };
        Box.TextChanged += (_, _) =>
        {
            _label.SetAddress(Box.Text);
            UpdateParts();
            if (!_quiet && Box.Focused) Typed?.Invoke(Box.Text);
        };
        foreach (Control c in new Control[] { this, Box, Star, SearchButton, SiteButton, _label })
        {
            c.MouseEnter += (_, _) => AnimClock.Request(this);
            c.MouseLeave += (_, _) => AnimClock.Request(this);
        }
        Box.KeyDown += (_, e) =>
        {
            switch (e.KeyCode)
            {
                case Keys.Enter:
                    e.Handled = e.SuppressKeyPress = true;
                    Submitted?.Invoke(Box.Text);
                    break;
                case Keys.Escape:
                    e.Handled = e.SuppressKeyPress = true;
                    EscapePressed?.Invoke();
                    break;
                case Keys.Down:
                case Keys.Up:
                    e.Handled = e.SuppressKeyPress = true;
                    Browse?.Invoke(e.KeyCode == Keys.Down ? 1 : -1);
                    break;
            }
        };
    }

    /// <summary>Ustawia tekst z programu (bez uruchamiania podpowiedzi).</summary>
    public void SetText(string text, bool caretAtEnd = false)
    {
        if (Box.Text != text)
        {
            _quiet = true;
            try { Box.Text = text; }
            finally { _quiet = false; }
        }
        if (caretAtEnd) Box.Select(Box.TextLength, 0);
    }

    /// <summary>Nieedytowane pole pokazuje czytelny adres, edytowane – zwykły tekst i strzałkę „Przejdź”.</summary>
    private void UpdateParts()
    {
        var editing = Box.Focused;
        var label = !editing && _label.HasText;
        if (_label.Visible != label) _label.Visible = label;
        var go = editing && Box.TextLength > 0;
        if (SearchButton.Visible != go) SearchButton.Visible = go;
    }

    // ---------- postęp ładowania ----------

    /// <summary>Etap ładowania strony (0–1). Kolejne etapy zgłasza silnik; między nimi linia powoli sunie dalej.</summary>
    public void SetProgress(bool loading, float stage)
    {
        if (loading)
        {
            if (!_loading || stage < _progressTarget - 0.3f) _progress = Math.Min(_progress, 0f);
            if (!_loading) _progress = 0f;
            _progressTarget = stage;
        }
        else if (_loading) _progressTarget = 1f;
        else return;
        _loading = loading;
        AnimClock.Request(this);
    }

    /// <summary>Zmiana karty: linia od razu pokazuje stan tej karty (bez animacji ze starej).</summary>
    public void ResetProgress(bool loading, float stage)
    {
        _loading = loading;
        _progress = _progressTarget = loading ? stage : 0f;
        _progressAlpha = loading ? 1f : 0f;
        AnimClock.Request(this);
        Invalidate();
    }

    private bool StepProgress(float dt)
    {
        if (!_loading && _progressAlpha <= 0f) return false;
        if (!AnimClock.Enabled)
        {
            _progress = _progressTarget;
            _progressAlpha = _loading ? 1f : 0f;
            return false;
        }
        if (_loading)
        {
            _progressAlpha = Math.Min(1f, _progressAlpha + dt * 6f);
            if (_progressTarget < 0.92f) _progressTarget += dt * 0.02f;   // powolne „dopełzanie”, żeby linia nie stała
            AnimClock.Move(ref _progress, _progressTarget, dt, 0.0005f, 4.5f);
            return true;
        }
        AnimClock.Move(ref _progress, 1f, dt, 0.002f, 9f);
        if (_progress > 0.97f) _progressAlpha = Math.Max(0f, _progressAlpha - dt * 3.2f);
        return _progressAlpha > 0f;
    }

    /// <summary>Płynne przejścia obwódki: najechanie (jasna) i fokus (akcent + poświata).</summary>
    public bool Step(float dt)
    {
        if (IsDisposed) return false;
        var hover = ClientRectangle.Contains(PointToClient(Cursor.Position));
        var more = AnimClock.Move(ref _hoverT, hover ? 1f : 0f, dt, 0.004f, 10f);
        more |= AnimClock.Move(ref _focusT, Box.Focused ? 1f : 0f, dt, 0.004f, 9f);
        more |= StepProgress(dt);
        ApplyFill();
        Invalidate(false);
        return more;
    }

    /// <summary>Kolor wnętrza pigułki: pod kursorem delikatnie jaśnieje (pole tekstowe i przyciski razem z nią).</summary>
    private Color FillNow => Theme.Mix(Theme.Flat(Theme.Pill), Theme.PillHover, _hoverT * (1f - _focusT));

    private void ApplyFill()
    {
        var fill = FillNow;
        if (Box.BackColor.ToArgb() == fill.ToArgb()) return;
        Box.BackColor = fill;
        foreach (var c in new ChromeControl[] { Star, SearchButton, SiteButton, _label })
        {
            c.PillFill = fill;
            c.Invalidate();
        }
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
            _mode = value;
            SiteButton.Icon = value switch
            {
                AddressMode.Secure => IconKind.Lock,
                AddressMode.Insecure => IconKind.Warning,
                _ => IconKind.Search,
            };
            SiteButton.Enabled = value != AddressMode.Search;
            SiteButton.Tint = value switch
            {
                AddressMode.Secure => Theme.TextDim,
                AddressMode.Insecure => Color.FromArgb(0xE0, 0x9A, 0x2B),
                _ => Theme.TextDim,
            };
        }
    }

    protected override void OnThemeChanged()
    {
        Box.BackColor = Theme.Flat(Theme.Pill);
        Box.ForeColor = Theme.Text;
        foreach (var c in new ChromeControl[] { Star, SearchButton, SiteButton, _label })
        {
            c.PillFill = Box.BackColor;
            c.Theme = Theme;
        }
        Mode = _mode;
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        var sc = Sc;
        var size = Math.Max(10, Height - (int)(13 * sc));
        var top = (Height - size) / 2;
        SiteButton.SetBounds((int)(7 * sc), top, size, size);
        Star.SetBounds(Width - size - (int)(7 * sc), top, size, size);
        SearchButton.SetBounds(Star.Left - size - (int)(1 * sc), top, size, size);

        var left = SiteButton.Right + (int)(5 * sc);
        var width = Math.Max(20, SearchButton.Left - left - (int)(4 * sc));
        Box.Width = width;
        Box.Left = left;
        Box.Top = (Height - Box.Height) / 2;
        _label.SetBounds(left, (int)(6 * sc), width, Height - (int)(12 * sc));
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
            foreach (var (w, a) in new[] { (6f, 20), (4f, 30), (2.5f, 44) })
            {
                using var glow = new Pen(AnimClock.Fade(Color.FromArgb(a, Theme.Accent), f), w * Sc) { LineJoin = LineJoin.Round };
                g.DrawPath(glow, path);
            }
        }
        else if (h > 0.01f)
        {
            using var halo = new Pen(AnimClock.Fade(Color.FromArgb(26, Theme.Accent), h), 4.5f * Sc) { LineJoin = LineJoin.Round };
            g.DrawPath(halo, path);
        }

        using (var fill = new SolidBrush(FillNow)) g.FillPath(fill, path);

        if (Theme.Dark)
        {
            // delikatny połysk szkła na górnej krawędzi
            var state = g.Save();
            g.SetClip(new RectangleF(rect.X, rect.Y, rect.Width, rect.Height / 2f));
            using var inner = Gfx.Round(RectangleF.Inflate(rect, -1.5f * Sc, -1.5f * Sc),
                Math.Max(0f, radius - 1.5f * Sc));
            using var hp = new Pen(Color.FromArgb(22, 255, 255, 255), 1f * Sc);
            g.DrawPath(hp, inner);
            g.Restore(state);
        }

        if (_progressAlpha > 0.01f)
        {
            // linia postępu mieści się w kształcie pigułki; na końcu ma mały, jaśniejszy „podmuch”
            var state = g.Save();
            g.SetClip(path, CombineMode.Intersect);
            var width = Math.Max(1f, rect.Width * Math.Clamp(_progress, 0f, 1f));
            var line = new RectangleF(rect.X, rect.Bottom - 2.6f * Sc, width, 2.6f * Sc);
            using (var bar = new LinearGradientBrush(RectangleF.Inflate(line, 1f, 1f),
                       AnimClock.Fade(Color.FromArgb(90, Theme.Accent), _progressAlpha), AnimClock.Fade(Theme.Accent, _progressAlpha), 0f))
                g.FillRectangle(bar, line);
            g.Restore(state);
        }

        // obwódka: spokojna → jaśniejsza przy najechaniu → akcent przy fokusie
        var rest = Theme.Dark ? Theme.Mix(FillNow, Color.White, 0.16) : Theme.PillBorder;
        var borderColor = Theme.Mix(Theme.Mix(rest, Theme.HoverBorder, h * 0.7f), Theme.Accent, f);
        using (var border = new Pen(borderColor, (1f + 0.4f * f) * Sc))
            g.DrawPath(border, path);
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
/// zamykanie i przesuwanie jest animowane miękką sprężyną. Gdy kart jest dużo, nie kurczą się do samych ikon:
/// pasek zaczyna się przewijać (kółko myszy, przeciąganie do krawędzi) i pojawia się przycisk z listą wszystkich kart.
/// W motywie Breezy co kilka sekund przelatuje podmuch wiatru.
/// </summary>
internal sealed class TabStrip : ChromeControl, IAnimated
{
    public sealed class Item
    {
        public string Title { get; set; } = "Nowa karta";
        /// <summary>Adres albo host strony: podpowiedź po najechaniu i litera, gdy strona nie ma ikony.</summary>
        public string Address { get; set; } = "";
        public Image? Icon { get; set; }
        public bool Loading { get; set; }
        /// <summary>Karta wewnętrzna (nowa karta, ustawienia): zamiast ikony strony pokazuje ikonę Breezy.</summary>
        public bool UseAppIcon { get; set; }
        /// <summary>Karta przypięta: wąska, sama ikona, zawsze na początku paska.</summary>
        public bool Pinned { get; set; }
        /// <summary>Strona właśnie odtwarza dźwięk.</summary>
        public bool Audible { get; set; }
        public bool Muted { get; set; }

        // stan animacji (tylko dla paska)
        internal float X, W, Alpha, HoverT, CloseT, ActiveT, TargetX, TargetW, SpeedX, SpeedW, OffsetY, Lift, LoadT;
    }

    /// <summary>Miejsce na karcie pod kursorem.</summary>
    private enum Part { None, Body, Close, Sound }

    private const int WmNcHitTest = 0x0084;
    private const int GustFrameMs = 33, GustPauseMs = 8000, GustFirstMs = 1200;
    private const float GustSeconds = 2.8f;
    private const float MaxTab = 240f, MinTab = 104f, PinnedTab = 44f;

    private readonly List<Item> _items = new();
    private readonly List<Item> _ghosts = new();   // karty, które właśnie się zamykają
    private readonly System.Windows.Forms.Timer _spin = new() { Interval = 30 };
    private readonly System.Windows.Forms.Timer _wind = new() { Interval = GustFirstMs };
    private readonly float[] _captionT = new float[3];
    private int _selected = -1;
    private float _angle;
    private Item? _hoverItem;
    private Part _hoverPart;
    private bool _hoverPlus, _hoverList, _maximized, _windEnabled;
    private int _hoverCaption = -1, _pressedCaption = -1;
    private float _plusT, _plusPress, _listT, _listShow, _gust = -1f;
    private Image? _appIcon;
    private Item? _drag;
    private bool _dragging;
    private float _dragOffset, _downX, _downY, _pullY;
    private Point _dragMouse;
    private string _shape = "semi";
    private int _topGap = 8;
    private string _badge = "";
    private bool _moving;                 // karty są właśnie w ruchu (tekst rysowany bez „przyklejania” do pikseli)
    private float _scroll, _scrollTarget; // przewinięcie paska, gdy karty się nie mieszczą
    private float _content;               // łączna szerokość wszystkich kart
    private float _heldWidth;             // po zamknięciu krzyżykiem karty czekają z poszerzeniem, aż kursor zejdzie z paska
    private string _tip = "";

    // kreska akcentu, która przy przełączaniu kart płynnie przesuwa się ze starej karty na nową
    private Item? _markItem;
    private RectangleF _markFrom, _markNow;
    private float _markT = 1f;
    private const float MarkSeconds = 0.38f;

    public event Action<int>? TabSelected;
    public event Action<int>? TabCloseRequested;
    public event Action<int, Point>? TabContext;
    /// <summary>Kliknięto głośnik na karcie (wycisz albo przywróć dźwięk).</summary>
    public event Action<int>? TabMuteRequested;
    public event Action? NewTabRequested;
    /// <summary>Kliknięto przycisk listy kart; punkt to jego prawy dolny róg na ekranie.</summary>
    public event Action<Point>? ListRequested;
    public event Action<int, int>? TabMoved;
    public event Action<CaptionButton>? CaptionClicked;
    /// <summary>Tekst podpowiedzi dla miejsca pod kursorem (pusty = brak).</summary>
    public event Action<string>? TipChanged;
    /// <summary>Puszczono kartę (po kliknięciu albo przeciąganiu) – teraz można przenieść fokus na stronę.</summary>
    public event Action? PressEnded;

    /// <summary>Lewy przycisk myszy trzyma kartę (wtedy nie przenosimy fokusu, żeby nie przerwać przeciągania).</summary>
    public bool Pressing { get; private set; }

    public TabStrip()
    {
        BreezeSurface = true;
        _spin.Tick += (_, _) =>
        {
            _angle = (_angle + 11f) % 360f;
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
            EnsureVisible(value);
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
    public int PreferredHeight => (int)Math.Round((_topGap + 42) * Sc);

    private bool IsPill => _shape == "pill";
    private bool IsSquare => _shape == "square";
    /// <summary>Promień górnych rogów karty (pigułka ma promień równy połowie wysokości).</summary>
    private float TabRadius => IsSquare ? 0f : IsPill ? Math.Max(1f, (Height - TabTop - 8f * Sc) / 2f) : 12f * Sc;
    private float FlareSize => IsSquare || IsPill || Theme.Glass ? 0f : 8f * Sc;
    private float BadgeWidth => _badge.Length > 0 ? 92f * Sc : 0f;

    public void Insert(int index, Item item)
    {
        var previous = index > 0 && index - 1 < _items.Count ? _items[index - 1] : null;
        _items.Insert(index, item);
        _heldWidth = 0f;
        ComputeTargets(false);
        item.SpeedX = item.SpeedW = 0f;
        if (AnimClock.Enabled)
        {
            // nowa karta wysuwa się zza sąsiada: rośnie, pojawia się i lekko unosi od dołu
            item.X = previous != null ? previous.X + previous.W + TabGap : item.TargetX;
            item.W = item.TargetW * 0.25f;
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
        _hoverPart = Part.None;
        item.SpeedW = 0f;
        item.Lift = 0f;
        if (AnimClock.Enabled && item.W > 2f) _ghosts.Add(item);   // ikonę zwolni dopiero koniec animacji zamykania
        else ReleaseIcon(item);
        ComputeTargets(false);
        AnimClock.Request(this);
        Invalidate();
    }

    /// <summary>
    /// Przypina albo odpina kartę i przestawia ją na właściwe miejsce (przypięte stoją zawsze na początku).
    /// Zwraca nowy numer karty.
    /// </summary>
    public int SetPinned(int index, bool pinned)
    {
        if (index < 0 || index >= _items.Count || _items[index].Pinned == pinned) return index;
        var item = _items[index];
        var to = _items.Count(i => i.Pinned && i != item);   // koniec przypiętych = początek zwykłych
        item.Pinned = pinned;
        MoveTab(index, to);
        ComputeTargets(false);
        AnimClock.Request(this);
        return to;
    }

    /// <summary>Przestawia kartę na inne miejsce (skrót klawiszowy, przypinanie) i powiadamia okno.</summary>
    public void MoveTab(int from, int to)
    {
        if (from < 0 || from >= _items.Count || to < 0 || to >= _items.Count || from == to) return;
        var selectedItem = _selected >= 0 && _selected < _items.Count ? _items[_selected] : null;
        var item = _items[from];
        _items.RemoveAt(from);
        _items.Insert(to, item);
        _selected = selectedItem == null ? -1 : _items.IndexOf(selectedItem);
        ComputeTargets(false);
        TabMoved?.Invoke(from, to);
        EnsureVisible(_selected);
        AnimClock.Request(this);
        Invalidate();
    }

    /// <summary>Odświeża pasek i uruchamia animację ładowania, jeśli któraś karta się ładuje.</summary>
    public void Touch()
    {
        if (_items.Any(i => i.Loading) && !_spin.Enabled) _spin.Start();
        AnimClock.Request(this);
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
        EnsureVisible(_selected);
        _scroll = _scrollTarget;
    }

    // ---------- układ ----------

    private float TabsLeft => 46f * Sc;
    private float CaptionWidth => 46f * Sc;
    private float TabTop => _topGap * Sc;
    private float PlusSize => 32f * Sc;
    private float ListSize => 32f * Sc;
    private float TabGap => (IsSquare ? 2f : 5f) * Sc;

    /// <summary>Prawa granica miejsca na karty, „+” i listę kart (dalej są już przyciski okna).</summary>
    private float RightLimit => Width - 3f * CaptionWidth - BadgeWidth - 6f * Sc;

    /// <summary>Szerokość „okienka”, w którym widać karty.</summary>
    private float Viewport => Math.Max(40f * Sc, RightLimit - PlusSize - 42f * Sc - TabsLeft);

    private bool Overflow => _content > Viewport + 1f;
    private float MaxScroll => Math.Max(0f, _content - Viewport);

    private float WidthOf(Item item, float normal) => item.Pinned ? PinnedTab * Sc : normal;

    /// <summary>Szerokość zwykłej karty: dzieli wolne miejsce po równo, ale nigdy nie schodzi poniżej czytelnej.</summary>
    private float NormalWidth()
    {
        var normal = _items.Count(i => !i.Pinned);
        if (normal == 0) return MaxTab * Sc;
        var pinned = (_items.Count - normal) * (PinnedTab * Sc + TabGap);
        var width = Math.Clamp((Viewport - pinned) / normal - TabGap, MinTab * Sc, MaxTab * Sc);
        return _heldWidth > 0f ? Math.Min(width, _heldWidth) : width;
    }

    /// <summary>Wylicza, gdzie ma stać każda karta. Z snap=true karty od razu stają na miejscu (bez animacji).</summary>
    private void ComputeTargets(bool snap)
    {
        var normal = NormalWidth();
        var x = 0f;
        foreach (var item in _items)
        {
            item.TargetX = x;
            item.TargetW = WidthOf(item, normal);
            x += item.TargetW + TabGap;
            if (snap)
            {
                item.X = item.TargetX;
                item.W = item.TargetW;
                item.Alpha = 1f;
                item.SpeedX = item.SpeedW = item.OffsetY = 0f;
            }
        }
        _content = Math.Max(0f, x - TabGap);
        _scrollTarget = Math.Clamp(_scrollTarget, 0f, MaxScroll);
        if (snap)
        {
            ClearGhosts();
            _scroll = Math.Clamp(_scroll, 0f, MaxScroll);
        }
    }

    /// <summary>Przewija pasek tak, żeby karta była cała widoczna (z kawałkiem sąsiedniej).</summary>
    private void EnsureVisible(int index)
    {
        if (index < 0 || index >= _items.Count) return;
        var item = _items[index];
        var margin = 34f * Sc;
        if (item.TargetX - margin < _scrollTarget) _scrollTarget = item.TargetX - margin;
        else if (item.TargetX + item.TargetW + margin > _scrollTarget + Viewport)
            _scrollTarget = item.TargetX + item.TargetW + margin - Viewport;
        _scrollTarget = Math.Clamp(_scrollTarget, 0f, MaxScroll);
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
        new(TabsLeft + item.X - _scroll, TabTop, Math.Max(0f, item.W), Height - TabTop);

    private RectangleF ViewRect => new(TabsLeft - 8f * Sc, 0f, Viewport + 16f * Sc, Height);

    /// <summary>Miejsce na ikonę, tytuł i krzyżyk (w pigułce – dokładnie wnętrze pigułki).</summary>
    private RectangleF Content(RectangleF tab) => IsPill
        ? Card(tab)
        : new RectangleF(tab.X, tab.Y, tab.Width, tab.Height - 3f * Sc);

    /// <summary>„Wisząca” postać karty: pigułka oraz karta uniesiona podczas przeciągania.</summary>
    private RectangleF Card(RectangleF tab) => new(tab.X, tab.Y + 2f * Sc, tab.Width, tab.Height - 8f * Sc);

    private RectangleF PlusRect()
    {
        var x = TabsLeft;
        if (_items.Count > 0)
        {
            var last = _items[^1];
            x += (_dragging ? last.TargetX + last.TargetW : last.X + last.W) - _scroll + 6f * Sc;
        }
        x = Math.Min(x, TabsLeft + Viewport + 4f * Sc);
        return new RectangleF(x, TabTop + (Height - TabTop - PlusSize) / 2f - 1f * Sc, PlusSize, PlusSize);
    }

    /// <summary>Przycisk „lista wszystkich kart”: tylko gdy karty nie mieszczą się na pasku.</summary>
    private RectangleF ListRect() =>
        new(RightLimit - ListSize, TabTop + (Height - TabTop - ListSize) / 2f - 1f * Sc, ListSize, ListSize);

    private bool ListVisible => _listShow > 0.4f;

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
        var s = 18f * Sc;
        return new RectangleF(13f * Sc, TabTop + (Height - TabTop - s) / 2f - 1f * Sc, s, s);
    }

    private RectangleF CloseRect(RectangleF content)
    {
        var s = 20f * Sc;
        return new RectangleF(content.Right - s - 8f * Sc, content.Y + (content.Height - s) / 2f, s, s);
    }

    /// <summary>Głośnik stoi przed krzyżykiem.</summary>
    private RectangleF SoundRect(RectangleF content)
    {
        var close = CloseRect(content);
        return new RectangleF(close.X - 21f * Sc, close.Y, close.Width, close.Height);
    }

    private bool HasClose(Item item, float width) => !item.Pinned && width > 74f * Sc;
    private static bool HasSound(Item item) => !item.Pinned && (item.Audible || item.Muted);

    private int HitTab(Point p, out Part part)
    {
        part = Part.None;
        if (!ViewRect.Contains(p)) return -1;
        for (var i = 0; i < _items.Count; i++)
        {
            var r = TabRect(_items[i]);
            if (!r.Contains(p)) continue;
            var content = Content(r);
            part = Part.Body;
            if (HasClose(_items[i], r.Width) && CloseRect(content).Contains(p)) part = Part.Close;
            else if (HasSound(_items[i]) && r.Width > 90f * Sc && SoundRect(content).Contains(p)) part = Part.Sound;
            return i;
        }
        return -1;
    }

    /// <summary>Puste miejsce paska (nie karta, nie „+”, nie przyciski okna) – tu przeciąga się okno.</summary>
    public bool IsDragArea(Point p) =>
        ClientRectangle.Contains(p) && HitTab(p, out _) < 0 && !PlusRect().Contains(p) &&
        !(ListVisible && ListRect().Contains(p)) && CaptionAt(p) < 0 && !IconRect().Contains(p);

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

    /// <summary>Kształt aktywnej karty: zaokrąglone górne rogi i małe łuki u dołu, którymi łączy się z paskiem.</summary>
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

        if (_dragging && _drag != null && Overflow)
        {
            // karta przytrzymana przy krawędzi przewija pasek
            var left = TabsLeft + 30f * Sc - _dragMouse.X;
            var right = _dragMouse.X - (TabsLeft + Viewport - 30f * Sc);
            var push = left > 0f ? -left : right > 0f ? right : 0f;
            if (MathF.Abs(push) > 0f)
            {
                _scrollTarget = Math.Clamp(_scrollTarget + Math.Clamp(push, -60f * Sc, 60f * Sc) * 9f * dt, 0f, MaxScroll);
                busy = true;
            }
        }
        busy |= AnimClock.Move(ref _scroll, _scrollTarget, dt, 0.4f, 12f);
        if (_dragging && _drag != null && Overflow) DragTo(_dragMouse);

        for (var i = 0; i < _items.Count; i++)
        {
            var it = _items[i];
            var held = _dragging && it == _drag;
            if (!held)
            {
                busy |= AnimClock.Spring(ref it.X, ref it.SpeedX, it.TargetX, dt);
                busy |= AnimClock.Move(ref it.OffsetY, 0f, dt, 0.3f, 12f);
            }
            else
            {
                // w poziomie karta jest przyklejona do kursora, w pionie dogania go miękko
                busy |= AnimClock.Move(ref it.OffsetY, _pullY, dt, 0.2f, 24f);
            }
            busy |= AnimClock.Spring(ref it.W, ref it.SpeedW, it.TargetW, dt);
            busy |= AnimClock.Move(ref it.Alpha, 1f, dt, 0.004f, 8f);
            busy |= AnimClock.Move(ref it.HoverT, it == _hoverItem ? 1f : 0f, dt, 0.004f, 11f);
            busy |= AnimClock.Move(ref it.CloseT, it == _hoverItem && _hoverPart == Part.Close ? 1f : 0f, dt, 0.004f, 14f);
            busy |= AnimClock.Move(ref it.ActiveT, i == _selected ? 1f : 0f, dt, 0.004f, 11f);
            busy |= AnimClock.Move(ref it.Lift, held ? 1f : 0f, dt, 0.004f, 10f);
            busy |= AnimClock.Move(ref it.LoadT, it.Loading ? 1f : 0f, dt, 0.004f, 9f);
        }

        for (var i = _ghosts.Count - 1; i >= 0; i--)
        {
            var g = _ghosts[i];
            AnimClock.Spring(ref g.W, ref g.SpeedW, 0f, dt);
            AnimClock.Move(ref g.Alpha, 0f, dt, 0.004f, 11f);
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
        busy |= AnimClock.Move(ref _plusPress, 0f, dt, 0.004f, 9f);
        busy |= AnimClock.Move(ref _listT, _hoverList ? 1f : 0f, dt);
        busy |= AnimClock.Move(ref _listShow, Overflow ? 1f : 0f, dt, 0.004f, 9f);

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
        var strength = MathF.Sin(MathF.PI * _gust) * Theme.BreezeStrength;
        var ink = Theme.Dark ? Color.FromArgb(222, 240, 238) : Color.White;
        var lines = new (float Y, float Length, float Shift, float Alpha, float Wave)[]
        {
            (0.24f, 260f, 0f, 84f, 6f), (0.52f, 360f, -110f, 58f, -7f), (0.80f, 210f, -50f, 48f, 5f),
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

        // karty rysujemy tylko w ich „okienku”, żeby przewijane nie wjeżdżały na ikonę programu ani na „+”
        var view = g.Save();
        if (Overflow || _scroll > 0.5f) g.SetClip(ViewRect, CombineMode.Intersect);

        foreach (var ghost in _ghosts) DrawTab(g, ghost, false);

        // najpierw karty nieaktywne, aktywna na końcu (żeby leżała na wierzchu), przeciągana nad wszystkimi
        var held = _dragging ? _drag : null;
        for (var i = 0; i < _items.Count; i++)
        {
            if (i != _selected && _items[i] != held) DrawTab(g, _items[i], i + 1 < _items.Count && i + 1 != _selected);
        }
        if (_selected >= 0 && _selected < _items.Count && _items[_selected] != held) DrawTab(g, _items[_selected], false);
        if (held == null) DrawMark(g);
        DrawEdges(g);
        g.Restore(view);

        DrawRoundIcon(g, PlusRect(), IconKind.Plus, 7f, _plusT, _plusPress, 1f);
        if (_listShow > 0.02f) DrawRoundIcon(g, ListRect(), IconKind.ChevronDown, 9f, _listT, 0f, _listShow);

        if (_appIcon != null) g.DrawImage(_appIcon, IconRect());

        if (held != null)
        {
            DrawTab(g, held, false);
            DrawMark(g);
        }

        DrawBadge(g);
        DrawCaptionButtons(g);
    }

    /// <summary>„+” i lista kart: okrągły przycisk z miękkim podświetleniem i lekkim ugięciem po kliknięciu.</summary>
    private void DrawRoundIcon(Graphics g, RectangleF rect, IconKind icon, float inset, float hover, float press, float alpha)
    {
        var r = RectangleF.Inflate(rect, -press * 3f * Sc, -press * 3f * Sc);
        if (hover > 0.01f || press > 0.01f)
        {
            using var path = Gfx.Round(r, IsSquare ? 0f : r.Height / 2f);
            using var b = new SolidBrush(AnimClock.Fade(Theme.ButtonHover, Math.Min(1f, hover + press) * alpha));
            g.FillPath(b, path);
            using var ring = new Pen(AnimClock.Fade(Color.FromArgb(80, Theme.Accent), hover * alpha), 1.1f * Sc);
            g.DrawPath(ring, path);
        }
        Icons.Draw(g, icon, RectangleF.Inflate(r, -inset * Sc, -inset * Sc), AnimClock.Fade(Theme.Text, alpha));
    }

    /// <summary>Miękkie zaniknięcie kart przy krawędzi, za którą są jeszcze następne.</summary>
    private void DrawEdges(Graphics g)
    {
        if (Theme.Glass || !Overflow) return;
        var w = 26f * Sc;
        var view = ViewRect;
        var left = Math.Clamp(_scroll / (20f * Sc), 0f, 1f);
        var right = Math.Clamp((MaxScroll - _scroll) / (20f * Sc), 0f, 1f);
        if (left > 0.02f) DrawEdge(g, new Rectangle((int)view.X, 0, (int)w, Height), left, true);
        if (right > 0.02f) DrawEdge(g, new Rectangle((int)(view.Right - w), 0, (int)w, Height), right, false);
    }

    /// <summary>
    /// Zasłania brzeg kart tym samym tłem, które jest pod nimi (z połyskiem i promieniami), coraz bardziej przezroczystym
    /// w stronę środka – dzięki temu nie widać żadnej krawędzi zasłony.
    /// </summary>
    private void DrawEdge(Graphics g, Rectangle area, float strength, bool fromLeft)
    {
        if (area.Width < 2 || area.Height < 2) return;
        using var veil = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb);
        using (var back = Graphics.FromImage(veil))
        {
            back.TranslateTransform(-area.X, 0f);
            Begin(back);
        }
        var data = veil.LockBits(new Rectangle(0, 0, veil.Width, veil.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            var line = new byte[data.Stride];
            for (var y = 0; y < veil.Height; y++)
            {
                var row = data.Scan0 + y * data.Stride;
                System.Runtime.InteropServices.Marshal.Copy(row, line, 0, line.Length);
                for (var x = 0; x < veil.Width; x++)
                {
                    var t = 1f - (x + 0.5f) / veil.Width;
                    if (!fromLeft) t = 1f - t;
                    line[x * 4 + 3] = (byte)(255f * strength * Math.Min(1f, t * 1.35f));
                }
                System.Runtime.InteropServices.Marshal.Copy(line, 0, row, line.Length);
            }
        }
        finally
        {
            veil.UnlockBits(data);
        }
        g.DrawImage(veil, area);
    }

    /// <summary>
    /// Krótka kreska akcentu nad aktywną kartą. Stoi przy karcie (także podczas przeciągania i zmiany szerokości),
    /// a przy przełączaniu płynnie przejeżdża ze starej karty na nową.
    /// </summary>
    private void DrawMark(Graphics g)
    {
        if (_selected < 0 || _selected >= _items.Count) return;
        var item = _items[_selected];
        var r = TabRect(item);
        if (r.Width < 24f * Sc) return;

        var dy = item.OffsetY + (1f - item.Alpha) * 9f * Sc;
        RectangleF target;
        if (IsPill)
        {
            var w = Math.Min(22f * Sc, r.Width * 0.4f);
            target = new RectangleF(r.X + (r.Width - w) / 2f, Card(r).Bottom - 4f * Sc + dy, w, 2.2f * Sc);
        }
        else if (IsSquare)
        {
            target = new RectangleF(r.X + 1f * Sc, r.Y + 0.2f * Sc + dy, r.Width - 2f * Sc, 2.2f * Sc);
        }
        else
        {
            var w = Math.Clamp(r.Width * 0.34f, 16f * Sc, 64f * Sc);
            var top = item.Lift > 0.35f ? Card(r).Y : r.Y;
            target = new RectangleF(r.X + (r.Width - w) / 2f, top + 1.6f * Sc + dy, w, 2.4f * Sc);
        }

        if (_markT < 1f && !_markFrom.IsEmpty)
        {
            var t = AnimClock.EaseInOut(_markT);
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
        if (r.Width < 3f * Sc || r.Right < 0f || r.X > Width) return;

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
            for (var i = 4; i >= 1; i--)
            {
                var shadowRect = RectangleF.Inflate(card, i * 1.7f * Sc, i * 1.3f * Sc);
                shadowRect.Offset(0f, 2.5f * Sc);
                using var shadowPath = Gfx.Round(shadowRect, radius + i * Sc);
                using var shadow = new SolidBrush(Color.FromArgb((int)(16f * lift), 0, 0, 0));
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
                // miękki połysk szkła u góry aktywnej karty (gradient, bez widocznej krawędzi)
                var shineRect = new RectangleF(r.X - 1f, r.Y - 1f, r.Width + 2f, r.Height * 0.6f + 1f);
                using var shine = new LinearGradientBrush(shineRect,
                    AnimClock.Fade(Color.FromArgb(Theme.Dark ? 24 : 90, 255, 255, 255), a * alpha), Color.FromArgb(0, 255, 255, 255), 90f);
                var shineState = g.Save();
                g.SetClip(shineRect, CombineMode.Intersect);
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
            var hr = IsPill ? card : new RectangleF(r.X, r.Y + 2f * Sc, r.Width, r.Height - 8f * Sc);
            using var path = Gfx.Round(hr, IsSquare ? 0f : IsPill ? radius : 10f * Sc);
            using var fill = new SolidBrush(AnimClock.Fade(Theme.TabHover, h * alpha));
            g.FillPath(fill, path);
            using var edge = new Pen(AnimClock.Fade(Color.FromArgb(70, Theme.HoverBorder), h * alpha), 1f);
            g.DrawPath(edge, path);
        }
        if (a < 0.05f && h < 0.05f && separatorAfter)
        {
            // cienka kreska między sąsiednimi kartami nieaktywnymi
            var lx = r.Right + TabGap / 2f;
            using var pen = new Pen(AnimClock.Fade(Color.FromArgb(120, Theme.Separator), alpha), 1f);
            g.DrawLine(pen, lx, content.Y + 10f * Sc, lx, content.Bottom - 9f * Sc);
        }

        // zawartość nigdy nie wychodzi poza kartę (ważne, gdy karta dopiero rośnie albo się zamyka)
        var inner = g.Save();
        g.SetClip(new RectangleF(r.X, r.Y - 4f * Sc, r.Width, r.Height + 8f * Sc), CombineMode.Intersect);

        var s = 16f * Sc;
        var x = item.Pinned ? r.X + (r.Width - s) / 2f : r.X + 12f * Sc;
        var icon = new RectangleF(x, content.Y + (content.Height - s) / 2f + 0.5f * Sc, s, s);
        DrawTabIcon(g, item, icon, alpha);

        var showClose = HasClose(item, r.Width);
        var closeAmount = showClose ? Math.Max(a, item.HoverT) : 0f;
        var sound = HasSound(item);
        if (!item.Pinned)
        {
            var textLeft = x + s + 9f * Sc;
            var textRight = r.Right - 9f * Sc - (sound ? 24f * Sc : 0f) - (showClose ? 24f * Sc * closeAmount : 0f);
            DrawTitle(g, item, new RectangleF(textLeft, content.Y, textRight - textLeft, content.Height), a, alpha);
        }

        if (sound && r.Width > 90f * Sc)
        {
            var sr = SoundRect(content);
            if (_hoverPart == Part.Sound && item == _hoverItem)
            {
                using var b = new SolidBrush(AnimClock.Fade(Theme.ButtonHover, alpha));
                g.FillEllipse(b, sr);
            }
            Icons.Draw(g, item.Muted ? IconKind.Muted : IconKind.Sound, RectangleF.Inflate(sr, -3f * Sc, -3f * Sc),
                AnimClock.Fade(item.Muted ? Theme.TextDim : Theme.Accent, alpha));
        }

        if (closeAmount > 0.03f)
        {
            var cr = CloseRect(content);
            if (item.CloseT > 0.01f)
            {
                using var b = new SolidBrush(AnimClock.Fade(Theme.ButtonHover, alpha * item.CloseT));
                using var closePath = Gfx.Round(cr, IsSquare ? 0f : cr.Height / 2f);
                g.FillPath(b, closePath);
            }
            Icons.Draw(g, IconKind.Close, RectangleF.Inflate(cr, -4.6f * Sc, -4.6f * Sc),
                AnimClock.Fade(Mix(Theme.TextDim, Theme.Text, Math.Max(a * 0.6f, item.CloseT)), closeAmount * alpha));
        }
        g.Restore(inner);
    }

    /// <summary>Tytuł karty: długi miękko zanika przy prawej krawędzi zamiast kończyć się wielokropkiem.</summary>
    private void DrawTitle(Graphics g, Item item, RectangleF area, float active, float alpha)
    {
        if (area.Width < 10f * Sc) return;
        var color = AnimClock.Fade(Mix(Theme.TextDim, Theme.Text, 0.25f + 0.75f * active), alpha);
        var font = UiFonts.For(item.Title, active > 0.5f ? UiFonts.TabActive : UiFonts.Tab);
        var fade = Math.Min(0.6f, 22f * Sc / area.Width);
        using var brush = new LinearGradientBrush(new RectangleF(area.X - 1f, area.Y, area.Width + 2f, area.Height), color, color, 0f);
        brush.InterpolationColors = new ColorBlend
        {
            Colors = new[] { color, color, Color.FromArgb(0, color) },
            Positions = new[] { 0f, 1f - fade, 1f },
        };
        g.DrawString(item.Title, font, brush, area, Gfx.ClipFmt);
    }

    private void DrawTabIcon(Graphics g, Item item, RectangleF icon, float alpha)
    {
        var spin = item.LoadT;
        if (spin > 0.02f)
        {
            // spokojny wskaźnik ładowania: cienki pierścień i łuk, który płynnie rośnie i maleje
            var s = icon.Width;
            var ring = new RectangleF(icon.X + 1.5f * Sc, icon.Y + 1.5f * Sc, s - 3f * Sc, s - 3f * Sc);
            using var track = new Pen(AnimClock.Fade(Color.FromArgb(60, Theme.TextDim), alpha * spin), 1.8f * Sc);
            g.DrawEllipse(track, ring);
            using var pen = new Pen(AnimClock.Fade(Theme.Accent, alpha * spin), 1.8f * Sc)
            { StartCap = LineCap.Round, EndCap = LineCap.Round };
            var sweep = AnimClock.Enabled ? 95f + 55f * MathF.Sin(_angle * MathF.PI / 180f) : 110f;
            g.DrawArc(pen, ring, _angle * 2f, sweep);
        }
        var rest = alpha * (1f - spin);
        if (rest < 0.03f) return;

        try
        {
            if (item.UseAppIcon && _appIcon != null)
            {
                DrawImageAlpha(g, _appIcon, icon, rest);   // nowa karta i ustawienia: ikona Breezy
                return;
            }
            if (item.Icon != null)
            {
                SiteIcon.Plate(g, icon, item.Icon, Theme.Dark, rest);
                DrawImageAlpha(g, item.Icon, icon, rest);
                return;
            }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.Runtime.InteropServices.ExternalException)
        {
            if (!item.UseAppIcon) item.Icon = null; // uszkodzona lub zwolniona ikona: niżej litera
        }

        // strona bez własnej ikony: litera na kolorowym tle (tak samo jak na pasku zakładek)
        var host = IconCache.HostOf(item.Address);
        if (host.Length == 0) return;
        using var path = Gfx.Round(icon, 5f * Sc);
        using var fill = new SolidBrush(AnimClock.Fade(Gfx.ColorFor(host), rest));
        g.FillPath(fill, path);
        using var tb = new SolidBrush(AnimClock.Fade(Color.White, rest));
        g.DrawString(SiteIcon.LetterOf(item.Address), UiFonts.BookmarkInitial, tb, icon, Gfx.CenterFmt);
    }

    // ---------- mysz ----------

    private void DragTo(Point mouse)
    {
        if (_drag == null) return;
        _dragMouse = mouse;
        var from = _items.IndexOf(_drag);
        if (from < 0) return;

        // karta zostaje w swojej grupie: przypięte wśród przypiętych, zwykłe wśród zwykłych
        var pinnedCount = _items.Count(i => i.Pinned);
        var first = _drag.Pinned ? 0 : pinnedCount;
        var last = (_drag.Pinned ? pinnedCount : _items.Count) - 1;
        var slot = WidthOf(_drag, NormalWidth()) + TabGap;     // szerokość jednego miejsca na pasku (karta + odstęp)
        var start = _drag.Pinned ? 0f : pinnedCount * (PinnedTab * Sc + TabGap);

        _drag.X = Math.Clamp(mouse.X - _dragOffset - TabsLeft + _scroll, start, start + slot * (last - first));
        _drag.SpeedX = 0f;
        // w pionie karta też idzie za kursorem, ale miękko i tylko w granicach paska
        var pull = 14f * Sc * MathF.Tanh((mouse.Y - _downY) / (30f * Sc));
        _pullY = Math.Max(pull, -TabTop);
        if (!AnimClock.Enabled) _drag.OffsetY = _pullY;

        // Zasada: gdy przeciągana karta wejdzie na sąsiednią i minie jej środek (czyli przesunie się o ponad pół miejsca),
        // karty zamieniają się miejscami. Mały zapas (hysteresis) nie pozwala im migotać tam i z powrotem na granicy.
        var rel = first + (_drag.X - start) / Math.Max(1f, slot);
        var to = from;
        const float hyst = 0.06f;
        while (to < last && rel > to + 0.5f + hyst) to++;
        while (to > first && rel < to - 0.5f - hyst) to--;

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

    private void SetTip(string text)
    {
        if (_tip == text) return;
        _tip = text;
        TipChanged?.Invoke(text);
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
                if (!_dragging && (Math.Abs(e.X - _downX) > 5f * Sc || Math.Abs(e.Y - _downY) > 5f * Sc))
                {
                    _dragging = true;
                    SetTip("");
                }
                if (_dragging)
                {
                    DragTo(e.Location);
                    AnimClock.Request(this);
                    Invalidate();
                }
                return;
            }
        }

        var idx = HitTab(e.Location, out var part);
        var item = idx >= 0 ? _items[idx] : null;
        var plus = PlusRect().Contains(e.Location);
        var list = ListVisible && ListRect().Contains(e.Location);
        var caption = CaptionAt(e.Location);
        if (item != _hoverItem || part != _hoverPart || plus != _hoverPlus || list != _hoverList || caption != _hoverCaption)
        {
            _hoverItem = item;
            _hoverPart = part;
            _hoverPlus = plus;
            _hoverList = list;
            _hoverCaption = caption;
            AnimClock.Request(this);
            Invalidate();
        }

        SetTip(plus ? "Nowa karta (Ctrl+T)"
            : list ? "Wszystkie karty (Ctrl+Shift+A)"
            : item == null ? ""
            : part == Part.Close ? "Zamknij kartę (Ctrl+W)"
            : part == Part.Sound ? (item.Muted ? "Włącz dźwięk karty" : "Wycisz kartę")
            : item.Title + (IconCache.HostOf(item.Address) is { Length: > 0 } host ? "\n" + host : ""));
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hoverItem = null;
        _hoverPart = Part.None;
        _hoverPlus = _hoverList = false;
        _hoverCaption = -1;
        SetTip("");
        if (_heldWidth > 0f)
        {
            // kursor zszedł z paska: karty mogą się już poszerzyć
            _heldWidth = 0f;
            ComputeTargets(false);
        }
        AnimClock.Request(this);
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (!Overflow) return;
        _scrollTarget = Math.Clamp(_scrollTarget - e.Delta * 0.9f * Sc, 0f, MaxScroll);
        AnimClock.Request(this);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        SetTip("");
        var idx = HitTab(e.Location, out var part);
        if (e.Button == MouseButtons.Left)
        {
            var caption = CaptionAt(e.Location);
            if (caption >= 0)
            {
                _pressedCaption = caption;
            }
            else if (PlusRect().Contains(e.Location))
            {
                _plusPress = AnimClock.Enabled ? 1f : 0f;
                NewTabRequested?.Invoke();
            }
            else if (ListVisible && ListRect().Contains(e.Location))
            {
                var r = ListRect();
                ListRequested?.Invoke(PointToScreen(new Point((int)r.Right, Height)));
            }
            else if (idx >= 0)
            {
                if (part == Part.Close)
                {
                    // kolejne krzyżyki trafiają pod kursor, bo karty chwilowo nie zmieniają szerokości
                    if (idx < _items.Count - 1) _heldWidth = NormalWidth();
                    TabCloseRequested?.Invoke(idx);
                }
                else if (part == Part.Sound)
                {
                    TabMuteRequested?.Invoke(idx);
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
                        _dragMouse = e.Location;
                        _dragOffset = e.X - TabRect(item).X;
                        Capture = true; // przełączenie karty nie może „zgubić” myszy w trakcie przeciągania
                    }
                    else
                    {
                        EndPress();
                    }
                }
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
            busy |= AnimClock.Move(ref v, key == _hoverKey ? 1f : 0f, dt, 0.004f, 10f);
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
            using var glow = new Pen(AnimClock.Fade(Color.FromArgb(70, Theme.Accent), t), 1f * Sc);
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
                SiteIcon.Plate(g, dot, icon, Theme.Dark);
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
            g.DrawString("Tu pojawią się zakładki. Kliknij znaczek zakładki w pasku adresu (Ctrl+D) albo przeciągnij tutaj link.", font, hint,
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
