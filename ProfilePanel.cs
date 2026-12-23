using System.Drawing.Drawing2D;

namespace WindBrowser;

/// <summary>
/// Panel profilu: otwiera się pod kółkiem z literą. Pokazuje nazwę bieżącego profilu, listę profili do przełączenia,
/// „Nowy profil…” i „Ustawienia”. Zamyka się po kliknięciu poza nim (także w treść strony), Esc, zmianie karty i
/// dezaktywacji okna. Wygląd jak menu: szare szkło motywu, zaokrąglone rogi, płynne podświetlanie pozycji.
/// </summary>
internal sealed class ProfilePanel : Form, IAnimated
{
    private sealed class Row
    {
        public string Text = "";
        public string Hint = "";
        public IconKind Icon = IconKind.None;
        public bool Checked, Header, Separator;
        public Action? Click;
        public RectangleF Bounds;
        public float HoverT;
    }

    private static ProfilePanel? _open;

    private readonly Theme _theme;
    private readonly List<Row> _rows = new();
    private Row? _hover;
    private bool _closing;
    private bool _nativeRound;

    private float Sc => DeviceDpi / 96f;

    /// <summary>Zamyka otwarty panel (zmiana karty, dezaktywacja okna głównego).</summary>
    public static void CloseCurrent()
    {
        try { _open?.Close(); } catch { /* już zamknięty */ }
    }

    public ProfilePanel(Theme theme, Action openSettings, Action newProfile)
    {
        _theme = theme;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        KeyPreview = true;
        DoubleBuffered = true;
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = theme.Menu;
        ForeColor = theme.Text;
        Font = UiFonts.Create(9.5f);
        Opacity = MenuFader.Translucency;   // lekko półprzezroczysty, jak pozostałe menu

        // nagłówek: duży awatar i nazwa profilu
        _rows.Add(new Row { Header = true, Text = Profiles.Current, Hint = "Bieżący profil" });

        _rows.Add(new Row { Separator = true });
        foreach (var name in Profiles.All())
        {
            var n = name;
            var isCurrent = n == Profiles.Current;
            _rows.Add(new Row
            {
                Text = n,
                Hint = isCurrent ? "" : "Otwórz w nowym oknie",
                Checked = isCurrent,
                Click = () => { if (!isCurrent) Profiles.Launch(n); },
            });
        }
        _rows.Add(new Row { Separator = true });
        _rows.Add(new Row { Text = "Nowy profil…", Icon = IconKind.Plus, Click = newProfile });
        _rows.Add(new Row { Text = "Ustawienia profilu", Icon = IconKind.Gear, Click = openSettings });

        ClientSize = new Size((int)(300 * Sc), (int)(Layout() + 12 * Sc));

        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) Close();
        };
        Deactivate += (_, _) => CloseSoon();
        HandleCreated += (_, _) => _nativeRound = Dwm.RoundPopup(Handle, _theme);
        Shown += (_, _) =>
        {
            if (!_nativeRound) RoundRegion();
        };
        FormClosed += (_, _) =>
        {
            AnimClock.Cancel(this);
            MenuGuard.NoteClosed("profile");
            if (_open == this) _open = null;
        };
        _open = this;
    }

    /// <summary>Ustawia położenie pozycji i zwraca potrzebną wysokość.</summary>
    private float Layout()
    {
        var y = 8f * Sc;
        foreach (var row in _rows)
        {
            var h = row.Header ? 76f : row.Separator ? 11f : 40f;
            row.Bounds = new RectangleF(0, y, 300f * Sc, h * Sc);
            y += h * Sc;
        }
        return y;
    }

    private void CloseSoon()
    {
        if (_closing) return;
        _closing = true;
        BeginInvoke(new Action(() =>
        {
            try { Close(); } catch { /* już zamknięty */ }
        }));
    }

    private void RoundRegion()
    {
        try
        {
            using var path = Gfx.Round(new RectangleF(0, 0, Width, Height), 12f * Sc);
            Region = new Region(path);
        }
        catch
        {
            // prostokątny kształt też jest w porządku
        }
    }

    protected override bool ShowWithoutActivation => false;

    public bool Step(float dt)
    {
        if (IsDisposed) return false;
        var busy = false;
        foreach (var row in _rows)
        {
            if (row.Header || row.Separator) continue;
            busy |= AnimClock.Move(ref row.HoverT, row == _hover ? 1f : 0f, dt);
        }
        Invalidate();
        return busy;
    }

    private Row? HitRow(Point p) =>
        _rows.FirstOrDefault(r => !r.Header && !r.Separator && r.Bounds.Contains(p));

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var hit = HitRow(e.Location);
        if (hit != _hover)
        {
            _hover = hit;
            Cursor = hit != null ? Cursors.Hand : Cursors.Default;
            AnimClock.Request(this);
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = null;
        AnimClock.Request(this);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        var row = HitRow(e.Location);
        if (row?.Click == null) return;
        var action = row.Click;
        Close();
        // akcja po zamknięciu panelu (okna dialogowe nie mogą stać pod nim)
        SynchronizationContext.Current?.Post(_ =>
        {
            try { action(); }
            catch (Exception ex) { ErrorLog.Report(ex, "panel profilu"); }
        }, null);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        try
        {
            var g = e.Graphics;
            Gfx.Smooth(g);
            g.Clear(_theme.Menu);
            var sc = Sc;

            foreach (var row in _rows)
            {
                if (row.Separator)
                {
                    using var pen = new Pen(_theme.Separator, 1f);
                    var y = row.Bounds.Y + row.Bounds.Height / 2f;
                    g.DrawLine(pen, 14f * sc, y, Width - 14f * sc, y);
                    continue;
                }

                if (row.Header)
                {
                    var d = 48f * sc;
                    var circle = new RectangleF(18f * sc, row.Bounds.Y + (row.Bounds.Height - d) / 2f, d, d);
                    using (var halo = new Pen(Color.FromArgb(46, _theme.Accent), 4f * sc)) g.DrawEllipse(halo, circle);
                    using (var fill = new SolidBrush(_theme.Accent)) g.FillEllipse(fill, circle);
                    var letter = row.Text.Length > 0 ? row.Text[..1].ToUpperInvariant() : "?";
                    using (var lf = UiFonts.Create(16f, true))
                    using (var lb = new SolidBrush(Theme.ReadableOn(_theme.Accent)))
                        g.DrawString(letter, lf, lb, circle, Gfx.CenterFmt);

                    var tx = circle.Right + 14f * sc;
                    var tw = Width - tx - 16f * sc;
                    using (var nf = UiFonts.Create(12f, true))
                    using (var nb = new SolidBrush(_theme.Text))
                        g.DrawString(row.Text, UiFonts.For(row.Text, nf), nb, new RectangleF(tx, circle.Y + 2f * sc, tw, 24f * sc), Gfx.LeftFmt);
                    using (var hb = new SolidBrush(_theme.TextDim))
                        g.DrawString(row.Hint, UiFonts.Small, hb, new RectangleF(tx, circle.Y + 26f * sc, tw, 20f * sc), Gfx.LeftFmt);
                    continue;
                }

                var r = RectangleF.Inflate(row.Bounds, -6f * sc, -1f * sc);
                if (row.HoverT > 0.02f)
                {
                    using var path = Gfx.Round(r, 8f * sc);
                    using var hb = new SolidBrush(AnimClock.Fade(_theme.MenuHover, row.HoverT));
                    g.FillPath(hb, path);
                    using var edge = new Pen(AnimClock.Fade(Color.FromArgb(120, _theme.HoverBorder), row.HoverT), 1f);
                    g.DrawPath(edge, path);
                }

                var iconSize = 18f * sc;
                var iconRect = new RectangleF(r.X + 12f * sc, r.Y + (r.Height - iconSize) / 2f, iconSize, iconSize);
                if (row.Checked)
                {
                    Icons.Draw(g, IconKind.Check, iconRect, _theme.Accent);
                }
                else if (row.Icon != IconKind.None)
                {
                    Icons.Draw(g, row.Icon, iconRect, _theme.TextDim);
                }
                else
                {
                    // mały awatar innego profilu
                    var d = 18f * sc;
                    var c = new RectangleF(iconRect.X, iconRect.Y, d, d);
                    using var cb = new SolidBrush(Color.FromArgb(70, _theme.Text));
                    g.FillEllipse(cb, c);
                    using var lf = UiFonts.Create(7.5f, true);
                    using var lb = new SolidBrush(_theme.Text);
                    g.DrawString(row.Text.Length > 0 ? row.Text[..1].ToUpperInvariant() : "?", lf, lb, c, Gfx.CenterFmt);
                }

                var textLeft = iconRect.Right + 12f * sc;
                var hintWidth = row.Hint.Length > 0 ? 130f * sc : 0f;
                using (var tb = new SolidBrush(_theme.Text))
                    g.DrawString(row.Text, UiFonts.For(row.Text, UiFonts.Ui), tb,
                        new RectangleF(textLeft, r.Y, r.Right - textLeft - hintWidth - 8f * sc, r.Height), Gfx.LeftFmt);
                if (row.Hint.Length > 0)
                {
                    using var hb = new SolidBrush(_theme.TextDim);
                    g.DrawString(row.Hint, UiFonts.Small, hb,
                        new RectangleF(r.Right - hintWidth - 10f * sc, r.Y, hintWidth, r.Height), Gfx.RightFmt);
                }
            }

            if (!_nativeRound)
            {
                var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
                using var path = Gfx.Round(rect, 12f * sc);
                using var pen = new Pen(_theme.Separator, 1f);
                g.DrawPath(pen, path);
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Paint(ex, "ProfilePanel");
        }
    }
}
