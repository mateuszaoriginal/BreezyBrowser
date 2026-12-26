using System.Drawing.Drawing2D;
using System.Text.Json;

namespace WindBrowser;

/// <summary>Skąd pochodzi podpowiedź (od tego zależy ikona i to, co zrobi kliknięcie).</summary>
internal enum SuggestionKind { Address, Search, Tab, Bookmark, History, Query }

/// <summary>Jedna podpowiedź. Value to adres do otwarcia albo tekst do wyszukania.</summary>
internal sealed record Suggestion(SuggestionKind Kind, string Text, string Detail, string Value)
{
    /// <summary>Tekst wpisywany do pola, gdy podpowiedź wybrano strzałkami.</summary>
    public string BoxText => Kind is SuggestionKind.Search or SuggestionKind.Query ? Text : Value;
}

/// <summary>
/// Podpowiedzi podczas pisania. Własne (karty, zakładki, historia) powstają na komputerze i niczego nie wysyłają.
/// Frazy podpowiada wybrana wyszukiwarka – tylko gdy włączono to w Ustawieniach, nigdy w oknie prywatnym
/// i nigdy dla tekstu, który wygląda na adres.
/// </summary>
internal static class SuggestService
{
    private static readonly Dictionary<string, string> Endpoints = new()
    {
        ["Google"] = "https://suggestqueries.google.com/complete/search?client=firefox&hl=pl&ie=utf-8&oe=utf-8&q=",
        ["Bing"] = "https://api.bing.com/osjson.aspx?query=",
        ["DuckDuckGo"] = "https://duckduckgo.com/ac/?type=list&q=",
        ["Brave"] = "https://search.brave.com/api/suggest?q=",
        ["Ecosia"] = "https://ac.ecosia.org/autocomplete?type=list&q=",
    };

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/120 Safari/537.36");
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("pl,en;q=0.7");
        return client;
    }

    /// <summary>Czy wybrana wyszukiwarka potrafi podpowiadać frazy.</summary>
    public static bool Supports(string engine) => Endpoints.ContainsKey(engine);

    private static string Norm(string url)
    {
        var at = url.IndexOf("://", StringComparison.Ordinal);
        var text = at >= 0 ? url[(at + 3)..] : url;
        if (text.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) text = text[4..];
        return text.TrimEnd('/').ToLowerInvariant();
    }

    private static bool WordStart(string text, string query)
    {
        var at = text.IndexOf(query, StringComparison.CurrentCultureIgnoreCase);
        while (at >= 0)
        {
            if (at == 0 || !char.IsLetterOrDigit(text[at - 1])) return true;
            at = text.IndexOf(query, at + 1, StringComparison.CurrentCultureIgnoreCase);
        }
        return false;
    }

    /// <summary>Jak dobrze strona pasuje do wpisanego tekstu (0 = wcale).</summary>
    private static double Match(string query, string title, string url)
    {
        var address = Norm(url);
        var score = address.StartsWith(query, StringComparison.OrdinalIgnoreCase) ? 120
            : address.Contains(query, StringComparison.OrdinalIgnoreCase) ? 40 : 0;
        if (WordStart(title, query)) score += 60;
        else if (title.Contains(query, StringComparison.CurrentCultureIgnoreCase)) score += 20;
        return score;
    }

    /// <summary>
    /// Pierwsza pozycja mówi, co zrobi Enter (otworzy adres albo wyszuka). Dalej: otwarte karty, zakładki i historia.
    /// </summary>
    public static List<Suggestion> Local(string raw, AppSettings settings, IEnumerable<(string Title, string Url)> tabs,
        BookmarkStore bookmarks, HistoryStore history, int max = 5)
    {
        var list = new List<Suggestion>();
        var text = raw.Trim();
        if (text.Length == 0) return list;

        var target = SearchService.Resolve(text, settings);
        var isAddress = SearchService.IsAddress(text);
        list.Add(isAddress
            ? new Suggestion(SuggestionKind.Address, text, "Otwórz stronę", target)
            : new Suggestion(SuggestionKind.Search, text, "Szukaj w " + settings.EngineLabel, text));

        var query = Norm(text);
        if (query.Length == 0) return list;
        var seen = new HashSet<string> { isAddress ? query : "" };

        foreach (var tab in tabs)
        {
            if (list.Count >= 2) break;                       // najwyżej jedna otwarta karta
            if (text.Length < 2 || Match(query, tab.Title, tab.Url) < 60 || !seen.Add(Norm(tab.Url))) continue;
            list.Add(new Suggestion(SuggestionKind.Tab, tab.Title, "Przejdź do otwartej karty", tab.Url));
        }

        var found = new Dictionary<string, (double Score, Suggestion Item)>();
        foreach (var b in bookmarks.Items)
        {
            var score = Match(query, b.Title, b.Url);
            if (score > 0) found[Norm(b.Url)] = (score + 35, new Suggestion(SuggestionKind.Bookmark, NameOf(b.Title, b.Url), Pretty(b.Url), b.Url));
        }
        var now = DateTime.Now;
        for (var i = history.Items.Count - 1; i >= 0; i--)
        {
            var h = history.Items[i];
            var key = Norm(h.Url);
            var recent = 10.0 / (1.0 + (now - h.Time).TotalDays / 4.0);
            if (found.TryGetValue(key, out var known))
            {
                found[key] = (known.Score + Math.Min(6.0, recent), known.Item);   // każda kolejna wizyta podnosi stronę
                continue;
            }
            var score = Match(query, h.Title, h.Url);
            if (score > 0)
                found[key] = (score + recent - Math.Min(12, h.Url.Length / 40.0),
                    new Suggestion(SuggestionKind.History, NameOf(h.Title, h.Url), Pretty(h.Url), h.Url));
        }
        foreach (var (key, entry) in found.OrderByDescending(f => f.Value.Score))
        {
            if (list.Count >= max) break;
            if (seen.Add(key)) list.Add(entry.Item);
        }
        return list;
    }

    private static string NameOf(string title, string url) => string.IsNullOrWhiteSpace(title) ? Pretty(url) : title.Trim();

    private static string Pretty(string url)
    {
        var (host, tail) = AddressLabel.Split(url);
        return host + tail;
    }

    /// <summary>Frazy z wyszukiwarki (format OpenSearch: ["tekst",["fraza 1","fraza 2"]]). Błąd sieci = pusta lista.</summary>
    public static async Task<List<string>> RemoteAsync(string raw, AppSettings settings, CancellationToken cancel)
    {
        var result = new List<string>();
        var text = raw.Trim();
        if (text.Length < 2 || text.Length > 120 || SearchService.IsAddress(text)) return result;
        if (!settings.SearchSuggestions || !Endpoints.TryGetValue(settings.SearchEngine, out var endpoint)) return result;
        try
        {
            var bytes = await Http.GetByteArrayAsync(endpoint + Uri.EscapeDataString(text), cancel).ConfigureAwait(false);
            result.AddRange(Parse(Decode(bytes)));
        }
        catch
        {
            // brak sieci albo pisanie dalej (anulowane): zostają własne podpowiedzi
        }
        return result;
    }

    /// <summary>Odpowiedź bywa w UTF-8 albo w starszym kodowaniu – polskie znaki mają wyglądać dobrze w obu.</summary>
    internal static string Decode(byte[] bytes)
    {
        try { return new System.Text.UTF8Encoding(false, true).GetString(bytes); }
        catch (ArgumentException) { return System.Text.Encoding.Latin1.GetString(bytes); }
    }

    internal static List<string> Parse(string json)
    {
        var list = new List<string>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() < 2) return list;
            var phrases = root[1];
            if (phrases.ValueKind != JsonValueKind.Array) return list;
            foreach (var p in phrases.EnumerateArray())
            {
                if (p.ValueKind == JsonValueKind.String && p.GetString() is { Length: > 0 } s) list.Add(s);
                if (list.Count >= 8) break;
            }
        }
        catch (JsonException)
        {
            // nieznany format: bez podpowiedzi
        }
        return list;
    }

    /// <summary>Dokłada frazy z wyszukiwarki za własnymi podpowiedziami (bez powtórzeń).</summary>
    public static List<Suggestion> Merge(List<Suggestion> local, IEnumerable<string> phrases, string engine, int max = 8)
    {
        var list = new List<Suggestion>(local);
        var seen = new HashSet<string>(local.Where(s => s.Kind == SuggestionKind.Search).Select(s => s.Text), StringComparer.CurrentCultureIgnoreCase);
        foreach (var phrase in phrases)
        {
            if (list.Count >= max) break;
            if (seen.Add(phrase)) list.Add(new Suggestion(SuggestionKind.Query, phrase, "", phrase));
        }
        return list;
    }
}

/// <summary>
/// Lista podpowiedzi pod paskiem adresu. Nie zabiera fokusu (pisze się dalej w polu), rozwija się płynnie
/// i wygląda jak pozostałe menu Breezy.
/// </summary>
internal sealed class SuggestPanel : Form, IAnimated
{
    private const float RowHeight = 40f, Edge = 6f;

    private Theme _theme = Theme.Light;
    private List<Suggestion> _items = new();
    private readonly List<float> _hoverT = new();
    private int _selected = -1, _mouse = -1;
    private float _openT, _height;
    private bool _nativeRound;

    /// <summary>Wybrano pozycję (drugi argument: otwórz w nowej karcie).</summary>
    public event Action<Suggestion, bool>? Chosen;

    private float Sc => DeviceDpi / 96f;

    public SuggestPanel()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.None;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        HandleCreated += (_, _) => _nativeRound = Dwm.RoundPopup(Handle, _theme);
        SizeChanged += (_, _) => RoundRegion();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            const int WsExNoActivate = 0x08000000, WsExToolWindow = 0x00000080;
            var p = base.CreateParams;
            p.ExStyle |= WsExNoActivate | WsExToolWindow;
            return p;
        }
    }

    protected override void WndProc(ref Message m)
    {
        const int WmMouseActivate = 0x0021, MaNoActivate = 3;
        if (m.Msg == WmMouseActivate)
        {
            m.Result = (IntPtr)MaNoActivate;   // kliknięcie nie odbiera fokusu polu adresu
            return;
        }
        base.WndProc(ref m);
    }

    public int Selected => _selected;
    public Suggestion? Current => _selected >= 0 && _selected < _items.Count ? _items[_selected] : null;

    public void Fill(Form owner, Theme theme, List<Suggestion> items, Rectangle anchor)
    {
        if (items.Count == 0)
        {
            Dismiss();
            return;
        }
        var fresh = !Visible;
        _theme = theme;
        BackColor = theme.Menu;
        _items = items;
        while (_hoverT.Count < items.Count) _hoverT.Add(0f);
        _selected = 0;
        _mouse = -1;

        if (fresh)
        {
            _openT = AnimClock.Enabled ? 0f : 1f;
            _height = 0f;
            Opacity = AnimClock.Enabled ? 0.0 : MenuFader.Translucency;
        }
        Bounds = new Rectangle(anchor.X, anchor.Y, anchor.Width, HeightNow());
        if (fresh)
        {
            if (Owner != owner) Owner = owner;
            Dwm.RoundPopup(Handle, theme);
            Show();
        }
        AnimClock.Request(this);
        Invalidate();
    }

    private float FullHeight => (_items.Count * RowHeight + 2f * Edge) * Sc;

    private int HeightNow()
    {
        if (!AnimClock.Enabled) _height = FullHeight;
        return Math.Max(8, (int)MathF.Ceiling(_height));
    }

    public void Dismiss()
    {
        AnimClock.Cancel(this);
        _items = new List<Suggestion>();
        _selected = _mouse = -1;
        if (Visible) Hide();
    }

    /// <summary>Strzałki: przechodzi po liście w kółko i zwraca wybraną pozycję.</summary>
    public Suggestion? Browse(int step)
    {
        if (_items.Count == 0) return null;
        _selected = ((_selected < 0 ? (step > 0 ? -1 : 0) : _selected) + step + _items.Count) % _items.Count;
        AnimClock.Request(this);
        Invalidate();
        return Current;
    }

    public bool Step(float dt)
    {
        if (IsDisposed || !Visible) return false;
        var busy = AnimClock.Move(ref _height, FullHeight, dt, 0.6f, 16f);
        if (_openT < 1f)
        {
            _openT = Math.Min(1f, _openT + dt / 0.2f);
            busy = true;
        }
        for (var i = 0; i < _items.Count && i < _hoverT.Count; i++)
        {
            var t = _hoverT[i];
            busy |= AnimClock.Move(ref t, i == _selected ? 1f : i == _mouse ? 0.55f : 0f, dt, 0.004f, 16f);
            _hoverT[i] = t;
        }
        var h = HeightNow();
        if (Height != h) Height = h;
        Opacity = MenuFader.Translucency * AnimClock.EaseOut(_openT);
        Invalidate();
        return busy;
    }

    private int RowAt(Point p)
    {
        var index = (int)MathF.Floor((p.Y - Edge * Sc) / (RowHeight * Sc));
        return index >= 0 && index < _items.Count ? index : -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var row = RowAt(e.Location);
        if (row == _mouse) return;
        _mouse = row;
        Cursor = row >= 0 ? Cursors.Hand : Cursors.Default;
        AnimClock.Request(this);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _mouse = -1;
        AnimClock.Request(this);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        var row = RowAt(e.Location);
        if (row < 0 || e.Button == MouseButtons.Right) return;
        var item = _items[row];
        var newTab = e.Button == MouseButtons.Middle || (ModifierKeys & Keys.Control) != 0;
        Chosen?.Invoke(item, newTab);
    }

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

    private static IconKind IconOf(SuggestionKind kind) => kind switch
    {
        SuggestionKind.Address => IconKind.Globe,
        SuggestionKind.Tab => IconKind.Tabs,
        SuggestionKind.Bookmark => IconKind.Bookmark,
        SuggestionKind.History => IconKind.History,
        _ => IconKind.Search,
    };

    protected override void OnPaint(PaintEventArgs e)
    {
        try
        {
            var g = e.Graphics;
            Gfx.Smooth(g);
            g.Clear(_theme.Menu);
            var sc = Sc;
            for (var i = 0; i < _items.Count; i++)
            {
                var item = _items[i];
                var row = new RectangleF(Edge * sc, (Edge + i * RowHeight) * sc, Width - 2f * Edge * sc, RowHeight * sc);
                var t = i < _hoverT.Count ? _hoverT[i] : 0f;
                if (t > 0.01f)
                {
                    using var path = Gfx.Round(RectangleF.Inflate(row, 0, -1f * sc), Gfx.Rad(12f * sc));
                    using var fill = new SolidBrush(AnimClock.Fade(_theme.MenuHover, t));
                    g.FillPath(fill, path);
                }

                var icon = new RectangleF(row.X + 12f * sc, row.Y + (row.Height - 16f * sc) / 2f, 16f * sc, 16f * sc);
                var picture = item.Kind is SuggestionKind.History or SuggestionKind.Bookmark or SuggestionKind.Tab or SuggestionKind.Address
                    ? IconCache.Get(item.Value) : null;
                if (picture != null)
                {
                    SiteIcon.Plate(g, icon, picture, _theme.Dark);
                    g.DrawImage(picture, icon);
                }
                else Icons.Draw(g, IconOf(item.Kind), icon, _theme.TextDim);

                var left = icon.Right + 12f * sc;
                var width = row.Right - 14f * sc - left;
                var font = UiFonts.For(item.Text, UiFonts.Body);
                var textWidth = Math.Min(width * (item.Detail.Length > 0 ? 0.62f : 1f), g.MeasureString(item.Text, font, int.MaxValue, Gfx.LeftFmt).Width + 2f * sc);
                using (var tb = new SolidBrush(_theme.Text))
                    g.DrawString(item.Text, font, tb, new RectangleF(left, row.Y, textWidth, row.Height), Gfx.LeftFmt);
                if (item.Detail.Length > 0 && width - textWidth > 40f * sc)
                {
                    using var db = new SolidBrush(i == 0 || item.Kind == SuggestionKind.Tab ? _theme.Accent : _theme.TextDim);
                    g.DrawString(item.Detail, UiFonts.For(item.Detail, UiFonts.Small), db,
                        new RectangleF(left + textWidth + 8f * sc, row.Y + 0.5f * sc, width - textWidth - 8f * sc, row.Height), Gfx.LeftFmt);
                }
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
            ErrorLog.Paint(ex, "SuggestPanel");
        }
    }
}

/// <summary>
/// Łączy pasek adresu z listą podpowiedzi: reaguje na pisanie, strzałki, Enter i Esc. Okno główne dostaje gotową decyzję.
/// </summary>
internal sealed class OmniBox : IDisposable
{
    private readonly Form _owner;
    private readonly AddressBar _bar;
    private readonly SuggestPanel _panel = new();
    private readonly Func<string, List<Suggestion>> _local;
    private readonly Func<string, CancellationToken, Task<List<string>>> _remote;
    private readonly Func<string> _engine;
    private readonly System.Windows.Forms.Timer _delay = new() { Interval = 140 };
    private CancellationTokenSource? _cancel;
    private List<Suggestion> _own = new();
    private string _typed = "";
    private bool _browsed;   // wybór zrobiono strzałkami, więc Enter otwiera podpowiedź, a nie wpisany tekst

    /// <summary>Enter z wpisanym tekstem.</summary>
    public event Action<string>? Submitted;
    /// <summary>Wybrana podpowiedź i czy otworzyć ją w nowej karcie.</summary>
    public event Action<Suggestion, bool>? Chosen;
    /// <summary>Esc przy zamkniętej liście: przywróć adres strony.</summary>
    public event Action? Cancelled;

    public OmniBox(Form owner, AddressBar bar, Func<string, List<Suggestion>> local,
        Func<string, CancellationToken, Task<List<string>>> remote, Func<string> engine)
    {
        _owner = owner;
        _bar = bar;
        _local = local;
        _remote = remote;
        _engine = engine;

        bar.Typed += OnTyped;
        bar.Browse += OnBrowse;
        bar.FocusLost += Close;
        bar.Submitted += OnSubmit;
        bar.EscapePressed += () =>
        {
            if (_panel.Visible)
            {
                _bar.SetText(_typed, true);
                Close();
            }
            else Cancelled?.Invoke();
        };
        _panel.Chosen += (item, newTab) =>
        {
            Close();
            Chosen?.Invoke(item, newTab);
        };
        _delay.Tick += (_, _) => _ = LoadRemoteAsync();
        owner.LocationChanged += (_, _) => Close();
        owner.SizeChanged += (_, _) => Close();
    }

    public bool IsOpen => _panel.Visible;

    public void Close()
    {
        _delay.Stop();
        _cancel?.Cancel();
        _browsed = false;
        _panel.Dismiss();
    }

    private Rectangle Anchor()
    {
        var gap = (int)(4 * _bar.DeviceDpi / 96f);
        var at = _bar.PointToScreen(new Point(gap, _bar.Height + gap / 2));
        return new Rectangle(at.X, at.Y, _bar.Width - 2 * gap, 0);
    }

    private void OnTyped(string text)
    {
        _typed = text;
        _browsed = false;
        _delay.Stop();
        _cancel?.Cancel();
        if (text.Trim().Length == 0)
        {
            Close();
            return;
        }
        try
        {
            _own = _local(text);
            _panel.Fill(_owner, _bar.Theme, _own, Anchor());
            _delay.Start();
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex, "podpowiedzi");
            Close();
        }
    }

    private async Task LoadRemoteAsync()
    {
        _delay.Stop();
        var text = _typed;
        var cancel = _cancel = new CancellationTokenSource();
        var phrases = await _remote(text, cancel.Token);
        if (cancel.IsCancellationRequested || text != _typed || _browsed || !_panel.Visible || phrases.Count == 0) return;
        _panel.Fill(_owner, _bar.Theme, SuggestService.Merge(_own, phrases, _engine()), Anchor());
    }

    private void OnBrowse(int step)
    {
        if (!_panel.Visible)
        {
            if (_bar.Box.TextLength > 0) OnTyped(_bar.Box.Text);
            return;
        }
        var item = _panel.Browse(step);
        if (item == null) return;
        _browsed = _panel.Selected > 0;
        _bar.SetText(_panel.Selected == 0 ? _typed : item.BoxText, true);
    }

    private void OnSubmit(string text)
    {
        var item = _browsed ? _panel.Current : null;
        Close();
        if (item != null) Chosen?.Invoke(item, false);
        else Submitted?.Invoke(text);
    }

    public void Dispose()
    {
        _delay.Dispose();
        _cancel?.Cancel();
        _panel.Dispose();
    }
}
