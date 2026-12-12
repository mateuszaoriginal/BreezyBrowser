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

    protected float Sc => DeviceDpi / 96f;

    protected Color BackFill => OnPill ? _theme.Pill : _theme.Chrome;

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

    public RoundButton()
    {
        Cursor = Cursors.Hand;
    }

    public IconKind Icon { get => _icon; set { _icon = value; Invalidate(); } }
    public bool Filled { get => _filled; set { _filled = value; Invalidate(); } }
    public bool Accent { get => _accent; set { _accent = value; Invalidate(); } }
    public string Badge { get => _badge; set { if (_badge != value) { _badge = value; Invalidate(); } } }
    public string Letter { get => _letter; set { _letter = value; Invalidate(); } }
    public Color LetterColor { get => _letterColor; set { _letterColor = value; Invalidate(); } }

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

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Begin(g);

        var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        if (Enabled && _hover)
        {
            using var b = new SolidBrush(Theme.ButtonHover);
            g.FillEllipse(b, r);
        }

        var color = !Enabled
            ? Color.FromArgb(110, Theme.TextDim)
            : _accent ? Theme.Accent : Theme.Text;

        if (_letter.Length > 0)
        {
            var d = Math.Min(Width, Height) - 8f * Sc;
            var circle = new RectangleF((Width - d) / 2f, (Height - d) / 2f, d, d);
            using var fill = new SolidBrush(_letterColor);
            g.FillEllipse(fill, circle);
            using var f = new Font(Font.FontFamily, 9.5f, FontStyle.Bold);
            g.DrawString(_letter, f, Brushes.White, circle, Gfx.CenterFmt);
        }
        else
        {
            var s = 18f * Sc;
            var box = new RectangleF((Width - s) / 2f, (Height - s) / 2f, s, s);
            Icons.Draw(g, _icon, box, color, _filled);
        }

        if (_badge.Length > 0)
        {
            using var f = new Font(Font.FontFamily, 7f, FontStyle.Bold);
            var size = g.MeasureString(_badge, f);
            var bw = Math.Max(size.Width + 4f * Sc, 14f * Sc);
            var bh = 13f * Sc;
            var br = new RectangleF(Width - bw - 1f * Sc, 1f * Sc, bw, bh);
            using var path = Gfx.Round(br, bh / 2f);
            using var bb = new SolidBrush(Theme.Accent);
            g.FillPath(bb, path);
            using var tb = new SolidBrush(Theme.Dark ? Color.Black : Color.White);
            g.DrawString(_badge, f, tb, br, Gfx.CenterFmt);
        }
    }
}

/// <summary>Zegar na pasku narzędzi.</summary>
internal sealed class ClockLabel : ChromeControl
{
    private string _text = "";

    public string Value
    {
        get => _text;
        set
        {
            if (_text == value) return;
            _text = value;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Begin(g);
        using var f = new Font(Font.FontFamily, 10.5f, FontStyle.Bold);
        using var b = new SolidBrush(Theme.Text);
        g.DrawString(_text, f, b, new RectangleF(0, 0, Width, Height), Gfx.CenterFmt);
    }
}

/// <summary>Półokrągły pasek adresu z ikoną, polem tekstowym i gwiazdką zakładki.</summary>
internal sealed class AddressBar : ChromeControl
{
    private bool _secure;

    public TextBox Box { get; } = new() { BorderStyle = BorderStyle.None };
    public RoundButton Star { get; } = new() { Icon = IconKind.Star, OnPill = true };

    public event Action<string>? Submitted;
    public event Action? EscapePressed;

    public AddressBar()
    {
        Controls.Add(Box);
        Controls.Add(Star);

        Box.PlaceholderText = "Wpisz adres lub wyszukaj w internecie";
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

    public bool Secure
    {
        get => _secure;
        set
        {
            if (_secure == value) return;
            _secure = value;
            Invalidate();
        }
    }

    protected override void OnThemeChanged()
    {
        Box.BackColor = Theme.Pill;
        Box.ForeColor = Theme.Text;
        Star.Theme = Theme;
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        var sc = Sc;
        var starSize = Math.Max(10, Height - (int)(8 * sc));
        Star.SetBounds(Width - starSize - (int)(10 * sc), (Height - starSize) / 2, starSize, starSize);

        var left = (int)(40 * sc);
        var width = Math.Max(20, Star.Left - left - (int)(4 * sc));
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

        var rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        using (var path = Gfx.Round(rect, rect.Height / 2f))
        {
            using var fill = new SolidBrush(Theme.Pill);
            g.FillPath(fill, path);
            using var border = new Pen(Box.Focused ? Theme.Accent : Theme.PillBorder, Box.Focused ? 1.8f : 1f);
            g.DrawPath(border, path);
        }

        var s = 16f * Sc;
        var icon = new RectangleF(14f * Sc, (Height - s) / 2f, s, s);
        Icons.Draw(g, _secure ? IconKind.Lock : IconKind.Search, icon,
            _secure ? Theme.Accent : Theme.TextDim);
    }
}

/// <summary>Pasek narzędzi: nawigacja, pasek adresu, zegar i przyciski po prawej.</summary>
internal sealed class Toolbar : ChromeControl
{
    public RoundButton Back { get; } = new() { Icon = IconKind.Back };
    public RoundButton Forward { get; } = new() { Icon = IconKind.Forward };
    public RoundButton Reload { get; } = new() { Icon = IconKind.Reload };
    public RoundButton Home { get; } = new() { Icon = IconKind.Home };
    public AddressBar Address { get; } = new();
    public ClockLabel Clock { get; } = new();
    public RoundButton Shield { get; } = new() { Icon = IconKind.Shield };
    public RoundButton Downloads { get; } = new() { Icon = IconKind.Download };
    public RoundButton Menu { get; } = new() { Icon = IconKind.Menu };
    public RoundButton Profile { get; } = new();

    public int ClockWidthDip { get; set; } = 64;

    public Toolbar()
    {
        Controls.AddRange(new Control[]
        {
            Back, Forward, Reload, Home, Address, Clock, Shield, Downloads, Menu, Profile,
        });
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

        var x = pad;
        foreach (var b in new[] { Back, Forward, Reload, Home })
        {
            b.SetBounds(x, y, bs, bs);
            x += bs + gap;
        }
        var left = x + (int)(8 * sc);

        var r = Width - pad;
        foreach (var b in new[] { Profile, Menu, Downloads, Shield })
        {
            r -= bs;
            b.SetBounds(r, y, bs, bs);
            r -= gap;
        }

        if (Clock.Visible)
        {
            var cw = (int)(ClockWidthDip * sc);
            r -= cw;
            Clock.SetBounds(r, y, cw, bs);
            r -= gap;
        }

        var ah = (int)(38 * sc);
        var right = r - (int)(6 * sc);
        Address.SetBounds(left, (Height - ah) / 2, Math.Max(120, right - left), ah);
    }

    protected override void OnPaint(PaintEventArgs e) => Begin(e.Graphics);
}

/// <summary>Pasek kart: półokrągłe karty, ikony stron, przycisk zamykania i „+”.</summary>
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

    private RectangleF TabRect(int i)
    {
        var w = TabWidth();
        return new RectangleF(10f * Sc + i * (w + 2f * Sc), 5f * Sc, w, Height - 10f * Sc);
    }

    private RectangleF PlusRect()
    {
        var size = 30f * Sc;
        var last = TabRect(Math.Max(0, _items.Count - 1));
        var x = Math.Min(last.Right + 4f * Sc, Width - size - 6f * Sc);
        return new RectangleF(x, (Height - size) / 2f, size, size);
    }

    private RectangleF CloseRect(RectangleF tab)
    {
        var s = 18f * Sc;
        return new RectangleF(tab.Right - s - 8f * Sc, tab.Y + (tab.Height - s) / 2f, s, s);
    }

    private int HitTab(Point p, out bool onClose)
    {
        onClose = false;
        for (var i = 0; i < _items.Count; i++)
        {
            var r = TabRect(i);
            if (!r.Contains(p)) continue;
            onClose = (i == _selected || i == _hover) && CloseRect(r).Contains(p);
            return i;
        }
        return -1;
    }

    // ---------- rysowanie ----------

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Begin(g);
        for (var i = 0; i < _items.Count; i++) DrawTab(g, i);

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
        var selected = i == _selected;
        var hover = i == _hover;

        if (selected || hover)
        {
            using var path = Gfx.Round(r, 11f * Sc);
            using var fill = new SolidBrush(selected ? Theme.TabActive : Theme.TabHover);
            g.FillPath(fill, path);
        }

        var x = r.X + 12f * Sc;
        var s = 16f * Sc;
        var icon = new RectangleF(x, r.Y + (r.Height - s) / 2f, s, s);

        if (item.Loading)
        {
            using var pen = new Pen(Theme.Accent, 2f * Sc) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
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
                new RectangleF(textLeft, r.Y, textRight - textLeft, r.Height), Gfx.LeftFmt);
        }

        if (showClose)
        {
            var cr = CloseRect(r);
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

        using var font = new Font(Font.FontFamily, 9f);
        var items = _store?.Items ?? new List<Bookmark>();

        if (items.Count == 0)
        {
            using var hint = new SolidBrush(Theme.TextDim);
            g.DrawString("Kliknij gwiazdkę w pasku adresu (Ctrl+D), aby dodać zakładkę.", font, hint,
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

            if (i == _hover)
            {
                using var path = Gfx.Round(rect, h / 2f);
                using var fill = new SolidBrush(Theme.ChipHover);
                g.FillPath(fill, path);
            }
            else
            {
                using var path = Gfx.Round(rect, h / 2f);
                using var fill = new SolidBrush(Theme.Chip);
                g.FillPath(fill, path);
            }

            // kolorowa kropka z pierwszą literą (zamiast ikony strony)
            var dot = new RectangleF(rect.X + 7f * Sc, rect.Y + (h - 16f * Sc) / 2f, 16f * Sc, 16f * Sc);
            using (var db = new SolidBrush(Gfx.ColorFor(text)))
                g.FillEllipse(db, dot);
            using (var lf = new Font(Font.FontFamily, 7.5f, FontStyle.Bold))
                g.DrawString(text.Trim().Length > 0 ? text.Trim()[..1].ToUpperInvariant() : "?", lf,
                    Brushes.White, dot, Gfx.CenterFmt);

            using (var tb = new SolidBrush(Theme.Text))
                g.DrawString(text, font, tb,
                    new RectangleF(dot.Right + 6f * Sc, rect.Y, rect.Right - dot.Right - 10f * Sc, h), Gfx.LeftFmt);

            x += w + 6f * Sc;
        }

        if (_overflowFrom >= 0)
        {
            _overflowRect = new RectangleF(x, y, 30f * Sc, h);
            using var path = Gfx.Round(_overflowRect, h / 2f);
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
