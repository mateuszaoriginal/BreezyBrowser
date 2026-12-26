using System.Drawing.Drawing2D;

namespace WindBrowser;

/// <summary>
/// Menu przeglądarki („⋯”, lista kart, informacje o stronie): płynnie się rozwija i zwija, jest lekko półprzezroczyste
/// i w kolorach motywu. Pozycje ze strzałką rozsuwają w tym samym oknie swoją listę (naraz otwarta jest tylko jedna,
/// dzięki czemu menu nie zasłania całego okna), a wiersz „Powiększenie”
/// ma przyciski − / 100% / + i nie zamyka menu. Obsługuje mysz, kółko i klawiaturę (strzałki, Enter, Esc).
/// Wysokość okna zawsze równa się wysokości pozycji – bez pustego miejsca na dole.
/// Zamyka się po kliknięciu poza nim (także w treść strony), Esc, zmianie karty i przejściu do innego programu.
/// </summary>
internal sealed class MainMenuPanel : Form, IAnimated
{
    public sealed class Entry
    {
        public string Text = "";
        public string Hint = "";
        public IconKind Icon = IconKind.None;
        public bool Checked, Separator, IsChild, Heading, Disabled;
        /// <summary>Kolor ostrzegawczy (usuwanie danych).</summary>
        public bool Danger;
        public Color? Swatch;
        public Image? Picture;   // ikona strony (zakładki); własność pamięci podręcznej ikon
        public Action? Click;
        public List<Entry>? Children;
        /// <summary>Wiersz powiększenia: bieżąca wartość i krok (-1 pomniejsz, 0 100%, +1 powiększ).</summary>
        public Func<string>? Value;
        public Action<int>? Step;
        internal RectangleF Bounds, Clip;
        internal float HoverT, ExpandT, Appear = 1f;
        internal bool Expanded;

        /// <summary>Pozycja dostępna tylko pod warunkiem; inaczej jest przygaszona.</summary>
        public Entry When(bool enabled)
        {
            Disabled = !enabled;
            return this;
        }
    }

    private const float PanelWidth = 324f, RowHeight = 36f, HeadingHeight = 58f, LineHeight = 11f, Edge = 7f;
    private const float OpenSeconds = 0.34f, CloseSeconds = 0.2f;

    private static MainMenuPanel? _open;

    private readonly Theme _theme;
    private readonly List<Entry> _entries;
    private readonly Func<Keys, Action?> _shortcutFor;
    private Entry? _hover;
    private Action? _after;
    private float _openT, _scroll, _contentHeight, _fullHeight;
    private bool _closing, _finishing, _nativeRound;
    private int _part = NoPart;          // wskazany przycisk w wierszu powiększenia
    private const int NoPart = 9;
    private Rectangle _area;
    private string _key = "main";

    private float Sc => DeviceDpi / 96f;

    public static Entry Item(string text, IconKind icon, Action click, string hint = "", bool isChecked = false, Color? swatch = null) =>
        new() { Text = text, Icon = icon, Click = click, Hint = hint, Checked = isChecked, Swatch = swatch };

    public static Entry Line() => new() { Separator = true };

    /// <summary>Nagłówek panelu: ikona, wyraźny tytuł i mniejszy opis pod nim (nie da się go kliknąć).</summary>
    public static Entry Title(string text, string hint, IconKind icon, Image? picture = null) =>
        new() { Text = text, Hint = hint, Icon = icon, Picture = picture, Heading = true };

    /// <summary>Sama informacja (nie da się jej kliknąć).</summary>
    public static Entry Note(string text, IconKind icon, string hint = "") => new() { Text = text, Icon = icon, Hint = hint, Disabled = true };

    /// <summary>Wysokość jednego wiersza (przed skalowaniem ekranu).</summary>
    private static float RowOf(Entry entry) => entry.Separator ? LineHeight : entry.Heading ? HeadingHeight : RowHeight;

    public static Entry Zoom(string text, Func<string> value, Action<int> step) =>
        new() { Text = text, Icon = IconKind.Zoom, Value = value, Step = step };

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
        MinimumSize = Size.Empty;
        SetStyle(ControlStyles.ResizeRedraw, true);

        Deactivate += (_, _) => Dismiss();
        HandleCreated += (_, _) => _nativeRound = Dwm.RoundPopup(Handle, _theme);
        SizeChanged += (_, _) => RoundRegion();
        FormClosed += (_, _) =>
        {
            AnimClock.Cancel(this);
            MenuGuard.NoteClosed(_key);
            if (_open == this) _open = null;
        };
    }

    /// <summary>
    /// Pokazuje menu pod przyciskiem; anchor to jego prawy (a przy alignLeft lewy) dolny róg na ekranie.
    /// key odróżnia menu od siebie, żeby ponowne kliknięcie tego samego przycisku menu zamykało.
    /// </summary>
    public void ShowBelow(IWin32Window owner, Point anchor, string key = "main", bool alignLeft = false)
    {
        _open = this;
        _key = key;
        _area = Screen.FromPoint(anchor).WorkingArea;
        Location = anchor;
        _ = Handle;          // najpierw uchwyt, żeby mierzyć już we właściwej skali ekranu
        _fullHeight = _area.Height - 16f * Sc;
        Arrange();
        var width = (int)(PanelWidth * Sc);
        var x = Math.Clamp(alignLeft ? anchor.X : anchor.X - width, _area.Left + 4, Math.Max(_area.Left + 4, _area.Right - width - 4));
        var y = anchor.Y + (int)(4 * Sc);

        var animate = AnimClock.Enabled;
        _openT = animate ? 0f : 1f;
        SetBounds(x, FitTop(y, VisibleHeight()), width, CurrentHeight());
        Opacity = animate ? 0.0 : MenuFader.Translucency;
        Show(owner);
        Activate();
        Height = CurrentHeight();
        RoundRegion();
        if (animate) AnimClock.Request(this);
    }

    // ---------- układ i animacja ----------

    private static float Ease(float t) => 1f - (1f - t) * (1f - t) * (1f - t);


    private int VisibleHeight() => (int)MathF.Ceiling(Math.Min(_contentHeight, _fullHeight));

    private int CurrentHeight() => Math.Max(8, (int)(VisibleHeight() * (0.42f + 0.58f * Ease(_openT))));

    /// <summary>Gdy menu nie mieści się pod przyciskiem (np. po rozsunięciu listy), przesuwamy je w górę.</summary>
    private int FitTop(int top, int height)
    {
        var bottom = _area.Bottom - (int)(8 * Sc);
        return top + height <= bottom ? top : Math.Max(_area.Top + 4, bottom - height);
    }

    /// <summary>Ustawia położenie pozycji (z uwzględnieniem przewinięcia i rozsuniętych list).</summary>
    private void Arrange()
    {
        var sc = Sc;
        var width = PanelWidth * sc;
        var y = Edge * sc - _scroll;
        var order = 0;
        foreach (var entry in _entries)
        {
            // pozycje pojawiają się jedna po drugiej, z bardzo małym opóźnieniem
            entry.Appear = _closing ? 1f : Math.Clamp((_openT - Math.Min(0.4f, order++ * 0.026f)) / 0.55f, 0f, 1f);
            var h = RowOf(entry) * sc;
            entry.Bounds = new RectangleF(0, y, width, h);
            y += h;
            if (entry.Children == null) continue;

            var childY = y;
            foreach (var child in entry.Children)
            {
                var ch = RowOf(child) * sc;
                child.Bounds = new RectangleF(0, childY, width, ch);
                childY += ch;
            }
            var shown = (childY - y) * entry.ExpandT;
            entry.Clip = new RectangleF(0, y, width, shown);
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

        foreach (var entry in _entries)
        {
            if (entry.Children != null)
                busy |= AnimClock.Move(ref entry.ExpandT, entry.Expanded ? 1f : 0f, dt, 0.004f, 10f);
        }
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
        if (Height != height)
        {
            var top = FitTop(Top, height);
            SetBounds(Left, top, Width, height);
        }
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
        MenuGuard.NoteClosed(_key);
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
            if (!entry.Separator && !entry.Heading && !entry.Disabled) yield return entry;
            if (entry.Children == null || !(entry.Expanded || includeHidden)) continue;
            foreach (var child in entry.Children)
            {
                if (!child.Separator && !child.Heading && !child.Disabled) yield return child;
            }
        }
    }

    private Entry? Hit(Point p)
    {
        foreach (var entry in _entries)
        {
            if (!entry.Separator && !entry.Heading && !entry.Disabled && entry.Bounds.Contains(p)) return entry;
            if (entry.Children == null || !entry.Expanded || !entry.Clip.Contains(p)) continue;
            foreach (var child in entry.Children)
            {
                if (!child.Separator && !child.Heading && !child.Disabled && child.Bounds.Contains(p)) return child;
            }
        }
        return null;
    }

    /// <summary>Trzy przyciski w wierszu powiększenia: −, wartość (powrót do 100%), +.</summary>
    private RectangleF PartRect(Entry entry, int part)
    {
        var sc = Sc;
        var h = 24f * sc;
        var top = entry.Bounds.Y + (entry.Bounds.Height - h) / 2f;
        var right = entry.Bounds.Right - 14f * sc;
        return part switch
        {
            1 => new RectangleF(right - 30f * sc, top, 30f * sc, h),
            0 => new RectangleF(right - 30f * sc - 54f * sc, top, 54f * sc, h),
            _ => new RectangleF(right - 30f * sc - 54f * sc - 30f * sc, top, 30f * sc, h),
        };
    }

    private int PartAt(Entry? entry, Point p)
    {
        if (entry?.Step == null) return NoPart;
        for (var part = -1; part <= 1; part++)
        {
            if (PartRect(entry, part).Contains(p)) return part;
        }
        return NoPart;
    }

    private void SetHover(Entry? entry, int part = NoPart)
    {
        if (entry == _hover && part == _part) return;
        _hover = entry;
        _part = part;
        Cursor = entry != null && (entry.Step == null || part != NoPart) ? Cursors.Hand : Cursors.Default;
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
        if (entry.Step != null) return;
        if (entry.Children != null)
        {
            entry.Expanded = !entry.Expanded;
            foreach (var other in _entries)
            {
                if (other != entry) other.Expanded = false;   // rozsunięta jest zawsze najwyżej jedna lista
            }
            if (!AnimClock.Enabled)
            {
                foreach (var other in _entries) other.ExpandT = other.Expanded ? 1f : 0f;
                Apply();
            }
            else AnimClock.Request(this);
            return;
        }
        if (entry.Click != null) Dismiss(entry.Click);
    }

    private void StepZoom(Entry entry, int part)
    {
        if (_closing || entry.Step == null || part == NoPart) return;
        entry.Step(part);
        Invalidate();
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
                if (_hover?.Step != null) StepZoom(_hover, 0);
                else if (_hover != null) Activate(_hover);
                return true;
            case Keys.Right:
                if (_hover?.Step != null) StepZoom(_hover, 1);
                else if (_hover?.Children != null && !_hover.Expanded) Activate(_hover);
                return true;
            case Keys.Left:
                if (_hover?.Step != null) StepZoom(_hover, -1);
                else if (_hover?.Children != null && _hover.Expanded) Activate(_hover);
                return true;
        }

        // skróty powiększenia działają w otwartym menu bez jego zamykania
        var zoom = _entries.FirstOrDefault(e => e.Step != null);
        if (zoom != null)
        {
            switch (keyData)
            {
                case (Keys.Control | Keys.Oemplus) or (Keys.Control | Keys.Add): StepZoom(zoom, 1); return true;
                case (Keys.Control | Keys.OemMinus) or (Keys.Control | Keys.Subtract): StepZoom(zoom, -1); return true;
                case (Keys.Control | Keys.D0) or (Keys.Control | Keys.NumPad0): StepZoom(zoom, 0); return true;
            }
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
        var entry = Hit(e.Location);
        SetHover(entry, PartAt(entry, e.Location));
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
        if (entry == null) return;
        if (entry.Step != null) StepZoom(entry, PartAt(entry, e.Location));
        else Activate(entry);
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
            using var path = Gfx.Round(new RectangleF(0, 0, Width, Height), 14f * Sc);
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
                var center = Color.FromArgb(_theme.Dark ? 30 : 26, _theme.Accent);
                using var brush = new PathGradientBrush(glow) { CenterColor = center, SurroundColors = new[] { Color.FromArgb(0, center) } };
                g.FillPath(brush, glow);
            }

            foreach (var entry in _entries)
            {
                var appear = Ease(entry.Appear);
                var slide = g.Save();
                g.TranslateTransform(0f, (1f - appear) * 8f * sc);
                DrawEntry(g, entry, appear);
                g.Restore(slide);
                if (entry.Children == null || entry.ExpandT <= 0.01f) continue;
                var state = g.Save();
                g.SetClip(entry.Clip);
                foreach (var child in entry.Children) DrawEntry(g, child, entry.ExpandT);
                g.Restore(state);
            }

            if (!_nativeRound)
            {
                using var path = Gfx.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 14f * sc);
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
            using var pen = new Pen(AnimClock.Fade(Color.FromArgb(150, _theme.Separator), alpha), 1f);
            var y = entry.Bounds.Y + entry.Bounds.Height / 2f;
            g.DrawLine(pen, 16f * sc, y, entry.Bounds.Width - 16f * sc, y);
            return;
        }

        if (entry.Heading)
        {
            DrawHeading(g, entry, alpha);
            return;
        }

        var ink = entry.Danger ? (_theme.Dark ? Color.FromArgb(0xFF, 0x9A, 0x94) : Color.FromArgb(0xB4, 0x2B, 0x2B))
            : entry.Disabled && entry.Click != null ? Color.FromArgb(130, _theme.TextDim)
            : entry.Disabled ? _theme.TextDim : _theme.Text;
        var r = RectangleF.Inflate(entry.Bounds, -6f * sc, -1f * sc);
        if (entry.HoverT > 0.02f && entry.Step == null)
        {
            using var path = Gfx.Round(r, Gfx.Rad(10f * sc));
            using var fill = new SolidBrush(AnimClock.Fade(_theme.MenuHover, entry.HoverT));
            g.FillPath(fill, path);
            using var edge = new Pen(AnimClock.Fade(Color.FromArgb(70, _theme.HoverBorder), entry.HoverT), 1f);
            g.DrawPath(edge, path);
        }

        var iconSize = 16f * sc;
        var icon = new RectangleF(r.X + (entry.IsChild ? 30f : 12f) * sc, r.Y + (r.Height - iconSize) / 2f, iconSize, iconSize);
        if (entry.Swatch is { } swatch)
        {
            using (var fill = new SolidBrush(AnimClock.Fade(swatch, alpha))) g.FillEllipse(fill, icon);
            using var ring = new Pen(AnimClock.Fade(_theme.Accent, alpha), (entry.Checked ? 2.4f : 1f) * sc);
            g.DrawEllipse(ring, icon);
        }
        else if (entry.Checked)
        {
            Icons.Draw(g, IconKind.Check, icon, AnimClock.Fade(_theme.Accent, alpha));
        }
        else if (entry.Picture != null)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            SiteIcon.Plate(g, icon, entry.Picture, _theme.Dark);
            g.DrawImage(entry.Picture, icon);
        }
        else if (entry.Icon != IconKind.None)
        {
            Icons.Draw(g, entry.Icon, icon, AnimClock.Fade(entry.Danger ? ink : _theme.TextDim, alpha));
        }

        var right = r.Right - 12f * sc;
        if (entry.Children != null)
        {
            // strzałka obracająca się razem z rozsuwaniem listy
            var cx = right - 5f * sc;
            var cy = r.Y + r.Height / 2f;
            var state = g.Save();
            g.TranslateTransform(cx, cy);
            g.RotateTransform(180f * entry.ExpandT);
            using (var pen = new Pen(_theme.TextDim, 1.6f * sc) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLines(pen, new[] { new PointF(-4f * sc, -2f * sc), new PointF(0, 2f * sc), new PointF(4f * sc, -2f * sc) });
            g.Restore(state);
            right -= 18f * sc;
        }

        if (entry.Step != null) DrawZoom(g, entry);

        var textLeft = icon.Right + 12f * sc;
        var hintWidth = entry.Hint.Length > 0 ? g.MeasureString(entry.Hint, UiFonts.Small).Width + 6f * sc : 0f;
        using (var tb = new SolidBrush(AnimClock.Fade(ink, alpha)))
            g.DrawString(entry.Text, UiFonts.For(entry.Text, UiFonts.Ui), tb,
                new RectangleF(textLeft, r.Y, Math.Max(10f, right - hintWidth - textLeft), r.Height), Gfx.LeftFmt);
        if (hintWidth > 0f)
        {
            using var hb = new SolidBrush(AnimClock.Fade(_theme.TextDim, alpha));
            g.DrawString(entry.Hint, UiFonts.Small, hb, new RectangleF(right - hintWidth, r.Y, hintWidth, r.Height), Gfx.RightFmt);
        }
    }

    private void DrawHeading(Graphics g, Entry entry, float alpha)
    {
        var sc = Sc;
        var b = entry.Bounds;
        var circle = new RectangleF(b.X + 14f * sc, b.Y + (b.Height - 36f * sc) / 2f, 36f * sc, 36f * sc);
        using (var fill = new SolidBrush(AnimClock.Fade(_theme.Chip, alpha))) g.FillEllipse(fill, circle);
        var icon = RectangleF.Inflate(circle, -9f * sc, -9f * sc);
        if (entry.Picture != null)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(entry.Picture, icon);
        }
        else Icons.Draw(g, entry.Icon, icon, AnimClock.Fade(_theme.Accent, alpha));

        var left = circle.Right + 12f * sc;
        var width = b.Width - left - 14f * sc;
        using var strong = new SolidBrush(AnimClock.Fade(_theme.Text, alpha));
        g.DrawString(entry.Text, UiFonts.For(entry.Text, UiFonts.UiBold), strong,
            new RectangleF(left, b.Y + 9f * sc, width, 21f * sc), Gfx.LeftFmt);
        using var dim = new SolidBrush(AnimClock.Fade(_theme.TextDim, alpha));
        g.DrawString(entry.Hint, UiFonts.Small, dim, new RectangleF(left, b.Y + 29f * sc, width, 20f * sc), Gfx.LeftFmt);
    }

    private void DrawZoom(Graphics g, Entry entry)
    {
        var sc = Sc;
        var whole = RectangleF.Union(PartRect(entry, -1), PartRect(entry, 1));
        using (var path = Gfx.Round(whole, Gfx.Rad(12f * sc)))
        {
            using var fill = new SolidBrush(_theme.Chip);
            g.FillPath(fill, path);
        }
        for (var part = -1; part <= 1; part++)
        {
            var rect = PartRect(entry, part);
            var hot = _hover == entry && _part == part;
            if (hot)
            {
                using var path = Gfx.Round(rect, Gfx.Rad(12f * sc));
                using var fill = new SolidBrush(_theme.ChipHover);
                g.FillPath(fill, path);
                using var edge = new Pen(Color.FromArgb(150, _theme.Accent), 1f);
                g.DrawPath(edge, path);
            }
            using var brush = new SolidBrush(_theme.Text);
            if (part == 0)
            {
                g.DrawString(entry.Value?.Invoke() ?? "100%", UiFonts.Small, brush, rect, Gfx.CenterFmt);
                continue;
            }
            using var pen = new Pen(_theme.Text, 1.6f * sc) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            var cx = rect.X + rect.Width / 2f;
            var cy = rect.Y + rect.Height / 2f;
            g.DrawLine(pen, cx - 5f * sc, cy, cx + 5f * sc, cy);
            if (part > 0) g.DrawLine(pen, cx, cy - 5f * sc, cx, cy + 5f * sc);
        }
    }
}
