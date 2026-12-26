namespace WindBrowser;

/// <summary>
/// Lista historii rysowana w stylu motywu: nagłówki dni, ikony stron, płynne podświetlenie i krzyżyk do usunięcia wpisu.
/// Rysuje tylko widoczne wiersze, więc tysiące wpisów nie spowalniają okna.
/// </summary>
internal sealed class HistoryList : ChromeControl, IAnimated
{
    private readonly record struct Row(HistoryEntry? Entry, string Header);

    private const float RowH = 46f, HeaderH = 40f;
    private readonly List<Row> _rows = new();
    private readonly List<float> _tops = new();
    private readonly HashSet<HistoryEntry> _selected = new();
    private int _hover = -1, _anchor = -1;
    private bool _hoverDelete;
    private float _scroll, _target, _total;

    public event Action<HistoryEntry, bool>? Opened;
    public event Action<HistoryEntry>? DeleteRequested;
    public event Action? SelectionChanged;

    public HistoryList()
    {
        SetStyle(ControlStyles.Selectable, true);
        TabStop = true;
    }

    public IReadOnlyCollection<HistoryEntry> Selected => _selected;
    public string EmptyText { get; set; } = "Historia jest pusta.";

    private static string DayLabel(DateTime day)
    {
        var today = DateTime.Today;
        if (day == today) return "Dzisiaj";
        if (day == today.AddDays(-1)) return "Wczoraj";
        var text = day.ToString(day.Year == today.Year ? "dddd, d MMMM" : "dddd, d MMMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("pl-PL"));
        return char.ToUpper(text[0]) + text[1..];
    }

    public void Fill(IEnumerable<HistoryEntry> newestFirst)
    {
        _rows.Clear();
        _tops.Clear();
        _hover = -1;
        _anchor = -1;
        DateTime? day = null;
        var y = 0f;
        var alive = new HashSet<HistoryEntry>();
        foreach (var h in newestFirst)
        {
            if (h.Time.Date != day)
            {
                day = h.Time.Date;
                _rows.Add(new Row(null, DayLabel(h.Time.Date)));
                _tops.Add(y);
                y += HeaderH;
            }
            _rows.Add(new Row(h, ""));
            _tops.Add(y);
            y += RowH;
            alive.Add(h);
        }
        _total = y;
        _selected.RemoveWhere(s => !alive.Contains(s));
        ClampScroll();
        SelectionChanged?.Invoke();
        Invalidate();
    }

    private float MaxScroll => Math.Max(0f, _total * Sc - Height);

    private void ClampScroll()
    {
        _target = Math.Clamp(_target, 0f, MaxScroll);
        _scroll = Math.Clamp(_scroll, 0f, MaxScroll);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ClampScroll();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) AnimClock.Cancel(this);
        base.Dispose(disposing);
    }

    public bool Step(float dt)
    {
        if (IsDisposed) return false;
        var busy = AnimClock.Move(ref _scroll, _target, dt, 0.4f, 13f);
        Invalidate();
        return busy;
    }

    /// <summary>Pierwszy wiersz, który kończy się poniżej podanej wysokości (wyszukiwanie połówkowe).</summary>
    private int IndexAt(float y)
    {
        var lo = 0;
        var hi = _tops.Count - 1;
        while (lo < hi)
        {
            var mid = (lo + hi + 1) / 2;
            if (_tops[mid] <= y) lo = mid;
            else hi = mid - 1;
        }
        return _tops.Count == 0 ? -1 : lo;
    }

    private int RowAt(Point p)
    {
        var y = (p.Y + _scroll) / Sc;
        if (y < 0 || y >= _total) return -1;
        var i = IndexAt(y);
        return i >= 0 && _rows[i].Entry != null ? i : -1;
    }

    private RectangleF RowRect(int i) => new(4f * Sc, _tops[i] * Sc - _scroll, Width - 18f * Sc, RowH * Sc);

    private RectangleF DeleteRect(RectangleF row)
    {
        var s = 26f * Sc;
        return new RectangleF(row.Right - s - 8f * Sc, row.Y + (row.Height - s) / 2f, s, s);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        _target = Math.Clamp(_target - e.Delta * 0.9f * Sc, 0f, MaxScroll);
        AnimClock.Request(this);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var row = RowAt(e.Location);
        var del = row >= 0 && DeleteRect(RowRect(row)).Contains(e.Location);
        if (row == _hover && del == _hoverDelete) return;
        _hover = row;
        _hoverDelete = del;
        Cursor = row >= 0 ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = -1;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        var i = RowAt(e.Location);
        if (i < 0) return;
        var entry = _rows[i].Entry!;
        if (e.Button == MouseButtons.Middle)
        {
            Opened?.Invoke(entry, true);
            return;
        }
        if (e.Button != MouseButtons.Left) return;
        if (DeleteRect(RowRect(i)).Contains(e.Location))
        {
            DeleteRequested?.Invoke(entry);
            return;
        }

        if ((ModifierKeys & Keys.Shift) != 0 && _anchor >= 0)
        {
            for (var k = Math.Min(_anchor, i); k <= Math.Max(_anchor, i); k++)
            {
                if (_rows[k].Entry is { } between) _selected.Add(between);
            }
        }
        else if ((ModifierKeys & Keys.Control) != 0)
        {
            if (!_selected.Remove(entry)) _selected.Add(entry);
            _anchor = i;
        }
        else
        {
            _selected.Clear();
            _selected.Add(entry);
            _anchor = i;
        }
        SelectionChanged?.Invoke();
        Invalidate();
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        var i = RowAt(e.Location);
        if (i >= 0 && e.Button == MouseButtons.Left && !DeleteRect(RowRect(i)).Contains(e.Location)) Opened?.Invoke(_rows[i].Entry!, false);
    }

    protected override void PaintChrome(PaintEventArgs e)
    {
        var g = e.Graphics;
        Begin(g);
        if (_rows.Count == 0)
        {
            var ic = new RectangleF((Width - 52f * Sc) / 2f, Height / 2f - 64f * Sc, 52f * Sc, 52f * Sc);
            Icons.Draw(g, IconKind.History, ic, Color.FromArgb(150, Theme.TextDim));
            using var sub = new SolidBrush(Theme.TextDim);
            g.DrawString(EmptyText, UiFonts.Body, sub, new RectangleF(0, Height / 2f + 4f * Sc, Width, 28f * Sc), Gfx.CenterFmt);
            return;
        }

        for (var i = Math.Max(0, IndexAt(_scroll / Sc)); i < _rows.Count; i++)
        {
            var r = RowRect(i);
            if (r.Y > Height) break;
            var entry = _rows[i].Entry;
            if (entry == null)
            {
                using var hb = new SolidBrush(Theme.TextDim);
                g.DrawString(_rows[i].Header, UiFonts.UiBold, hb, new RectangleF(r.X + 10f * Sc, r.Y + 8f * Sc, r.Width, HeaderH * Sc - 8f * Sc), Gfx.LeftFmt);
                continue;
            }

            var selected = _selected.Contains(entry);
            if (selected || i == _hover)
            {
                using var path = Gfx.Round(RectangleF.Inflate(r, 0f, -1.5f * Sc), Gfx.Rad(12f * Sc));
                using var fill = new SolidBrush(selected ? Theme.ChipHover : Theme.Chip);
                g.FillPath(fill, path);
                if (selected)
                {
                    using var pen = new Pen(Color.FromArgb(110, Theme.Accent), 1f * Sc);
                    g.DrawPath(pen, path);
                }
            }

            using (var tb = new SolidBrush(Theme.TextDim))
                g.DrawString(entry.Time.ToString("HH:mm"), UiFonts.Small, tb, new RectangleF(r.X + 12f * Sc, r.Y, 44f * Sc, r.Height), Gfx.LeftFmt);
            var icon = new RectangleF(r.X + 62f * Sc, r.Y + (r.Height - 18f * Sc) / 2f, 18f * Sc, 18f * Sc);
            SiteIcon.Draw(g, icon, entry.Url, Theme.Dark);

            var left = icon.Right + 14f * Sc;
            var width = r.Right - 44f * Sc - left;
            var title = string.IsNullOrWhiteSpace(entry.Title) ? entry.Url : entry.Title;
            var (host, tail) = AddressLabel.Split(entry.Url);
            using (var name = new SolidBrush(Theme.Text))
                g.DrawString(title, UiFonts.For(title, UiFonts.Ui), name, new RectangleF(left, r.Y + 4f * Sc, width, 21f * Sc), Gfx.LeftFmt);
            using (var dim = new SolidBrush(Theme.TextDim))
                g.DrawString(host + tail, UiFonts.For(host + tail, UiFonts.Small), dim, new RectangleF(left, r.Y + 23f * Sc, width, 18f * Sc), Gfx.LeftFmt);

            if (i == _hover)
            {
                var d = DeleteRect(r);
                if (_hoverDelete)
                {
                    using var hot = new SolidBrush(Theme.ButtonHover);
                    g.FillEllipse(hot, d);
                }
                Icons.Draw(g, IconKind.Close, RectangleF.Inflate(d, -7.5f * Sc, -7.5f * Sc), Theme.TextDim);
            }
        }

        if (MaxScroll > 0f)
        {
            var track = Height - 12f * Sc;
            var barH = Math.Max(34f * Sc, track * Height / (_total * Sc));
            var barY = 6f * Sc + (track - barH) * _scroll / MaxScroll;
            using var bar = Gfx.Round(new RectangleF(Width - 8f * Sc, barY, 4f * Sc, barH), 2f * Sc);
            using var bb = new SolidBrush(Color.FromArgb(80, Theme.Text));
            g.FillPath(bb, bar);
        }
    }
}

/// <summary>Historia przeglądania z wyszukiwarką, grupami dni i usuwaniem wpisów.</summary>
internal sealed class HistoryForm : BreezyForm
{
    private readonly HistoryStore _store;
    private readonly HistoryList _list;
    private readonly FieldBox _search;
    private readonly PillButton _open, _delete, _clear;

    /// <param name="open">Otwiera adres; drugi argument: w tle (środkowy przycisk myszy), okno historii zostaje.</param>
    public HistoryForm(HistoryStore store, Theme theme, Action<string> open)
        : base(theme, "Historia", new Size(820, 620))
    {
        _store = store;

        _search = new FieldBox { Icon = IconKind.Search, Backdrop = theme.Menu, Theme = theme };
        _search.SetBounds(20, 62, 780, 40);
        _search.Box.PlaceholderText = "Szukaj w historii…";
        _search.Box.TextChanged += (_, _) => Fill();

        _list = new HistoryList { Theme = theme, Backdrop = theme.Menu };
        _list.SetBounds(16, 112, 792, 438);

        _open = MakeButton("Otwórz", ButtonKind.Primary, () => { if (_list.Selected.Count > 0) OpenAll(); });
        _delete = MakeButton("Usuń zaznaczone", ButtonKind.Normal, DeleteSelected);
        _clear = MakeButton("Wyczyść całą historię…", ButtonKind.Danger, ClearAll);
        _open.SetBounds(20, 564, 120, 38);
        _delete.SetBounds(150, 564, 170, 38);
        _clear.SetBounds(590, 564, 210, 38);
        Controls.AddRange(new Control[] { _search, _list, _open, _delete, _clear });

        _list.Opened += (entry, background) =>
        {
            open(entry.Url);
            if (!background) Close();
        };
        _list.DeleteRequested += entry =>
        {
            _store.Remove(new[] { entry });
            Fill();
        };
        _list.SelectionChanged += UpdateButtons;
        KeyDown += (_, e) =>
        {
            if (_search.Box.Focused && e.KeyCode == Keys.Delete) return;
            if (e.KeyCode == Keys.Delete) DeleteSelected();
            else if (e.KeyCode == Keys.Enter && _list.Selected.Count > 0)
            {
                e.SuppressKeyPress = true;
                OpenAll();
            }
        };
        Shown += (_, _) => _search.Box.Focus();
        Fill();

        void OpenAll()
        {
            foreach (var entry in _list.Selected.Take(15).ToList()) open(entry.Url);
            Close();
        }
    }

    private void UpdateButtons()
    {
        var n = _list.Selected.Count;
        _open.Enabled = _delete.Enabled = n > 0;
        _open.Label = n > 1 ? $"Otwórz ({n})" : "Otwórz";
        _clear.Enabled = _store.Items.Count > 0;
    }

    private void Fill()
    {
        var query = _search.Box.Text.Trim();
        _list.EmptyText = query.Length > 0 ? "Nic nie pasuje do „" + query + "”." : "Historia jest pusta.";
        _list.Fill(Enumerable.Reverse(_store.Items).Where(h => query.Length == 0 ||
            h.Title.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
            h.Url.Contains(query, StringComparison.OrdinalIgnoreCase)));
        UpdateButtons();
    }

    private void DeleteSelected()
    {
        if (_list.Selected.Count == 0) return;
        _store.Remove(_list.Selected.ToList());
        Fill();
    }

    private void ClearAll()
    {
        if (!ConfirmDialog.Ask(this, Palette, "Wyczyść historię", "Usunąć całą historię przeglądania? Tego nie da się cofnąć.", "Usuń wszystko", true)) return;
        _store.Clear();
        Fill();
    }
}

/// <summary>Co wyczyścić w danych przeglądania i z jakiego okresu (Since == null oznacza wszystko).</summary>
internal sealed record ClearOptions(bool History, bool Cookies, bool Cache, bool Passwords, bool Downloads)
{
    public DateTime? Since { get; init; }
}

internal sealed class ClearDataForm : BreezyForm
{
    private readonly SegmentBar _range;
    private readonly SwitchRow _history, _cookies, _cache, _passwords, _downloads;
    private readonly PillButton _ok;

    public ClearDataForm(Theme theme) : base(theme, "Wyczyść dane przeglądania", new Size(520, 446))
    {
        _range = new SegmentBar("Ostatnia godzina", "Ostatnia doba", "Wszystko") { Backdrop = theme.Menu, Theme = theme, Selected = 2 };
        _range.SetBounds(22, 66, 476, 42);
        Controls.Add(_range);

        SwitchRow Add(string title, string detail, bool on, int row)
        {
            var c = new SwitchRow { Title = title, Detail = detail, Checked = on, Backdrop = theme.Menu, Theme = theme };
            c.SetBounds(18, 118 + row * 50, 484, 50);
            c.CheckedChanged += UpdateOk;
            Controls.Add(c);
            return c;
        }
        _history = Add("Historia przeglądania", "Lista odwiedzonych stron", true, 0);
        _cookies = Add("Ciasteczka i dane witryn", "Wylogowuje z serwisów", true, 1);
        _cache = Add("Pamięć podręczna", "Zapisane obrazy i pliki stron", true, 2);
        _passwords = Add("Hasła i dane formularzy", "Zapisane w tym profilu", false, 3);
        _downloads = Add("Lista pobranych", "Same pliki zostają na dysku", false, 4);

        _ok = MakeButton("Wyczyść", ButtonKind.Primary, () => DialogResult = DialogResult.OK);
        var cancel = MakeButton("Anuluj", ButtonKind.Normal, () => DialogResult = DialogResult.Cancel);
        _ok.SetBounds(378, 388, 120, 38);
        cancel.SetBounds(270, 388, 100, 38);
        Controls.Add(_ok);
        Controls.Add(cancel);
    }

    private void UpdateOk() =>
        _ok.Enabled = _history.Checked || _cookies.Checked || _cache.Checked || _passwords.Checked || _downloads.Checked;

    public ClearOptions Options =>
        new(_history.Checked, _cookies.Checked, _cache.Checked, _passwords.Checked, _downloads.Checked)
        {
            Since = _range.Selected switch
            {
                0 => DateTime.Now.AddHours(-1),
                1 => DateTime.Now.AddDays(-1),
                _ => null,
            },
        };
}
