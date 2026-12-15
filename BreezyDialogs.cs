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
        busy |= AnimClock.Move(ref _pressT, _pressed ? 1f : 0f, dt, 0.01f, 40f);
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
                text = Color.FromArgb(0xFF, 0x8A, 0x8A);
                border = Color.FromArgb(150, 0xFF, 0x6B, 0x6B);
                break;
            default:
                fill = Theme.Chip;
                text = Theme.Text;
                border = Color.FromArgb(90, Theme.PillBorder);
                break;
        }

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
        Box.Left = (int)(14 * Sc);
        Box.Width = Math.Max(20, Width - (int)(28 * Sc));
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
    }
}

/// <summary>Podstawa okien dialogowych w stylu Breezy: bez systemowego paska tytułu, z zaokrągleniem i własnym nagłówkiem.</summary>
internal class BreezyForm : Form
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
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font(UiFonts.Family, 9.5f);
        BackColor = theme.Menu;
        ForeColor = theme.Text;
        ClientSize = size;
        DoubleBuffered = true;
        KeyPreview = true;
        Title = title;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) Close();
        };
        SizeChanged += (_, _) => RoundCorners();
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
        RoundCorners();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        try
        {
            var g = e.Graphics;
            Gfx.Smooth(g);
            using (var title = new SolidBrush(Palette.Text))
                g.DrawString(Title, UiFonts.UiBold, title, new RectangleF(24f * Sc, 0, Width - 90f * Sc, HeaderHeight * Sc), Gfx.LeftFmt);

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
