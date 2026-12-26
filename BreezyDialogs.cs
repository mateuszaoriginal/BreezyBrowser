using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace WindBrowser;

internal enum ButtonKind { Normal, Primary, Danger }

/// <summary>Zaokrąglony przycisk w stylu Breezy z płynnym podświetleniem.</summary>
internal sealed class PillButton : ChromeControl, IAnimated
{
    private float _hoverT, _pressT;
    private bool _hover, _pressed;
    private string _label = "";

    public ButtonKind Kind { get; set; } = ButtonKind.Normal;

    public string Label
    {
        get => _label;
        set { _label = value; Invalidate(); }
    }

    public PillButton()
    {
        Cursor = Cursors.Hand;
        Height = 38;
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    public bool Step(float dt)
    {
        if (IsDisposed) return false;
        var busy = AnimClock.Move(ref _hoverT, _hover && Enabled ? 1f : 0f, dt);
        busy |= AnimClock.Move(ref _pressT, _pressed ? 1f : 0f, dt, 0.01f, _pressed ? 30f : 12f);
        Invalidate();
        return busy;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) AnimClock.Cancel(this);
        base.Dispose(disposing);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; AnimClock.Request(this); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; _pressed = false; AnimClock.Request(this); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _pressed = true; AnimClock.Request(this); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _pressed = false; AnimClock.Request(this); }

    protected override void PaintChrome(PaintEventArgs e)
    {
        var g = e.Graphics;
        Begin(g);
        var rect = new RectangleF(1, 1, Width - 3, Height - 3);
        using var path = Gfx.Round(rect, Gfx.Rad(rect.Height / 2f));

        Color fill, text, border;
        switch (Kind)
        {
            case ButtonKind.Primary:
                fill = Theme.Accent;
                text = Theme.ReadableOn(fill);
                border = Color.Transparent;
                break;
            case ButtonKind.Danger:
                fill = Color.FromArgb(0, 0, 0, 0);
                text = Theme.Dark ? Color.FromArgb(0xFF, 0x9A, 0x94) : Color.FromArgb(0xB4, 0x2B, 0x2B);   // czytelne też na jasnym tle
                border = Color.FromArgb(150, text);
                break;
            default:
                fill = Theme.Chip;
                text = Theme.Text;
                border = Color.FromArgb(90, Theme.PillBorder);
                break;
        }

        if (!Enabled) fill = Color.FromArgb(fill.A * 2 / 5, fill);
        using (var b = new SolidBrush(fill)) g.FillPath(b, path);
        if (_hoverT > 0.01f)
        {
            var overlay = Kind == ButtonKind.Primary ? Color.FromArgb(46, 255, 255, 255) : Theme.ChipHover;
            using var b = new SolidBrush(AnimClock.Fade(overlay, _hoverT));
            g.FillPath(b, path);
        }
        if (border.A > 0)
        {
            using var pen = new Pen(border, 1f);
            g.DrawPath(pen, path);
        }
        if (_pressT > 0.05f)
        {
            using var b = new SolidBrush(Color.FromArgb((int)(40 * _pressT), 0, 0, 0));
            g.FillPath(b, path);
        }

        var color = Enabled ? text : Color.FromArgb(110, text);
        using var tb = new SolidBrush(color);
        g.DrawString(_label, Kind == ButtonKind.Primary ? UiFonts.UiBold : UiFonts.Ui, tb, rect, Gfx.CenterFmt);
    }
}

/// <summary>Pole tekstowe w zaokrąglonej ramce z poświatą po kliknięciu.</summary>
internal sealed class FieldBox : ChromeControl
{
    public TextBox Box { get; } = new() { BorderStyle = BorderStyle.None };
    /// <summary>Ikona po lewej (np. lupa w polu wyszukiwania).</summary>
    public IconKind Icon { get; set; } = IconKind.None;

    public FieldBox()
    {
        Height = 40;
        Controls.Add(Box);
        Box.GotFocus += (_, _) => Invalidate();
        Box.LostFocus += (_, _) => Invalidate();
    }

    protected override void OnThemeChanged()
    {
        Box.BackColor = Theme.Pill;
        Box.ForeColor = Theme.Text;
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        Box.Font = UiFonts.Ui;
        Box.Left = (int)((Icon == IconKind.None ? 16 : 40) * Sc);
        Box.Width = Math.Max(20, Width - Box.Left - (int)(16 * Sc));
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
        var rect = new RectangleF(2, 2, Width - 5, Height - 5);
        using var path = Gfx.Round(rect, Gfx.Rad(rect.Height / 2f));
        if (Box.Focused)
        {
            foreach (var (w, a) in new[] { (5f, 24), (3f, 40) })
            {
                using var glow = new Pen(Color.FromArgb(a, Theme.Accent), w) { LineJoin = LineJoin.Round };
                g.DrawPath(glow, path);
            }
        }
        using (var fill = new SolidBrush(Theme.Pill)) g.FillPath(fill, path);
        using var border = new Pen(Box.Focused ? Theme.Accent : Color.FromArgb(110, Theme.PillBorder), Box.Focused ? 1.5f : 1f);
        g.DrawPath(border, path);
        if (Icon != IconKind.None)
            Icons.Draw(g, Icon, new RectangleF(15f * Sc, (Height - 16f * Sc) / 2f, 16f * Sc, 16f * Sc), Theme.TextDim);
    }
}

/// <summary>Podstawa okien dialogowych w stylu Breezy: bez systemowego paska tytułu, z zaokrągleniem i własnym nagłówkiem.</summary>
internal class BreezyForm : Form, IAnimated
{
    protected readonly Theme Palette;
    private const int HeaderHeight = 48;
    private bool _hoverClose;

    protected BreezyForm(Theme theme, string title, Size size)
    {
        Palette = theme;
        Text = title + " – " + AppInfo.Name;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.None;   // skalowanie do ustawień Windows robi ScaleOnce
        Font = UiFonts.Create(9.5f);
        BackColor = theme.Menu;
        ForeColor = theme.Text;
        ClientSize = _design = size;
        DoubleBuffered = true;
        KeyPreview = true;
        Title = title;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) Close();
        };
        SizeChanged += (_, _) => RoundCorners();
        if (AnimClock.Enabled) Opacity = 0.0;
        Shown += (_, _) =>
        {
            if (!AnimClock.Enabled)
            {
                Opacity = 1.0;
                return;
            }
            _rest = Location;
            _open = 0f;
            AnimClock.Request(this);
        };
        FormClosed += (_, _) => AnimClock.Cancel(this);
    }

    private float _open = 1f;
    private Point _rest;

    /// <summary>Okno miękko się pojawia i unosi o kilka pikseli (ok. 0,3 s).</summary>
    public bool Step(float dt)
    {
        if (IsDisposed) return false;
        _open = Math.Min(1f, _open + dt / 0.3f);
        var t = AnimClock.EaseOut(_open);
        Opacity = t;
        Location = new Point(_rest.X, _rest.Y + (int)((1f - t) * 14f * Sc));
        return _open < 1f;
    }

    protected string Title { get; }

    protected float Sc => DeviceDpi / 96f;

    protected RectangleF CloseRect =>
        new(Width - 44f * Sc, 8f * Sc, 32f * Sc, 32f * Sc);

    private void RoundCorners()
    {
        try
        {
            using var path = Gfx.Round(new RectangleF(0, 0, Width, Height), 16f * Sc);
            Region = new Region(path);
        }
        catch
        {
            // prostokątne okno też jest w porządku
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ScaleOnce();
        RoundCorners();
    }

    private bool _scaled;
    private readonly Size _design;   // rozmiar zaprojektowany dla skali 100%

    /// <summary>Okna są projektowane dla skali 100%; tu rozmiar i położenie wszystkiego rosną do skali ekranu.</summary>
    private void ScaleOnce()
    {
        if (_scaled) return;
        _scaled = true;
        var sc = Sc;
        var room = (int)(Screen.FromControl(Owner ?? this).WorkingArea.Height * 0.96f);
        var height = (int)(_design.Height * sc);
        if (Math.Abs(sc - 1f) < 0.01f && height <= room) return;
        SuspendLayout();
        foreach (Control c in Controls)
            c.SetBounds((int)(c.Left * sc), (int)(c.Top * sc), (int)(c.Width * sc), (int)(c.Height * sc));
        if (height > room)
        {
            // mały ekran przy dużej skali: skracamy najwyższy element (listę), a przyciski pod nim podjeżdżają
            var over = height - room;
            var tall = Controls.Cast<Control>().OrderByDescending(c => c.Height).FirstOrDefault();
            if (tall != null && tall.Height - over > 120 * sc)
            {
                foreach (Control c in Controls)
                {
                    if (c.Top >= tall.Bottom) c.Top -= over;
                }
                tall.Height -= over;
                height = room;
            }
        }
        ClientSize = new Size((int)(_design.Width * sc), height);
        ResumeLayout(true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        try
        {
            var g = e.Graphics;
            Gfx.Smooth(g);
            using (var title = new SolidBrush(Palette.Text))
                g.DrawString(Title, UiFonts.Heading, title, new RectangleF(24f * Sc, 0, Width - 90f * Sc, HeaderHeight * Sc), Gfx.LeftFmt);

            var c = CloseRect;
            if (_hoverClose)
            {
                using var hover = new SolidBrush(Palette.ButtonHover);
                g.FillEllipse(hover, c);
            }
            Icons.Draw(g, IconKind.Close, RectangleF.Inflate(c, -9f * Sc, -9f * Sc), Palette.Text);

            using var sep = new Pen(Color.FromArgb(70, Palette.Separator), 1f);
            g.DrawLine(sep, 20f * Sc, HeaderHeight * Sc, Width - 20f * Sc, HeaderHeight * Sc);
            using var border = new Pen(Color.FromArgb(160, Palette.Separator), 1.5f);
            using var path = Gfx.Round(new RectangleF(0.75f, 0.75f, Width - 1.5f, Height - 1.5f), 16f * Sc);
            g.DrawPath(border, path);
        }
        catch (Exception ex)
        {
            ErrorLog.Paint(ex, GetType().Name);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var over = CloseRect.Contains(e.Location);
        if (over != _hoverClose)
        {
            _hoverClose = over;
            Invalidate(Rectangle.Round(CloseRect));
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverClose)
        {
            _hoverClose = false;
            Invalidate(Rectangle.Round(CloseRect));
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && CloseRect.Contains(e.Location)) Close();
    }

    protected override void WndProc(ref Message m)
    {
        const int WmNcHitTest = 0x0084, HtCaption = 2, HtClient = 1;
        if (m.Msg == WmNcHitTest)
        {
            base.WndProc(ref m);
            if (m.Result == (IntPtr)HtClient)
            {
                var l = m.LParam.ToInt64();
                var p = PointToClient(new Point((short)(l & 0xFFFF), (short)((l >> 16) & 0xFFFF)));
                if (p.Y < HeaderHeight * Sc && !CloseRect.Contains(p)) m.Result = (IntPtr)HtCaption; // przeciąganie za nagłówek
            }
            return;
        }
        base.WndProc(ref m);
    }

    protected int Top0 => (int)(HeaderHeight * Sc) + (int)(18 * Sc);

    protected PillButton MakeButton(string text, ButtonKind kind, Action onClick)
    {
        var button = new PillButton { Label = text, Kind = kind, Backdrop = Palette.Menu, Theme = Palette };
        button.Click += (_, _) => onClick();
        return button;
    }
}

/// <summary>Małe okno z jednym lub kilkoma polami tekstowymi (edycja zakładki, nowy folder, nowy kafelek).</summary>
internal sealed class FieldsDialog : BreezyForm
{
    private readonly List<FieldBox> _fields = new();

    private FieldsDialog(Theme theme, string title, (string Label, string Value)[] fields, string okText)
        : base(theme, title, new Size(460, 118 + fields.Length * 82))
    {
        var y = 64;
        foreach (var (label, value) in fields)
        {
            var caption = new Label
            {
                Text = label,
                ForeColor = theme.TextDim,
                BackColor = theme.Menu,
                Font = UiFonts.Small,
                AutoSize = true,
                Location = new Point(26, y),
            };
            var field = new FieldBox { Backdrop = theme.Menu, Theme = theme, Location = new Point(22, y + 20), Width = 416 };
            field.Box.Text = value;
            Controls.Add(caption);
            Controls.Add(field);
            _fields.Add(field);
            y += 82;
        }

        var ok = MakeButton(okText, ButtonKind.Primary, () => DialogResult = DialogResult.OK);
        var cancel = MakeButton("Anuluj", ButtonKind.Normal, () => DialogResult = DialogResult.Cancel);
        ok.SetBounds(438 - 120, ClientSize.Height - 58, 120, 38);
        cancel.SetBounds(438 - 120 - 8 - 100, ClientSize.Height - 58, 100, 38);
        Controls.Add(ok);
        Controls.Add(cancel);
        AcceptButton = null;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                DialogResult = DialogResult.OK;
            }
        };
        Shown += (_, _) =>
        {
            _fields[0].Box.Focus();
            _fields[0].Box.SelectAll();
        };
    }

    /// <summary>Zwraca wpisane wartości albo null po anulowaniu.</summary>
    public static string[]? Ask(IWin32Window owner, Theme theme, string title, string okText, params (string Label, string Value)[] fields)
    {
        using var dialog = new FieldsDialog(theme, title, fields, okText);
        return dialog.ShowDialog(owner) == DialogResult.OK
            ? dialog._fields.Select(f => f.Box.Text.Trim()).ToArray()
            : null;
    }
}

/// <summary>Pytanie albo krótka informacja w stylu Breezy (zamiast systemowego okienka).</summary>
internal sealed class ConfirmDialog : BreezyForm
{
    private readonly string _text;

    private ConfirmDialog(Theme theme, string title, string text, string okText, string? cancelText, bool danger)
        : base(theme, title, new Size(460, 214))
    {
        _text = text;
        var ok = MakeButton(okText, danger ? ButtonKind.Danger : ButtonKind.Primary, () => DialogResult = DialogResult.OK);
        ok.SetBounds(438 - 160, 156, 160, 38);
        Controls.Add(ok);
        if (cancelText != null)
        {
            var cancel = MakeButton(cancelText, ButtonKind.Normal, () => DialogResult = DialogResult.Cancel);
            cancel.SetBounds(438 - 160 - 8 - 110, 156, 110, 38);
            Controls.Add(cancel);
        }
        KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter || danger) return;   // usuwania nie potwierdza przypadkowy Enter
            e.SuppressKeyPress = true;
            DialogResult = DialogResult.OK;
        };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var text = new SolidBrush(Palette.Text);
        e.Graphics.DrawString(_text, UiFonts.Body, text, new RectangleF(24f * Sc, 66f * Sc, Width - 48f * Sc, 82f * Sc), Gfx.WrapFmt);
    }

    public static bool Ask(IWin32Window owner, Theme theme, string title, string text, string okText, bool danger = false)
    {
        using var dialog = new ConfirmDialog(theme, title, text, okText, "Anuluj", danger);
        return dialog.ShowDialog(owner) == DialogResult.OK;
    }

    public static void Tell(IWin32Window owner, Theme theme, string title, string text)
    {
        using var dialog = new ConfirmDialog(theme, title, text, "OK", null, false);
        dialog.ShowDialog(owner);
    }
}

/// <summary>Wiersz z opisem i przełącznikiem (tak samo wygląda w Ustawieniach).</summary>
internal sealed class SwitchRow : ChromeControl, IAnimated
{
    private bool _checked, _hover;
    private float _t, _hoverT;

    public string Title { get; set; } = "";
    public string Detail { get; set; } = "";
    public event Action? CheckedChanged;

    public SwitchRow() => Cursor = Cursors.Hand;

    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            if (AnimClock.Enabled && IsHandleCreated) AnimClock.Request(this);
            else _t = value ? 1f : 0f;
            Invalidate();
            CheckedChanged?.Invoke();
        }
    }

    public bool Step(float dt)
    {
        if (IsDisposed) return false;
        var busy = AnimClock.Move(ref _t, _checked ? 1f : 0f, dt, 0.004f, 13f);
        busy |= AnimClock.Move(ref _hoverT, _hover ? 1f : 0f, dt);
        Invalidate();
        return busy;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) AnimClock.Cancel(this);
        base.Dispose(disposing);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; AnimClock.Request(this); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; AnimClock.Request(this); }
    protected override void OnClick(EventArgs e) { base.OnClick(e); Checked = !Checked; }

    protected override void PaintChrome(PaintEventArgs e)
    {
        var g = e.Graphics;
        Begin(g);
        var sc = Sc;
        if (_hoverT > 0.01f)
        {
            using var path = Gfx.Round(new RectangleF(0, 1f * sc, Width - 1f, Height - 2f * sc), Gfx.Rad(12f * sc));
            using var hb = new SolidBrush(AnimClock.Fade(Theme.Chip, _hoverT));
            g.FillPath(hb, path);
        }
        using (var tb = new SolidBrush(Theme.Text))
            g.DrawString(Title, UiFonts.Ui, tb, new RectangleF(10f * sc, 5f * sc, Width - 84f * sc, 21f * sc), Gfx.LeftFmt);
        using (var db = new SolidBrush(Theme.TextDim))
            g.DrawString(Detail, UiFonts.Small, db, new RectangleF(10f * sc, 25f * sc, Width - 84f * sc, 19f * sc), Gfx.LeftFmt);

        var track = new RectangleF(Width - 56f * sc, (Height - 24f * sc) / 2f, 44f * sc, 24f * sc);
        using (var path = Gfx.Round(track, track.Height / 2f))
        using (var fill = new SolidBrush(Theme.Mix(Theme.Mix(Theme.Menu, Theme.Text, 0.28), Theme.Accent, _t)))
            g.FillPath(fill, path);
        var knob = 18f * sc;
        using var white = new SolidBrush(Theme.Mix(Color.White, Theme.ReadableOn(Theme.Accent), _t * (Theme.Dark ? 0.85 : 0)));
        g.FillEllipse(white, track.X + 3f * sc + (track.Width - knob - 6f * sc) * _t, track.Y + 3f * sc, knob, knob);
    }
}

/// <summary>Kilka opcji obok siebie; tło wybranej płynnie przejeżdża na nowe miejsce.</summary>
internal sealed class SegmentBar : ChromeControl, IAnimated
{
    private readonly string[] _items;
    private int _selected, _hover = -1;
    private float _x = -1f;

    public SegmentBar(params string[] items)
    {
        _items = items;
        Cursor = Cursors.Hand;
    }

    public int Selected
    {
        get => _selected;
        set
        {
            _selected = Math.Clamp(value, 0, _items.Length - 1);
            if (!IsHandleCreated) _x = _selected;
            AnimClock.Request(this);
            Invalidate();
        }
    }

    private RectangleF Cell(float i)
    {
        var w = (Width - 8f * Sc) / _items.Length;
        return new RectangleF(4f * Sc + w * i, 4f * Sc, w, Height - 9f * Sc);
    }

    public bool Step(float dt)
    {
        if (IsDisposed) return false;
        var busy = AnimClock.Move(ref _x, _selected, dt, 0.003f, 12f);
        Invalidate();
        return busy;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) AnimClock.Cancel(this);
        base.Dispose(disposing);
    }

    private int IndexAt(Point p) => Math.Clamp((int)(p.X * _items.Length / Math.Max(1f, Width)), 0, _items.Length - 1);
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); _hover = IndexAt(e.Location); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = -1; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Selected = IndexAt(e.Location); }

    protected override void PaintChrome(PaintEventArgs e)
    {
        var g = e.Graphics;
        Begin(g);
        using (var path = Gfx.Round(new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f), Gfx.Rad(Height / 2f)))
        {
            using var back = new SolidBrush(Theme.Chip);
            g.FillPath(back, path);
        }
        using (var path = Gfx.Round(Cell(_x < 0f ? _selected : _x), Gfx.Rad(Height / 2f)))
        {
            using var fill = new SolidBrush(Theme.Accent);
            g.FillPath(fill, path);
        }
        for (var i = 0; i < _items.Length; i++)
        {
            using var tb = new SolidBrush(i == _selected ? Theme.ReadableOn(Theme.Accent) : i == _hover ? Theme.Text : Theme.TextDim);
            g.DrawString(_items[i], i == _selected ? UiFonts.UiBold : UiFonts.Ui, tb, Cell(i), Gfx.CenterFmt);
        }
    }
}

/// <summary>Ikona strony z pamięci podręcznej, a gdy jej nie ma – litera na kolorowym tle.</summary>
internal static class SiteIcon
{
    private sealed class Tone
    {
        public bool Dark;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Image, Tone> Tones = new();

    /// <summary>Czy ikona jest prawie cała czarna (np. GitHub) – na ciemnym pasku dostaje wtedy jasną podkładkę.</summary>
    private static bool IsDark(Image icon)
    {
        if (Tones.TryGetValue(icon, out var known)) return known.Dark;
        var tone = new Tone();
        try
        {
            using var small = new Bitmap(icon, 12, 12);
            double sum = 0, weight = 0;
            for (var y = 0; y < 12; y++)
            {
                for (var x = 0; x < 12; x++)
                {
                    var c = small.GetPixel(x, y);
                    sum += (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) * c.A;
                    weight += c.A;
                }
            }
            // przezroczyste tło + ciemny znak; ikony z własnym, pełnym tłem zostają bez zmian
            tone.Dark = weight > 255 * 8 && weight < 255 * 132 && sum / weight < 70;
        }
        catch
        {
            // nietypowa ikona: bez podkładki
        }
        Tones.AddOrUpdate(icon, tone);
        return tone.Dark;
    }

    /// <summary>Jasna podkładka pod ciemną ikonę w ciemnym motywie.</summary>
    public static void Plate(Graphics g, RectangleF box, Image icon, bool darkTheme, float alpha = 1f)
    {
        if (!darkTheme || !IsDark(icon)) return;
        using var path = Gfx.Round(RectangleF.Inflate(box, box.Width * 0.1f, box.Width * 0.1f), box.Width * 0.34f);
        using var fill = new SolidBrush(AnimClock.Fade(Color.FromArgb(232, 240, 242, 243), alpha));
        g.FillPath(fill, path);
    }

    /// <summary>Litera witryny: pl.wikipedia.org → W, poczta.wp.pl → W.</summary>
    public static string LetterOf(string? url)
    {
        var site = SiteData.SiteOf(IconCache.HostOf(url));
        return site.Length > 0 ? site[..1].ToUpperInvariant() : "?";
    }

    public static void Draw(Graphics g, RectangleF box, string url, bool darkTheme)
    {
        var icon = IconCache.Get(url);
        if (icon != null)
        {
            try
            {
                Plate(g, box, icon, darkTheme);
                g.DrawImage(icon, box);
                return;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                // uszkodzona ikona: niżej litera
            }
        }
        var host = IconCache.HostOf(url);
        using var path = Gfx.Round(box, box.Width * 0.3f);
        using var fill = new SolidBrush(Gfx.ColorFor(host));
        g.FillPath(fill, path);
        g.DrawString(LetterOf(url), UiFonts.BookmarkInitial, Brushes.White, box, Gfx.CenterFmt);
    }
}

/// <summary>Okno „O programie” z numerem wersji i sprawdzaniem aktualizacji.</summary>
internal sealed class AboutForm : BreezyForm
{
    private readonly UpdateFlow _flow;
    private readonly Action _quit;
    private readonly PillButton _action;
    private readonly Image? _logo;

    public AboutForm(Theme theme, UpdateFlow flow, Action quit)
        : base(theme, "O programie", new Size(500, 360))
    {
        _flow = flow;
        _quit = quit;
        try { _logo = new Icon(Icon ?? SystemIcons.Application, 64, 64).ToBitmap(); } catch { /* bez logo */ }

        _action = MakeButton("Sprawdź aktualizacje", ButtonKind.Primary, OnAction);
        var close = MakeButton("Zamknij", ButtonKind.Normal, Close);
        _action.SetBounds(26, 292, 230, 40);
        close.SetBounds(266, 292, 110, 40);
        Controls.Add(_action);
        Controls.Add(close);

        _flow.Changed += OnFlowChanged;
        FormClosed += (_, _) => _flow.Changed -= OnFlowChanged;
        UpdateAction();
    }

    private void OnFlowChanged()
    {
        if (IsDisposed) return;
        if (InvokeRequired) BeginInvoke(new Action(OnFlowChanged));
        else
        {
            UpdateAction();
            Invalidate();
        }
    }

    private void UpdateAction()
    {
        _action.Enabled = _flow.State is not (UpdateState.Checking or UpdateState.Downloading or UpdateState.Installing);
        _action.Label = _flow.State switch
        {
            UpdateState.Available when _flow.Info is { AssetUrl.Length: > 0 } && Updater.IsInstalled => "Pobierz i zainstaluj",
            UpdateState.Available => "Otwórz stronę wydania",
            UpdateState.Checking => "Sprawdzam…",
            UpdateState.Downloading => "Pobieram…",
            UpdateState.Installing => "Instaluję…",
            _ => "Sprawdź aktualizacje",
        };
    }

    private async void OnAction()
    {
        try
        {
            if (_flow.State == UpdateState.Available)
            {
                if (await _flow.InstallAsync()) _quit();
            }
            else
            {
                await _flow.CheckAsync();
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Report(ex, "okno O programie");
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        try
        {
            var g = e.Graphics;
            Gfx.Smooth(g);
            var s = Sc;
            if (_logo != null) g.DrawImage(_logo, new RectangleF(28 * s, 72 * s, 72 * s, 72 * s));

            using var name = new SolidBrush(Palette.Text);
            using var dim = new SolidBrush(Palette.TextDim);
            g.DrawString(AppInfo.Name, UiFonts.Title, name, new PointF(116 * s, 76 * s));
            g.DrawString("Wersja " + AppInfo.Version, UiFonts.Ui, name, new PointF(118 * s, 108 * s));
            g.DrawString("Silnik: Chromium (Microsoft Edge WebView2)", UiFonts.Small, dim, new PointF(118 * s, 132 * s));
            g.DrawString("Profil: " + Profiles.Current, UiFonts.Small, dim, new PointF(118 * s, 152 * s));

            var status = string.IsNullOrEmpty(_flow.Text) ? "Kliknij „Sprawdź aktualizacje”, aby zobaczyć, czy jest nowsza wersja." : _flow.Text;
            var color = _flow.State == UpdateState.Error ? Color.FromArgb(0xFF, 0x8A, 0x8A)
                : _flow.State == UpdateState.Available ? Palette.Accent : Palette.TextDim;
            using var sb = new SolidBrush(color);
            g.DrawString(status, UiFonts.Ui, sb, new RectangleF(28 * s, 190 * s, Width - 56 * s, 52 * s), Gfx.WrapFmt);

            if (_flow.State == UpdateState.Downloading)
            {
                var bar = new RectangleF(28 * s, 252 * s, Width - 56 * s, 8 * s);
                using var back = Gfx.Round(bar, 4 * s);
                using var bb = new SolidBrush(Palette.Chip);
                g.FillPath(bb, back);
                var fill = new RectangleF(bar.X, bar.Y, Math.Max(8 * s, bar.Width * (float)_flow.Progress), bar.Height);
                using var fp = Gfx.Round(fill, 4 * s);
                using var fb = new SolidBrush(Palette.Accent);
                g.FillPath(fb, fp);
            }

            using var small = new SolidBrush(Color.FromArgb(150, Palette.TextDim));
            g.DrawString("Dane i ustawienia zostają przy aktualizacji w " + Profiles.Root, UiFonts.Small, small,
                new RectangleF(28 * s, 334 * s, Width - 56 * s, 22 * s), Gfx.LeftFmt);
        }
        catch (Exception ex)
        {
            ErrorLog.Paint(ex, "AboutForm");
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _logo?.Dispose();
        base.Dispose(disposing);
    }
}
