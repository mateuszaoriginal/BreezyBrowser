using System.Drawing.Drawing2D;

namespace WindBrowser;

/// <summary>
/// Główne menu przeglądarki („⋯”): płynnie się rozwija i zwija, jest lekko półprzezroczyste i w kolorach motywu.
/// Pozycja „Motyw” rozsuwa w tym samym oknie listę motywów. Obsługuje mysz, kółko i klawiaturę (strzałki, Enter, Esc).
/// Zamyka się po kliknięciu poza nim (także w treść strony), Esc, zmianie karty i przejściu do innego programu.
/// </summary>
internal sealed class MainMenuPanel : Form, IAnimated
{
    public sealed class Entry
    {
        public string Text = "";
        public string Hint = "";
        public IconKind Icon = IconKind.None;
        public bool Checked, Separator, IsChild;
        public Color? Swatch;
        public Action? Click;
        public List<Entry>? Children;
        internal RectangleF Bounds;
        internal float HoverT;
    }

    private const float PanelWidth = 328f, RowHeight = 34f, LineHeight = 9f, Edge = 7f;
    private const float OpenSeconds = 0.22f, CloseSeconds = 0.16f;

    private static MainMenuPanel? _open;

    private readonly Theme _theme;
    private readonly List<Entry> _entries;
    private readonly Func<Keys, Action?> _shortcutFor;
    private Entry? _hover;
    private Action? _after;
    private float _openT, _expandT, _scroll, _contentHeight, _fullHeight;
    private RectangleF _groupClip;
    private bool _expanded, _closing, _finishing, _nativeRound;

    private float Sc => DeviceDpi / 96f;

    public static Entry Item(string text, IconKind icon, Action click, string hint = "", bool isChecked = false, Color? swatch = null) =>
        new() { Text = text, Icon = icon, Click = click, Hint = hint, Checked = isChecked, Swatch = swatch };

    public static Entry Line() => new() { Separator = true };

    public static Entry Expandable(string text, IconKind icon, string hint, IEnumerable<Entry> children)
    {
        var list = children.ToList();
        foreach (var child in list) child.IsChild = true;
        return new Entry { Text = text, Icon = icon, Hint = hint, Children = list };
    }

    /// <summary>Zamyka otwarte menu od razu (zmiana karty, zamykanie programu).</summary>
    public static void CloseCurrent()
    {
        var open = _open;
        if (open == null || open.IsDisposed) return;
        open._closing = open._finishing = true;
        try { open.Close(); } catch { /* już zamknięte */ }
    }

    public MainMenuPanel(Theme theme, IEnumerable<Entry> entries, Func<Keys, Action?> shortcutFor)
    {
        _theme = theme;
        _entries = entries.ToList();
        _shortcutFor = shortcutFor;

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = theme.Menu;
        ForeColor = theme.Text;
        SetStyle(ControlStyles.ResizeRedraw, true);

        Deactivate += (_, _) => Dismiss();
        HandleCreated += (_, _) => _nativeRound = Dwm.RoundPopup(Handle, _theme);
        SizeChanged += (_, _) => RoundRegion();
        FormClosed += (_, _) =>
        {
            AnimClock.Cancel(this);
            MenuGuard.NoteClosed("main");
            if (_open == this) _open = null;
        };
    }

    /// <summary>Pokazuje menu pod przyciskiem; anchor to prawy dolny róg przycisku na ekranie.</summary>
    public void ShowBelow(IWin32Window owner, Point anchor)
    {
        _open = this;
        var area = Screen.FromPoint(anchor).WorkingArea;
        Arrange();
        var width = (int)(PanelWidth * Sc);
        var x = Math.Clamp(anchor.X - width, area.Left + 4, Math.Max(area.Left + 4, area.Right - width - 4));
        var y = anchor.Y + (int)(4 * Sc);
        _fullHeight = area.Bottom - y - 8 * Sc;
        if (_fullHeight < 360 * Sc)
        {
            y = Math.Max(area.Top + 4, (int)(area.Bottom - _contentHeight - 8 * Sc));
            _fullHeight = area.Bottom - y - 8 * Sc;
        }

        var animate = AnimClock.Enabled;
        _openT = animate ? 0f : 1f;
        Bounds = new Rectangle(x, y, width, CurrentHeight());
        Opacity = animate ? 0.0 : MenuFader.Translucency;
        Show(owner);
        Activate();
        RoundRegion();
        if (animate) AnimClock.Request(this);
    }

    // ---------- układ i animacja ----------

    private static float Ease(float t) => 1f - (1f - t) * (1f - t) * (1f - t);

    private int CurrentHeight()
    {
        var visible = Math.Min(_contentHeight, _fullHeight);
        return Math.Max(8, (int)(visible * (0.3f + 0.7f * Ease(_openT))));
    }

    /// <summary>Ustawia położenie pozycji (z uwzględnieniem przewinięcia i rozsunięcia listy motywów).</summary>
    private void Arrange()
    {
        var sc = Sc;
        var width = PanelWidth * sc;
        var y = Edge * sc - _scroll;
        _groupClip = RectangleF.Empty;
        foreach (var entry in _entries)
        {
            var h = (entry.Separator ? LineHeight : RowHeight) * sc;
            entry.Bounds = new RectangleF(0, y, width, h);
            y += h;
            if (entry.Children == null) continue;

            var childY = y;
            foreach (var child in entry.Children)
            {
                child.Bounds = new RectangleF(0, childY, width, RowHeight * sc);
                childY += RowHeight * sc;
            }
            var shown = (childY - y) * _expandT;
            _groupClip = new RectangleF(0, y, width, shown);
            y += shown;
        }
        _contentHeight = y + _scroll + Edge * sc;
    }

    public bool Step(float dt)
    {
        if (IsDisposed || _finishing) return false;
        var busy = false;

        if (_closing)
        {
            _openT -= dt / CloseSeconds;
            if (_openT <= 0f)
            {
                _openT = 0f;
                FinishClose();
                return false;
            }
            busy = true;
        }
        else if (_openT < 1f)
        {
            _openT = Math.Min(1f, _openT + dt / OpenSeconds);
            busy = true;
        }

        busy |= AnimClock.Move(ref _expandT, _expanded ? 1f : 0f, dt, 0.004f, 14f);
        foreach (var entry in Selectable(true))
            busy |= AnimClock.Move(ref entry.HoverT, entry == _hover ? 1f : 0f, dt);

        Apply();
        return busy;
    }

    private void Apply()
    {
        Arrange();
        ClampScroll();
        var height = CurrentHeight();
        if (Height != height) Height = height;
        Opacity = MenuFader.Translucency * Math.Min(1f, _openT * 1.6f);
        Invalidate();
    }

    private void ClampScroll()
    {
        var max = Math.Max(0f, _contentHeight - _fullHeight);
        if (_scroll <= max) return;
        _scroll = max;
        Arrange();
    }

    /// <summary>Zwija menu z animacją, a potem wykonuje wybraną akcję.</summary>
    private void Dismiss(Action? after = null)
    {
        if (_closing) return;
        _closing = true;
        _after = after;
        MenuGuard.NoteClosed("main");
        if (AnimClock.Enabled) AnimClock.Request(this);
        else FinishClose();
    }

    private void FinishClose()
    {
        if (_finishing) return;
        _finishing = true;
        // zamykamy poza tykiem zegara animacji
        BeginInvoke(new Action(() =>
        {
            var action = _after;
            _after = null;
            try
            {
                Close();
                action?.Invoke();
            }
            catch (Exception ex)
            {
                ErrorLog.Report(ex, "menu główne");
            }
        }));
    }

    // ---------- wybieranie pozycji ----------

    private IEnumerable<Entry> Selectable(bool includeHidden = false)
    {
        foreach (var entry in _entries)
        {
            if (!entry.Separator) yield return entry;
            if (entry.Children == null || !(_expanded || includeHidden)) continue;
            foreach (var child in entry.Children) yield return child;
        }
    }

    private Entry? Hit(Point p)
    {
        foreach (var entry in Selectable())
        {
            if (entry.IsChild && !_groupClip.Contains(p)) continue;
            if (entry.Bounds.Contains(p)) return entry;
        }
        return null;
    }

    private void SetHover(Entry? entry)
    {
        if (entry == _hover) return;
        _hover = entry;
        Cursor = entry != null ? Cursors.Hand : Cursors.Default;
        AnimClock.Request(this);
        if (!AnimClock.Enabled)
        {
            foreach (var e in Selectable(true)) e.HoverT = e == _hover ? 1f : 0f;
        }
        Invalidate();
    }

    private void Activate(Entry entry)
    {
        if (_closing) return;
        if (entry.Children != null)
        {
            _expanded = !_expanded;
            if (!AnimClock.Enabled)
            {
                _expandT = _expanded ? 1f : 0f;
                Apply();
            }
            else AnimClock.Request(this);
            return;
        }
        if (entry.Click != null) Dismiss(entry.Click);
    }

    private void MoveSelection(int step)
    {
        var list = Selectable().ToList();
        if (list.Count == 0) return;
        var index = _hover == null ? -1 : list.IndexOf(_hover);
        index = index < 0 ? (step > 0 ? 0 : list.Count - 1) : (index + step + list.Count) % list.Count;
        SetHover(list[index]);

        // przewiń, jeśli zaznaczona pozycja jest poza oknem
        var bounds = list[index].Bounds;
        if (bounds.Bottom > Height) _scroll += bounds.Bottom - Height + Edge * Sc;
        else if (bounds.Top < 0) _scroll = Math.Max(0f, _scroll + bounds.Top - Edge * Sc);
        Apply();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Escape: Dismiss(); return true;
            case Keys.Down or Keys.Tab: MoveSelection(1); return true;
            case Keys.Up or (Keys.Shift | Keys.Tab): MoveSelection(-1); return true;
            case Keys.Enter or Keys.Space:
                if (_hover != null) Activate(_hover);
                return true;
            case Keys.Right:
                if (_hover?.Children != null && !_expanded) Activate(_hover);
                return true;
            case Keys.Left:
                if (_hover?.Children != null && _expanded) Activate(_hover);
                return true;
        }
        var shortcut = _shortcutFor(keyData);
        if (shortcut != null)
        {
            Dismiss(shortcut);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        SetHover(Hit(e.Location));
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        SetHover(null);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        var entry = Hit(e.Location);
        if (entry != null) Activate(entry);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        _scroll = Math.Max(0f, _scroll - e.Delta / 3f);
        Apply();
    }

    // ---------- rysowanie ----------

    private void RoundRegion()
    {
        if (_nativeRound) return;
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

    protected override void OnPaint(PaintEventArgs e)
    {
        try
        {
            var g = e.Graphics;
            Gfx.Smooth(g);
            g.Clear(_theme.Menu);
            var sc = Sc;

            // miękka plama światła w rogu – „matowe szkło”
            using (var glow = new GraphicsPath())
            {
                glow.AddEllipse(Width - 230f * sc, -130f * sc, 340f * sc, 260f * sc);
                var center = Color.FromArgb(_theme.Dark ? 42 : 34, _theme.Accent);
                using var brush = new PathGradientBrush(glow) { CenterColor = center, SurroundColors = new[] { Color.FromArgb(0, center) } };
                g.FillPath(brush, glow);
            }

            foreach (var entry in _entries)
            {
                DrawEntry(g, entry, 1f);
                if (entry.Children == null || _expandT <= 0.01f) continue;
                var state = g.Save();
                g.SetClip(_groupClip);
                foreach (var child in entry.Children) DrawEntry(g, child, _expandT);
                g.Restore(state);
            }

            if (!_nativeRound)
            {
                using var path = Gfx.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 12f * sc);
                using var pen = new Pen(_theme.Separator, 1f);
                g.DrawPath(pen, path);
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Paint(ex, "MainMenuPanel");
        }
    }

    private void DrawEntry(Graphics g, Entry entry, float alpha)
    {
        var sc = Sc;
        if (entry.Separator)
        {
            using var pen = new Pen(_theme.Separator, 1f);
            var y = entry.Bounds.Y + entry.Bounds.Height / 2f;
            g.DrawLine(pen, 16f * sc, y, entry.Bounds.Width - 16f * sc, y);
            return;
        }

        var r = RectangleF.Inflate(entry.Bounds, -6f * sc, -1f * sc);
        if (entry.HoverT > 0.02f)
        {
            using var path = Gfx.Round(r, Gfx.Rad(10f * sc));
            using var fill = new SolidBrush(AnimClock.Fade(_theme.MenuHover, entry.HoverT));
            g.FillPath(fill, path);
            using var edge = new Pen(AnimClock.Fade(Color.FromArgb(140, _theme.HoverBorder), entry.HoverT), 1f);
            g.DrawPath(edge, path);
        }

        var iconSize = 16f * sc;
        var icon = new RectangleF(r.X + (entry.IsChild ? 36f : 12f) * sc, r.Y + (r.Height - iconSize) / 2f, iconSize, iconSize);
        if (entry.Swatch is { } swatch)
        {
            using (var fill = new SolidBrush(AnimClock.Fade(swatch, alpha))) g.FillEllipse(fill, icon);
            using var ring = new Pen(AnimClock.Fade(_theme.Accent, alpha), (entry.Checked ? 2.4f : 1f) * sc);
            g.DrawEllipse(ring, icon);
        }
        else if (entry.Checked)
        {
            Icons.Draw(g, IconKind.Check, icon, _theme.Accent);
        }
        else if (entry.Icon != IconKind.None)
        {
            Icons.Draw(g, entry.Icon, icon, _theme.TextDim);
        }

        var right = r.Right - 12f * sc;
        if (entry.Children != null)
        {
            // strzałka obracająca się razem z rozsuwaniem listy
            var cx = right - 5f * sc;
            var cy = r.Y + r.Height / 2f;
            var state = g.Save();
            g.TranslateTransform(cx, cy);
            g.RotateTransform(180f * _expandT);
            using (var pen = new Pen(_theme.TextDim, 1.6f * sc) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLines(pen, new[] { new PointF(-4f * sc, -2f * sc), new PointF(0, 2f * sc), new PointF(4f * sc, -2f * sc) });
            g.Restore(state);
            right -= 18f * sc;
        }

        var textLeft = icon.Right + 12f * sc;
        var hintWidth = entry.Hint.Length > 0 ? g.MeasureString(entry.Hint, UiFonts.Small).Width + 6f * sc : 0f;
        using (var tb = new SolidBrush(AnimClock.Fade(_theme.Text, alpha)))
            g.DrawString(entry.Text, UiFonts.For(entry.Text, UiFonts.Ui), tb,
                new RectangleF(textLeft, r.Y, Math.Max(10f, right - hintWidth - textLeft), r.Height), Gfx.LeftFmt);
        if (hintWidth > 0f)
        {
            using var hb = new SolidBrush(AnimClock.Fade(_theme.TextDim, alpha));
            g.DrawString(entry.Hint, UiFonts.Small, hb, new RectangleF(right - hintWidth, r.Y, hintWidth, r.Height), Gfx.RightFmt);
        }
    }
}
