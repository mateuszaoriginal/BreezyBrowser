using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace WindBrowser;

internal enum PageKind { Web, Start, Settings, Welcome }

/// <summary>Jedna karta przeglądarki: własny WebView2 + wpis na pasku kart.</summary>
internal sealed class BrowserTab
{
    public WebView2 View { get; private set; } = NewView();
    private static WebView2 NewView() => new() { Dock = DockStyle.Fill, Visible = false };
    /// <summary>Nowy widok po awarii silnika (stary jest już bezużyteczny). Zwraca stary do zwolnienia.</summary>
    public WebView2 ReplaceView()
    {
        var old = View;
        View = NewView();
        InitTask = null;
        Ready = false;
        WebPainted = false;
        Problem = null;
        return old;
    }
    public TabStrip.Item Item { get; } = new();
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    public string? PendingUrl { get; set; }
    /// <summary>Co jest w karcie: zwykła strona, nasza strona startowa albo strona ustawień.</summary>
    public PageKind Kind { get; set; }
    /// <summary>Rodzaj strony, którą właśnie zaczęliśmy ładować przez NavigateToString (ustawia go program, nie strona).</summary>
    public PageKind? PendingKind { get; set; }
    public bool IsStart => Kind == PageKind.Start;
    public bool IsSettings => Kind == PageKind.Settings;
    public bool IsWelcome => Kind == PageKind.Welcome;
    /// <summary>Ostatnia własna strona w tej karcie – żeby „Wstecz” wracało do działającej nowej karty.</summary>
    public PageKind InternalKind { get; set; } = PageKind.Web;
    /// <summary>Strona się nie otworzyła albo karta padła: zamiast niej widać ekran PageOverlay.</summary>
    public PageProblem? Problem { get; set; }
    /// <summary>Silnik pokazał własną stronę błędu (a nie np. przerwał wczytywanie, bo zaczęło się pobieranie).</summary>
    public bool ErrorPage { get; set; }
    /// <summary>Etap ładowania 0–1 (linia postępu w pasku adresu).</summary>
    public float Stage { get; set; }
    public bool IsPopup { get; set; }
    public bool Closed { get; set; }
    public bool Ready { get; set; }
    /// <summary>Zwykła strona już się rysuje: pod nią ma być biel (jak w każdej przeglądarce), nie kolor motywu.</summary>
    public bool WebPainted { get; set; }
    /// <summary>Strony własne (start, ustawienia) są pokazywane dopiero po załadowaniu, żeby nie błysnęło białe tło.</summary>
    public bool Revealed { get; set; } = true;
    /// <summary>Adres, do którego zmierza główna ramka (do odróżnienia reklam w ramkach od samej strony).</summary>
    public string NavTarget { get; set; } = "";
    public Task<bool>? InitTask { get; set; }
    public int Blocked { get; set; }
    public CoreWebView2? Core => View.CoreWebView2;
}

internal sealed class MainForm : Form
{
    // Osobny, losowy klucz dla skrótów: strona internetowa go nie zna, więc nie może sama otwierać kart ani okien
    // wiadomością „udającą” skrót klawiszowy.
    private static readonly string KeyToken = Guid.NewGuid().ToString("N");

    // Skróty działają także wtedy, gdy fokus jest wewnątrz strony.
    private static readonly string KeyScript = @"(function(){
var wv=window.chrome&&window.chrome.webview;if(!wv)return;
var send=wv.postMessage.bind(wv);
window.addEventListener('keydown',function(e){
  try{
    if(!e.isTrusted)return;
    var k=(e.key||'').toLowerCase(),c=e.ctrlKey||e.metaKey,m=null;
    if(c&&!e.altKey){
      if(k==='tab')m=e.shiftKey?'ctrl+shift+tab':'ctrl+tab';
      else if(e.shiftKey){
        if(k==='t')m='ctrl+shift+t';
        else if(k==='b')m='ctrl+shift+b';
        else if(k==='a')m='ctrl+shift+a';
        else if(k==='delete')m='ctrl+shift+delete';
        else if(k==='pageup')m='ctrl+shift+pageup';
        else if(k==='pagedown')m='ctrl+shift+pagedown';
        else if(k==='n'){e.preventDefault();e.stopPropagation();send('priv:__KEY__');return;}
      }
      else if(k.length===1&&'twldhjor,123456789'.indexOf(k)>=0)m='ctrl+'+k;
    }else if((k==='f11'||k==='f5')&&!c&&!e.altKey&&!e.shiftKey)m=k;
    if(m){e.preventDefault();e.stopPropagation();send('key:__KEY__:'+m);}
  }catch(x){}
},true);
})();".Replace("__KEY__", KeyToken);

    private readonly AppSettings _settings = AppSettings.Load();
    private readonly BookmarkStore _bookmarks = new();
    private readonly HistoryStore _history = new();
    private readonly TileStore _tiles = new();
    private readonly UpdateFlow _update = new();
    private readonly ToastControl _toast = new();
    private bool _isActive = true;
    private readonly DownloadManager _downloads;
    private readonly AdBlocker _adBlock = new();
    private Theme _theme;

    private readonly Panel _content = new() { Dock = DockStyle.Fill };
    private readonly TabStrip _tabStrip = new() { Dock = DockStyle.Top, Height = 48 };
    private readonly Toolbar _toolbar = new() { Dock = DockStyle.Top, Height = 50 };
    private readonly BookmarkBar _bookmarkBar = new() { Dock = DockStyle.Top, Height = 36 };
    private readonly BreezyTip _tips = new();
    private readonly PageOverlay _overlay = new();
    private readonly ThemeFade _themeFade;
    private readonly OmniBox _omni;
    private Theme _barsTheme;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };

    private readonly List<BrowserTab> _tabs = new();
    private readonly Stack<(string Url, int Index, bool Pinned)> _closedUrls = new();
    private BrowserTab? _current;
    private Task<CoreWebView2Environment>? _envTask;
    private Task? _cookiePolicy;
    private bool _goodbyeDone;           // porządki przy zamykaniu (ciasteczka, sesja) już zrobione
    private bool _runtimeWarningShown;

    private DownloadsForm? _downloadsForm;
    private int _tickCount;
    private string _lastShieldTip = "";
    private string _lastCombo = "";
    private long _lastComboAt;

    private bool _fullscreen;
    private FormWindowState _savedState;
    private Rectangle _savedBounds;
    private long _savedStyle;

    /// <summary>Okno prywatne: karty InPrivate, bez historii, sesji i zapisywania ikon odwiedzanych stron.</summary>
    private readonly bool _private;
    private long _lastPrivateLaunch;

    private static readonly double[] ZoomSteps =
        { 0.25, 0.33, 0.5, 0.67, 0.75, 0.8, 0.9, 1, 1.1, 1.25, 1.5, 1.75, 2, 2.5, 3, 4, 5 };

    public MainForm(bool isPrivate = false)
    {
        _private = isPrivate;
        Gfx.Roundness = Gfx.RoundnessFor(_settings.CornerRadius);
        AnimClock.Mode = _settings.Motion;
        IconCache.Init();
        _theme = _barsTheme = ResolveTheme();
        _themeFade = new ThemeFade(theme =>
        {
            ApplyBars(theme);
            // wszystkie części pasków rysują tę samą klatkę naraz, inaczej przyciski zostawałyby w tyle za tłem
            UpdateTree(_tabStrip);
            UpdateTree(_toolbar);
            UpdateTree(_bookmarkBar);
        });
        _downloads = new DownloadManager(() => _settings.EffectiveDownloadFolder);

        Text = _private ? AppInfo.Name + " (okno prywatne)" : AppInfo.Name;
        // Rozmiary skalujemy sami (ScaleBars): automatyczne skalowanie WinForms działa, zanim powstaną paski,
        // więc przy skali Windows 125–150% zostawały za niskie i ściśnięte.
        AutoScaleMode = AutoScaleMode.None;
        Font = UiFonts.Create(9.5f);
        var sc = DeviceDpi / 96f;
        var area = Screen.PrimaryScreen?.WorkingArea.Size ?? new Size(1366, 768);
        MinimumSize = new Size((int)Math.Min(760 * sc, area.Width * 0.9f), (int)Math.Min(480 * sc, area.Height * 0.9f));
        ClientSize = new Size((int)Math.Min(1280 * sc, area.Width * 0.94f), (int)Math.Min(820 * sc, area.Height * 0.92f));
        StartPosition = FormStartPosition.CenterScreen;
        try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        try { if (Icon != null) _tabStrip.AppIcon = Icon.ToBitmap(); } catch { }

        // Kolejność: najpierw element wypełniający, potem paski (ostatni dodany ląduje na samej górze).
        Controls.Add(_content);
        Controls.Add(_bookmarkBar);
        Controls.Add(_toolbar);
        Controls.Add(_tabStrip);
        Controls.Add(_toast);
        _content.Controls.Add(_overlay);
        _toast.Theme = _theme;
        _tabStrip.Shape = _settings.TabShape;
        _tabStrip.TopGap = _settings.TabTopGap;
        _tabStrip.Badge = _private ? "Prywatne" : "";
        MenuStyle.Current = _theme;
        IconCache.Saved += PushTileIcons;

        ErrorLog.Notice += message =>
        {
            try
            {
                if (IsHandleCreated && !IsDisposed)
                    BeginInvoke(new Action(() => _toast.ShowToast(message, "Otwórz dziennik", OpenLogFolder)));
            }
            catch
            {
                // okno się zamyka
            }
        };
        _tiles.Changed += RefreshStartPages;
        _bookmarks.Changed += RefreshStartPages;
        _update.Changed += () =>
        {
            if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(() => SyncSettingsTabs()));
        };

        // adres w innym alfabecie (np. japońskim) dostaje czcionkę systemową, żeby nie pokazały się kwadraty
        var addressFont = UiFonts.Create(11f);
        var addressBox = _toolbar.Address.Box;
        addressBox.Font = addressFont;
        addressBox.TextChanged += (_, _) =>
        {
            var font = UiFonts.For(addressBox.Text, addressFont);
            if (!ReferenceEquals(addressBox.Font, font)) addressBox.Font = font;
        };
        _bookmarkBar.Bind(_bookmarks);
        _bookmarkBar.Visible = _settings.ShowBookmarksBar;
        _toolbar.ProfileOnLeft = _settings.ProfileButtonSide == "left";

        _omni = new OmniBox(this, _toolbar.Address, SuggestLocal,
            (text, cancel) => _private ? Task.FromResult(new List<string>()) : SuggestService.RemoteAsync(text, _settings, cancel),
            () => _settings.EngineLabel);

        WireTabStrip();
        WireToolbar();
        WireOverlay();
        WireBookmarkBar();

        _bookmarks.Changed += UpdateStar;
        _downloads.Changed += UpdateDownloadsBadge;
        _downloads.Started += _ => ShowDownloads(true);

        _timer.Tick += (_, _) => OnSecondTick();
    }

    private BrowserTab? Current => _current;

    /// <summary>Motyw z ustawień; jeśli wybrano własny kolor akcentu, nakłada go na motyw.</summary>
    private Theme ResolveTheme()
    {
        var theme = Theme.ByName(_settings.Theme);
        return AppSettings.TryParseHex(_settings.AccentColor, out var accent) ? theme.WithAccent(accent) : theme;
    }

    /// <summary>Nieaktywne karty dostają niski priorytet pamięci (WebView2 może wtedy zwolnić zasoby).</summary>
    private static void SetMemoryLevel(BrowserTab tab, bool active)
    {
        try
        {
            if (tab.Core == null) return;
            tab.Core.MemoryUsageTargetLevel = active
                ? CoreWebView2MemoryUsageTargetLevel.Normal
                : CoreWebView2MemoryUsageTargetLevel.Low;
        }
        catch
        {
            // starszy runtime bez tej funkcji – pomijamy
        }
    }

    // ======================================================================
    //  Start, motyw, zamykanie
    // ======================================================================

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        MenuStyle.Scale = DeviceDpi / 96f;
        ScaleBars();
        UpdateBackdrop();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        MenuStyle.Scale = DeviceDpi / 96f;
        ScaleBars();
        UpdateBackdrop();
    }

    /// <summary>Wysokości pasków w skali ekranu ustawionej w Windows (100%, 125%, 150%…).</summary>
    private void ScaleBars()
    {
        var sc = DeviceDpi / 96f;
        _tabStrip.Height = _tabStrip.PreferredHeight;
        _toolbar.Height = (int)Math.Round(50 * sc);
        _bookmarkBar.Height = (int)Math.Round(36 * sc);
    }

    // ======================================================================
    //  Okno bez osobnego paska tytułu: pasek kart zajmuje jego miejsce
    // ======================================================================

    private const int WmNcCalcSize = 0x0083;
    private const int WmNcHitTest = 0x0084;
    private const int HtClient = 1, HtCaption = 2, HtTop = 12, HtTopLeft = 13, HtTopRight = 14;

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetricsForDpi(int index, uint dpi);

    /// <summary>Grubość niewidocznej ramki okna (przy maksymalizacji okno wystaje o tyle poza ekran).</summary>
    private int FrameThickness()
    {
        const int SmCyFrame = 33, SmCxPaddedBorder = 92;
        try
        {
            var dpi = (uint)Math.Max(96, DeviceDpi);
            return GetSystemMetricsForDpi(SmCyFrame, dpi) + GetSystemMetricsForDpi(SmCxPaddedBorder, dpi);
        }
        catch
        {
            return GetSystemMetrics(SmCyFrame) + GetSystemMetrics(SmCxPaddedBorder);
        }
    }

    private const int WmSettingChange = 0x001A;

    /// <summary>Płynne przejście pasków z jednego motywu w drugi (ok. 0,45 s).</summary>
    private sealed class ThemeFade : IAnimated
    {
        private readonly Action<Theme> _apply;
        private Theme _from = Theme.Light, _to = Theme.Light;
        private float _t = 1f;

        public ThemeFade(Action<Theme> apply) => _apply = apply;

        public void Start(Theme from, Theme to)
        {
            _from = from;
            _to = to;
            _t = 0f;
            _apply(Theme.Blend(from, to, 0f));
            AnimClock.Request(this);
        }

        public void Stop()
        {
            _t = 1f;
            AnimClock.Cancel(this);
        }

        public bool Step(float dt)
        {
            _t = Math.Min(1f, _t + dt / 0.45f);
            _apply(_t >= 1f ? _to : Theme.Blend(_from, _to, AnimClock.EaseInOut(_t)));
            return _t < 1f;
        }
    }

    /// <summary>W Windows włączono albo wyłączono animacje: Breezy robi to samo (gdy ruch jest „jak w Windows”).</summary>
    private void FollowSystemMotion()
    {
        if (IsDisposed || !AnimClock.RefreshSystem()) return;
        UpdateWind();
        RefreshStartPages();
        SyncSettingsTabs();
    }

    /// <summary>Windows przełączył tryb jasny/ciemny: motyw Breezy i „Systemowy” zmieniają się od razu.</summary>
    private void FollowSystemTheme()
    {
        if (IsDisposed || !Theme.RefreshSystem()) return;
        ChangeTheme(ResolveTheme());
        RefreshStartPages();
        SyncSettingsTabs();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmSettingChange && m.LParam != IntPtr.Zero && Marshal.PtrToStringUni(m.LParam) == "ImmersiveColorSet")
        {
            base.WndProc(ref m);
            if (IsHandleCreated) BeginInvoke(new Action(FollowSystemTheme));
            return;
        }

        if (m.Msg == WmSettingChange && IsHandleCreated) BeginInvoke(new Action(FollowSystemMotion));

        if (!_fullscreen && m.Msg == WmNcCalcSize && m.WParam != IntPtr.Zero)
        {
            // Zostawiamy zwykłe obramowanie z lewej, prawej i dołu (rozciąganie, przyciąganie, cień),
            // ale górną część (pasek tytułu) oddajemy paskowi kart.
            var top = Marshal.ReadInt32(m.LParam, 4);
            base.WndProc(ref m);
            // Windows 11 sam rysuje ramkę (kolor ustawia Dwm.ApplyMain); na Windows 10 rysujemy ją sami (OnPaint),
            // dlatego u góry nie zostawiamy tam żadnego paska systemowego.
            var frame = WindowState == FormWindowState.Maximized ? FrameThickness() : Dwm.Win11 ? 1 : 0;
            Marshal.WriteInt32(m.LParam, 4, top + frame);
            m.Result = IntPtr.Zero;
            return;
        }

        if (!_fullscreen && m.Msg == WmNcHitTest)
        {
            base.WndProc(ref m);
            if (m.Result == new IntPtr(HtClient))
            {
                var l = m.LParam.ToInt64();
                var screen = new Point((short)(l & 0xFFFF), (short)((l >> 16) & 0xFFFF));
                var p = PointToClient(screen);
                var maximized = WindowState == FormWindowState.Maximized;
                var edge = (int)(4 * DeviceDpi / 96f);
                var corner = (int)(10 * DeviceDpi / 96f);
                if (!maximized && p.Y < edge)
                    m.Result = new IntPtr(p.X < corner ? HtTopLeft : p.X >= ClientSize.Width - corner ? HtTopRight : HtTop);
                else if (_tabStrip.Visible && _tabStrip.IsDragArea(_tabStrip.PointToClient(screen)))
                    m.Result = new IntPtr(HtCaption); // puste miejsce na pasku kart: przeciąganie okna, dwuklik = maksymalizacja
            }
            return;
        }

        base.WndProc(ref m);
    }

    /// <summary>Windows 10: 1 px miejsca na własną ramkę z każdej strony (nie w pełnym ekranie i nie po maksymalizacji).</summary>
    private void UpdateFrame()
    {
        var want = !Dwm.Win11 && !_fullscreen && WindowState == FormWindowState.Normal ? 1 : 0;
        if (Padding.All == want) return;
        Padding = new Padding(want);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Padding.All <= 0) return;
        using var pen = new Pen(_theme.Frame, 1f);
        e.Graphics.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        UpdateFrame();
        if (!Dwm.Win11) Invalidate();
        _tabStrip.Maximized = WindowState == FormWindowState.Maximized;

        // zminimalizowane okno: animacje strony startowej stoją
        var minimized = WindowState == FormWindowState.Minimized;
        if (minimized != _wasMinimized)
        {
            _wasMinimized = minimized;
            foreach (var tab in _tabs) PostAnim(tab, AnimAllowed && tab == _current);
            UpdateWind();
        }
    }

    /// <summary>Animacja wiatru na stronie startowej działa tylko w aktywnym, niezminimalizowanym oknie.</summary>
    private bool AnimAllowed => _isActive && WindowState != FormWindowState.Minimized;

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        _isActive = true;
        ReloadShared();
        if (Current != null) PostAnim(Current, AnimAllowed);
        UpdateWind();
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        MenuGuard.CloseAll();
        _omni.Close();
        _isActive = false;
        if (!_private) _history.Flush();     // zanim przejdziesz do innego okna, historia jest już na dysku
        if (Current != null) PostAnim(Current, false);
        UpdateWind();
    }

    /// <summary>Okno zwykłe i prywatne korzystają z tych samych plików profilu – po powrocie bierzemy świeży stan.</summary>
    private void ReloadShared()
    {
        if (!IsHandleCreated || _tabs.Count == 0) return;
        try
        {
            _bookmarks.ReloadIfChanged();
            _history.ReloadIfChanged();
            _tiles.ReloadIfChanged();
            if (_settings.ReloadIfChanged())
            {
                ApplyAllSettings();
                SyncSettingsTabs();
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex, "wczytywanie zmian z innego okna");
        }
    }

    /// <summary>Delikatne podmuchy wiatru na pasku kart: tylko w Breezy, w aktywnym oknie i gdy animacje są włączone.</summary>
    private void UpdateWind() =>
        _tabStrip.Wind = _theme.Breeze && AnimClock.Enabled && _settings.AnimatedBackground && AnimAllowed;

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        _toast.Position();
    }

    private bool _wasMinimized;

    /// <summary>Włącza lub zatrzymuje animację wiatru na stronie startowej danej karty.</summary>
    private static void PostAnim(BrowserTab tab, bool on)
    {
        if (!tab.IsStart || tab.Core == null) return;
        try { tab.Core.PostWebMessageAsString(on ? "anim:on" : "anim:off"); }
        catch { /* strona jeszcze się ładuje – i tak ruszy sama */ }
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        ApplyTheme(_theme);
        UpdateDownloadsBadge();
        _timer.Start();
        OpenStartupTabs();
        // brakujące ikony stron (zakładki, kafelki) pobieramy po cichu w tle
        IconCache.EnsureMany(_bookmarks.Items.Select(b => b.Url).Concat(_tiles.Items.Select(t => t.Url)));
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.Cancel) return;
        MainMenuPanel.CloseCurrent();
        _omni.Close();
        _tabStrip.Wind = false;
        _timer.Stop();
        if (_private) return;               // okno prywatne niczego nie zostawia po sobie
        SaveSession();
        _history.Flush();
        _settings.ReloadIfChanged();        // nie nadpisujemy zmian zrobionych w innym oknie
        _settings.Save();

        // Ciasteczka obsługuje silnik asynchronicznie. Okno znika od razu, a program kończy się chwilę później,
        // gdy silnik potwierdzi zapis sesji albo usunięcie danych (przy zamykaniu systemu nie czekamy).
        var core = _tabs.Select(t => t.Core).FirstOrDefault(c => c != null);
        var needed = !_settings.KeepCookies || _settings.StartupMode == "continue";
        if (_goodbyeDone || core == null || !needed || e.CloseReason == CloseReason.WindowsShutDown)
        {
            if (!needed) SessionVault.Forget();
            return;
        }
        e.Cancel = true;
        _goodbyeDone = true;
        Hide();
        _ = GoodbyeAsync(core);
    }

    private async Task GoodbyeAsync(CoreWebView2 core)
    {
        try
        {
            var work = _settings.KeepCookies ? SessionVault.SaveAsync(core) : core.Profile.ClearBrowsingDataAsync(SiteData.AllSiteData);
            if (!_settings.KeepCookies) SessionVault.Forget();
            await Task.WhenAny(work, Task.Delay(2500));
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex, "porządki przy zamykaniu");
        }
        Close();
    }

    private void ApplyTheme(Theme theme)
    {
        _themeFade.Stop();
        _theme = theme;
        MenuStyle.Current = theme;
        _tips.Theme = theme;
        Theme.GlassActive = theme.Glass && Dwm.BackdropSupported;

        UpdateFrame();
        foreach (var tab in _tabs) SetViewBackground(tab);
        ApplyBars(theme);
        _overlay.Theme = theme;

        UpdateProfileButton();
        UpdateBackdrop();
        UpdateWind();
        UpdateStar();
        UpdateShield();
        Invalidate(true);
    }

    /// <summary>Kolory pasków. W trakcie płynnej zmiany motywu wywoływane co klatkę z motywem pośrednim.</summary>
    private void ApplyBars(Theme theme)
    {
        _barsTheme = theme;
        BackColor = theme.Chrome;
        _content.BackColor = theme.Behind;
        _tabStrip.Theme = theme;
        _toast.Theme = theme;
        _toolbar.Theme = theme;
        _bookmarkBar.Theme = theme;
        _toolbar.Address.Theme = theme;
    }

    private static void UpdateTree(Control control)
    {
        if (!control.IsHandleCreated || !control.Visible) return;
        control.Update();
        foreach (Control child in control.Controls) UpdateTree(child);
    }

    /// <summary>Zmienia motyw całego okna; paski, karty i przyciski przechodzą w nowe kolory płynnie.</summary>
    private void ChangeTheme(Theme target)
    {
        var from = _barsTheme;
        ApplyTheme(target);
        if (AnimClock.Enabled && IsHandleCreated && Visible && !from.Glass && !target.Glass && !Theme.Same(from, target))
            _themeFade.Start(from, target);
    }

    private void UpdateBackdrop()
    {
        if (!IsHandleCreated) return;
        var top = _fullscreen ? 0 : _tabStrip.Height + (_toolbar.Visible ? _toolbar.Height : 0) + (_bookmarkBar.Visible ? _bookmarkBar.Height : 0);
        Dwm.ApplyMain(this, _theme, top);
    }

    // ======================================================================
    //  Podpięcie kontrolek
    // ======================================================================

    private void WireTabStrip()
    {
        _tabStrip.TabSelected += i => SelectTab(i);
        _tabStrip.PressEnded += FocusCurrent;
        _tabStrip.TabCloseRequested += i =>
        {
            if (i >= 0 && i < _tabs.Count) CloseTab(_tabs[i]);
        };
        _tabStrip.NewTabRequested += () => AddTab(null, false);
        _tabStrip.TabMoved += (from, to) =>
        {
            if (from < 0 || from >= _tabs.Count || to < 0 || to >= _tabs.Count) return;
            var moved = _tabs[from];
            _tabs.RemoveAt(from);
            _tabs.Insert(to, moved);
        };
        _tabStrip.TabContext += ShowTabMenu;
        _tabStrip.ListRequested += ShowTabList;
        _tabStrip.TabMuteRequested += i => { if (i >= 0 && i < _tabs.Count) ToggleMute(_tabs[i]); };
        _tabStrip.TipChanged += text => _tips.SetToolTip(_tabStrip, text);
        _tabStrip.CaptionClicked += button =>
        {
            switch (button)
            {
                case CaptionButton.Minimize: WindowState = FormWindowState.Minimized; break;
                case CaptionButton.Maximize:
                    WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
                    break;
                case CaptionButton.Close: Close(); break;
            }
        };
    }

    private void WireToolbar()
    {
        var t = _toolbar;

        t.Back.Click += (_, _) => { var c = Current?.Core; if (c?.CanGoBack == true) c.GoBack(); };
        t.Forward.Click += (_, _) => { var c = Current?.Core; if (c?.CanGoForward == true) c.GoForward(); };
        t.Reload.Click += (_, _) =>
        {
            var tab = Current;
            if (tab?.Core == null) return;
            if (tab.Item.Loading) tab.Core.Stop();
            else ReloadTab(tab);
        };
        t.Home.Click += (_, _) => GoHome();
        t.Shield.Click += (_, _) => ToggleAdBlock();
        t.Downloads.Click += (_, _) => ShowDownloads(false);
        t.Menu.Click += (_, _) => ShowMainMenu();
        t.Profile.Click += (_, _) => ShowProfileMenu();
        t.Address.Star.Click += (_, _) => ToggleBookmark();

        t.Address.SiteButton.Click += (_, _) => _ = ShowSitePanelAsync();
        _omni.Submitted += text =>
        {
            NavigateTo(text);
            FocusPage();
        };
        _omni.Chosen += (item, newTab) =>
        {
            if (item.Kind == SuggestionKind.Tab && SwitchToTab(item.Value)) return;
            if (newTab) AddTab(item.Value, true);
            else NavigateTo(item.Value);
            FocusPage();
        };
        _omni.Cancelled += () =>
        {
            UpdateAddress(true);
            FocusPage();
        };

        _tips.SetToolTip(t.Back, "Wstecz (Alt+←)");
        _tips.SetToolTip(t.Forward, "Dalej (Alt+→)");
        _tips.SetToolTip(t.Reload, "Odśwież (F5)");
        _tips.SetToolTip(t.Home, "Strona startowa (Alt+Home)");
        _tips.SetToolTip(t.Downloads, "Pobrane (Ctrl+J)");
        _tips.SetToolTip(t.Menu, "Menu");
        _tips.SetToolTip(t.Profile, "Profil: " + Profiles.Current);
        _tips.SetToolTip(t.Address.Star, "Dodaj do zakładek (Ctrl+D)");
        _tips.SetToolTip(t.Address.SearchButton, "Przejdź (Enter)");
        _tips.SetToolTip(t.Address.SiteButton, "Informacje o stronie: połączenie, ciasteczka i zgody");
    }

    private void WireOverlay()
    {
        _overlay.Theme = _theme;
        _overlay.Retry += () =>
        {
            if (Current == null) return;
            if (Current.Problem is { EngineStopped: true }) RestartEngine();
            else if (Current.Problem == PageProblem.Crashed) ReloadCrashed(Current);
            else Current.Core?.Reload();
        };
        _overlay.Search += () =>
        {
            var host = IconCache.HostOf(Current?.NavTarget);
            if (Current != null && host.Length > 0) NavigateTab(Current, _settings.BuildSearchUrl(host));
        };
        // wrócił internet: strona, która czekała na sieć, otwiera się sama
        System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged += OnNetworkChanged;
        FormClosed += (_, _) =>
        {
            System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged -= OnNetworkChanged;
            _omni.Dispose();
        };
    }

    private void OnNetworkChanged(object? sender, System.Net.NetworkInformation.NetworkAvailabilityEventArgs e)
    {
        if (!e.IsAvailable || !IsHandleCreated || IsDisposed) return;
        try
        {
            BeginInvoke(new Action(async () =>
            {
                await Task.Delay(1500);   // adres sieci bywa gotowy chwilę po podłączeniu
                foreach (var tab in _tabs.Where(t => t.Problem is { WaitsForNetwork: true }).ToList()) tab.Core?.Reload();
            }));
        }
        catch (InvalidOperationException)
        {
            // okno właśnie się zamyka
        }
    }

    /// <summary>Własne podpowiedzi paska adresu i pola na nowej karcie (karty, zakładki, historia).</summary>
    private List<Suggestion> SuggestLocal(string text) =>
        SuggestService.Local(text, _settings, _tabs.Where(t => t != _current && t.Kind == PageKind.Web && IsWeb(t.Url)).Select(t => (t.Title, t.Url)),
            _bookmarks, _history);

    private void FocusPage()
    {
        if (Current?.View is { Visible: true } view) view.Focus();
        else ActiveControl = null;   // strona jeszcze niewidoczna: pole adresu i tak ma przestać być edytowane
    }

    private ToolStripMenuItem BookmarkItem(Bookmark bm)
    {
        var title = string.IsNullOrWhiteSpace(bm.Title) ? bm.Url : bm.Title;
        if (title.Length > 48) title = title[..48] + "…";
        var item = MenuEntry(title, () => { if (Current != null) NavigateTab(Current, bm.Url); });
        var icon = IconCache.Get(bm.Url);
        if (icon != null)
        {
            item.Image = new Bitmap(icon, (int)Math.Round(16f * MenuStyle.Scale), (int)Math.Round(16f * MenuStyle.Scale));
        }
        else
        {
            item.Image = MenuIcons.Get(IconKind.Globe, _theme.TextDim, MenuStyle.Scale);
        }
        return item;
    }

    private string? AskFolderName()
    {
        var r = FieldsDialog.Ask(this, _theme, "Nowy folder", "Utwórz", ("Nazwa folderu", ""));
        return r != null && r[0].Length > 0 ? r[0] : null;
    }

    private void WireBookmarkBar()
    {
        _bookmarkBar.Opened += (bm, newTab) =>
        {
            if (newTab) AddTab(bm.Url, true);
            else if (Current != null) NavigateTab(Current, bm.Url);
        };

        _bookmarkBar.ContextRequested += (bm, pos) =>
        {
            var menu = NewMenu();
            menu.Items.Add(MenuEntry("Otwórz w nowej karcie", () => AddTab(bm.Url, true), null, IconKind.Plus));
            menu.Items.Add(MenuEntry("Edytuj…", () =>
            {
                var r = FieldsDialog.Ask(this, _theme, "Edytuj zakładkę", "Zapisz", ("Nazwa", bm.Title), ("Adres", bm.Url));
                if (r != null) _bookmarks.Update(bm, r[0], r[1]);
            }, null, IconKind.Bookmark));

            var move = SubMenu("Przenieś do", IconKind.Folder);
            move.DropDownItems.Add(MenuEntry("Pasek zakładek", () => _bookmarks.SetFolder(bm, ""), null, IconKind.None, bm.Folder.Length == 0));
            foreach (var folder in _bookmarks.Folders())
            {
                var f = folder;
                move.DropDownItems.Add(MenuEntry(f, () => _bookmarks.SetFolder(bm, f), null, IconKind.None, bm.Folder == f));
            }
            move.DropDownItems.Add(MenuEntry(BookmarkStore.OtherFolder, () => _bookmarks.SetFolder(bm, BookmarkStore.OtherFolder),
                null, IconKind.None, bm.Folder == BookmarkStore.OtherFolder));
            move.DropDownItems.Add(new ToolStripSeparator());
            move.DropDownItems.Add(MenuEntry("Nowy folder…", () =>
            {
                var name = AskFolderName();
                if (name != null) _bookmarks.SetFolder(bm, name);
            }, null, IconKind.Plus));
            menu.Items.Add(move);

            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(MenuEntry("Usuń zakładkę", () => _bookmarks.Remove(bm.Url), null, IconKind.Close));
            menu.Show(pos);
        };

        _bookmarkBar.FolderRequested += (folder, pos) =>
        {
            var menu = NewMenu();
            foreach (var bm in _bookmarks.Items.Where(b => b.Folder == folder)) menu.Items.Add(BookmarkItem(bm));
            if (menu.Items.Count == 0) menu.Items.Add(MenuEntry("Folder jest pusty", () => { }));
            menu.Show(pos);
        };

        _bookmarkBar.FolderContextRequested += (folder, pos) =>
        {
            var menu = NewMenu();
            menu.Items.Add(MenuEntry("Otwórz wszystkie w nowych kartach", () =>
            {
                foreach (var bm in _bookmarks.Items.Where(b => b.Folder == folder).ToList()) AddTab(bm.Url, true);
            }, null, IconKind.Plus));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(MenuEntry("Usuń folder (zakładki wracają na pasek)", () =>
            {
                foreach (var bm in _bookmarks.Items.Where(b => b.Folder == folder).ToList()) _bookmarks.SetFolder(bm, "");
            }, null, IconKind.Close));
            menu.Show(pos);
        };

        _bookmarkBar.OverflowRequested += (rest, pos) =>
        {
            var menu = NewMenu();
            foreach (var entry in rest)
            {
                if (entry.Bookmark != null)
                {
                    menu.Items.Add(BookmarkItem(entry.Bookmark));
                }
                else if (entry.Folder != null)
                {
                    var folder = entry.Folder;
                    var sub = SubMenu(folder, IconKind.Folder);
                    foreach (var bm in _bookmarks.Items.Where(b => b.Folder == folder)) sub.DropDownItems.Add(BookmarkItem(bm));
                    menu.Items.Add(sub);
                }
            }
            menu.Show(pos);
        };

        _bookmarkBar.UrlDropped += url =>
        {
            if (_bookmarks.Contains(url)) return;
            var title = Current != null && Current.Url == url && !string.IsNullOrWhiteSpace(Current.Title)
                ? Current.Title
                : IconCache.HostOf(url);
            _bookmarks.Add(title, url);
            _ = IconCache.EnsureAsync(url);
            UpdateStar();
        };

        _bookmarkBar.DroppedOnFolder += (bm, folder) => _bookmarks.SetFolder(bm, folder);
    }

    // ======================================================================
    //  Karty
    // ======================================================================

    private BrowserTab AddTab(string? input, bool afterCurrent, bool popup = false, PageKind page = PageKind.Start, bool lazy = false, string? title = null)
    {
        var tab = new BrowserTab
        {
            PendingUrl = input == null ? null : ResolveInput(input),
            IsPopup = popup,
            Kind = input == null && !popup ? page : PageKind.Web,
        };
        tab.Revealed = tab.Kind == PageKind.Web;          // własne strony pokazujemy po załadowaniu (bez białego błysku)
        tab.Item.UseAppIcon = tab.Kind != PageKind.Web;   // ikona Breezy zamiast kółka z kreską
        SetViewBackground(tab);
        if (tab.Kind != PageKind.Web) UpdateTabItem(tab);
        tab.Item.Address = tab.PendingUrl ?? "";
        if (IconCache.HostOf(tab.PendingUrl) is { Length: > 0 } host) tab.Item.Title = host;   // zanim strona poda swój tytuł

        var at = afterCurrent && _current != null ? Math.Max(_tabs.IndexOf(_current) + 1, _tabs.Count(t => t.Item.Pinned)) : _tabs.Count;
        _tabs.Insert(at, tab);
        _content.Controls.Add(tab.View);
        _tabStrip.Insert(at, tab.Item);
        if (lazy)
        {
            // karta z poprzedniej sesji: silnik uruchomi się dopiero, gdy ją otworzysz (oszczędza pamięć)
            tab.Url = tab.PendingUrl ?? "";
            tab.Title = title ?? "";
            tab.Item.Title = string.IsNullOrWhiteSpace(title) ? IconCache.HostOf(input) : title;
            if (IconCache.Get(input) is { } saved) tab.Item.Icon = new Bitmap(saved);
            return tab;
        }
        tab.InitTask = InitTabAsync(tab);
        SelectTab(at);
        return tab;
    }

    private void SelectTab(int index)
    {
        if (index < 0 || index >= _tabs.Count) return;
        var next = _tabs[index];
        MenuGuard.CloseAll();
        ProfilePanel.CloseCurrent();
        MainMenuPanel.CloseCurrent();

        if (_current != null && _current != next)
        {
            _current.View.Visible = false;
            SetMemoryLevel(_current, false);
            PostAnim(_current, false);
        }
        _current = next;
        if (next.InitTask == null && !next.Closed) next.InitTask = InitTabAsync(next);
        UpdateBars();
        UpdateOverlay();   // pokazuje stronę, a gdy się nie otworzyła – ekran błędu
        SetMemoryLevel(next, true);
        PostAnim(next, AnimAllowed);
        _tabStrip.SelectedIndex = index;
        UpdateUi();
        _omni.Close();
        UpdateAddress(true);   // przy zmianie karty adres zawsze pokazuje adres TEJ karty (pusty na nowej)
        _toolbar.Address.ResetProgress(next.Item.Loading && next.Kind == PageKind.Web, next.Stage);

        // w czasie trzymania karty myszą nie przenosimy fokusu – przerwałoby to przeciąganie (patrz PressEnded)
        if (!_tabStrip.Pressing) FocusCurrent();
    }

    private void FocusCurrent()
    {
        var tab = _current;
        if (tab == null || !tab.Ready) return;
        if (tab.IsStart) FocusAddress();
        else FocusPage();
    }

    /// <summary>Paski okna: na ekranie powitalnym i w pełnym ekranie są schowane.</summary>
    private void UpdateBars()
    {
        var welcome = _current?.IsWelcome == true;
        _tabStrip.Visible = !_fullscreen;
        _toolbar.Visible = !_fullscreen && !welcome;
        _bookmarkBar.Visible = !_fullscreen && !welcome && _settings.ShowBookmarksBar;
        UpdateBackdrop();
    }

    /// <summary>Widać albo stronę, albo ekran błędu tej karty – nigdy oba naraz.</summary>
    private void UpdateOverlay()
    {
        var tab = _current;
        if (tab == null) return;
        if (tab.Problem != null)
        {
            tab.View.Visible = false;
            _overlay.ShowProblem(tab.Problem);
        }
        else
        {
            tab.View.Visible = tab.Revealed;   // własna strona jeszcze się ładuje: widać tło motywu, nie białe pole
            _overlay.HideProblem();
        }
    }

    private void SetProblem(BrowserTab tab, PageProblem? problem)
    {
        if (tab.Problem == problem) return;
        tab.Problem = problem;
        if (tab == _current) UpdateOverlay();
    }

    /// <summary>Odświeża kartę. Własne strony budujemy od nowa, bo silnik nie potrafi ich odświeżyć.</summary>
    private void ReloadTab(BrowserTab? tab)
    {
        if (tab?.Core == null) return;
        if (tab.IsStart) ShowStartPage(tab);
        else if (tab.IsSettings) ShowSettingsPage(tab);
        else if (tab.IsWelcome) ShowWelcomePage(tab);
        else if (tab.Problem == PageProblem.Crashed) ReloadCrashed(tab);
        else tab.Core.Reload();
    }

    private void ReloadCrashed(BrowserTab tab)
    {
        SetProblem(tab, null);
        try { tab.Core?.Reload(); }
        catch (Exception ex) { ErrorLog.Write(ex, "odświeżanie karty po awarii"); }
    }

    /// <summary>Po zatrzymaniu całego silnika: każda karta dostaje nowy widok, a otwarta strona ładuje się od nowa.</summary>
    private void RestartEngine()
    {
        _envTask = null;
        foreach (var tab in _tabs)
        {
            var kind = tab.Kind;
            var url = tab.Url;
            var old = tab.ReplaceView();
            _content.Controls.Remove(old);
            try { old.Dispose(); } catch { /* silnik już nie działa */ }
            tab.PendingUrl = kind == PageKind.Web && IsWeb(url) ? url : null;
            tab.Kind = tab.PendingUrl == null && kind == PageKind.Web ? PageKind.Start : kind;
            tab.Revealed = tab.Kind == PageKind.Web;
            SetViewBackground(tab);
            _content.Controls.Add(tab.View);
        }
        if (_current != null) SelectTab(_tabs.IndexOf(_current));
    }

    private bool SwitchToTab(string url)
    {
        var index = _tabs.FindIndex(t => t.Kind == PageKind.Web && t.Url == url);
        if (index < 0) return false;
        SelectTab(index);
        return true;
    }

    private void TogglePin(BrowserTab tab)
    {
        var index = _tabs.IndexOf(tab);
        if (index >= 0) _tabStrip.SetPinned(index, !tab.Item.Pinned);
    }

    private void ToggleMute(BrowserTab tab)
    {
        try
        {
            if (tab.Core == null) return;
            tab.Core.IsMuted = !tab.Core.IsMuted;
            tab.Item.Muted = tab.Core.IsMuted;
            _tabStrip.Invalidate();
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex, "wyciszanie karty");
        }
    }

    private void CloseTab(BrowserTab tab)
    {
        var index = _tabs.IndexOf(tab);
        if (index < 0) return;

        if (_tabs.Count == 1)
        {
            Close();
            return;
        }

        if (tab.Kind == PageKind.Web && IsWeb(tab.Url)) _closedUrls.Push((tab.Url, index, tab.Item.Pinned));

        var wasCurrent = tab == _current;
        tab.Closed = true;
        _tabs.RemoveAt(index);
        _tabStrip.RemoveAt(index);
        _content.Controls.Remove(tab.View);
        // ikonę karty zwalnia pasek kart po zakończeniu animacji zamykania (patrz TabStrip.ReleaseIcon)

        // usuwanie kontrolki poza obsługą jej własnych zdarzeń
        BeginInvoke(new Action(() =>
        {
            try { tab.View.Dispose(); } catch { }
        }));

        if (wasCurrent)
        {
            _current = null;
            SelectTab(Math.Min(index, _tabs.Count - 1));
        }
        else
        {
            _tabStrip.SelectedIndex = _current != null ? _tabs.IndexOf(_current) : -1;
        }
    }

    private void CloseOthers(BrowserTab keep)
    {
        foreach (var tab in _tabs.Where(t => t != keep && !t.Item.Pinned).ToList()) CloseTab(tab);
    }

    private void CloseRight(BrowserTab from)
    {
        var index = _tabs.IndexOf(from);
        foreach (var tab in _tabs.Skip(index + 1).Where(t => !t.Item.Pinned).ToList()) CloseTab(tab);
    }

    /// <summary>Przywraca ostatnio zamkniętą kartę na jej dawne miejsce.</summary>
    private void ReopenClosed()
    {
        if (_closedUrls.Count == 0)
        {
            _toast.ShowToast("Nie ma zamkniętych kart do przywrócenia.");
            return;
        }
        var (url, place, pinned) = _closedUrls.Pop();
        var tab = AddTab(url, false);
        var from = _tabs.IndexOf(tab);
        if (pinned) from = _tabStrip.SetPinned(from, true);
        var first = pinned ? 0 : _tabs.Count(t => t.Item.Pinned);
        var last = pinned ? _tabs.Count(t => t.Item.Pinned) - 1 : _tabs.Count - 1;
        _tabStrip.MoveTab(from, Math.Clamp(place, first, last));
    }

    /// <summary>Ctrl+1…8 wybiera kartę po kolei, Ctrl+9 zawsze ostatnią.</summary>
    private void SelectByNumber(int number) => SelectTab(number == 9 ? _tabs.Count - 1 : Math.Min(number - 1, _tabs.Count - 1));

    /// <summary>Przesuwa bieżącą kartę o jedno miejsce (w obrębie przypiętych albo zwykłych).</summary>
    private void ShiftTab(int step)
    {
        if (_current == null) return;
        var from = _tabs.IndexOf(_current);
        var to = from + step;
        if (to < 0 || to >= _tabs.Count || _tabs[to].Item.Pinned != _current.Item.Pinned) return;
        _tabStrip.MoveTab(from, to);
    }

    private void CycleTab(int step)
    {
        if (_tabs.Count < 2 || _current == null) return;
        var next = (_tabs.IndexOf(_current) + step + _tabs.Count) % _tabs.Count;
        SelectTab(next);
    }

    private void ShowTabMenu(int index, Point screen)
    {
        if (index < 0 || index >= _tabs.Count) return;
        var tab = _tabs[index];
        var menu = NewMenu();
        var web = tab.Kind == PageKind.Web && IsWeb(tab.Url);
        menu.Items.Add(MenuEntry("Nowa karta", () => AddTab(null, false), "Ctrl+T", IconKind.Plus));
        menu.Items.Add(MenuEntry("Odśwież", () => ReloadTab(tab), tab == _current ? "F5" : null, IconKind.Reload));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(MenuEntry(tab.Item.Pinned ? "Odepnij kartę" : "Przypnij kartę", () => TogglePin(tab), null, IconKind.Pin));
        var duplicate = MenuEntry("Powiel kartę", () => AddTab(tab.Url, true), null, IconKind.Copy);
        duplicate.Enabled = web;
        menu.Items.Add(duplicate);
        var mute = MenuEntry(tab.Item.Muted ? "Włącz dźwięk" : "Wycisz kartę", () => ToggleMute(tab), null, tab.Item.Muted ? IconKind.Sound : IconKind.Muted);
        mute.Enabled = tab.Core != null && web;
        menu.Items.Add(mute);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(MenuEntry("Zamknij kartę", () => CloseTab(tab), "Ctrl+W", IconKind.Close));
        var others = MenuEntry("Zamknij pozostałe", () => CloseOthers(tab));
        others.Enabled = _tabs.Any(t => t != tab && !t.Item.Pinned);
        menu.Items.Add(others);
        var right = MenuEntry("Zamknij karty po prawej", () => CloseRight(tab));
        right.Enabled = _tabs.Skip(index + 1).Any(t => !t.Item.Pinned);
        menu.Items.Add(right);
        var reopen = MenuEntry("Przywróć zamkniętą kartę", ReopenClosed, "Ctrl+Shift+T", IconKind.History);
        reopen.Enabled = _closedUrls.Count > 0;
        menu.Items.Add(reopen);
        menu.Show(screen);
    }

    /// <summary>Lista wszystkich otwartych kart (strzałka na pasku kart albo Ctrl+Shift+A).</summary>
    private void ShowTabList(Point anchor)
    {
        if (MenuGuard.ClosedJustNow("tabs")) return;
        MenuGuard.CloseAll();
        MainMenuPanel.CloseCurrent();
        var entries = new List<MainMenuPanel.Entry>
        {
            MainMenuPanel.Title("Otwarte karty", Fmt.Count(_tabs.Count, "karta", "karty", "kart"), IconKind.Tabs),
        };
        foreach (var tab in _tabs)
        {
            var target = tab;
            var entry = MainMenuPanel.Item(tab.Item.Title, tab.Kind == PageKind.Web ? IconKind.Globe : IconKind.Wind,
                () => SelectTab(_tabs.IndexOf(target)), isChecked: tab == _current);
            entry.Picture = tab == _current || tab.Kind != PageKind.Web ? null : IconCache.Get(tab.Url);
            entry.Hint = tab.Item.Pinned ? "przypięta" : tab.Item.Muted ? "wyciszona" : tab.Item.Audible ? "gra" : "";
            entries.Add(entry);
        }
        new MainMenuPanel(_theme, entries, ShortcutFor).ShowBelow(this, anchor, "tabs");
    }

    // ======================================================================
    //  WebView2: tworzenie i konfiguracja karty
    // ======================================================================

    private async Task<bool> InitTabAsync(BrowserTab tab)
    {
        try
        {
            _envTask ??= CoreWebView2Environment.CreateAsync(null, Profiles.WebViewDir);
            var env = await _envTask;
            if (tab.Closed) return false;
            if (_private)
            {
                var options = env.CreateCoreWebView2ControllerOptions();
                options.IsInPrivateModeEnabled = true;
                await tab.View.EnsureCoreWebView2Async(env, options);
            }
            else
            {
                await tab.View.EnsureCoreWebView2Async(env);
            }
        }
        catch (WebView2RuntimeNotFoundException)
        {
            _envTask = null;
            ShowRuntimeMissing();
            return false;
        }
        catch (Exception ex)
        {
            _envTask = null;
            if (!tab.Closed)
            {
                ErrorLog.Report(ex, "uruchomienie silnika przeglądarki");
                _toast.ShowToast("Nie udało się uruchomić silnika przeglądarki. Szczegóły są w dzienniku.", "Otwórz dziennik", OpenLogFolder);
            }
            return false;
        }

        if (tab.Closed || tab.Core == null) return false;
        SetViewBackground(tab);
        ConfigureTab(tab, tab.Core);
        if (!_private)
            await (_cookiePolicy ??= ApplyCookiePolicyAsync(tab.Core));   // zanim załaduje się pierwsza strona
        if (tab.Closed || tab.Core == null) return false;
        if (!tab.Revealed) _ = RevealLaterAsync(tab);

        if (!tab.IsPopup)
        {
            if (tab.IsSettings) ShowSettingsPage(tab);
            else if (tab.IsWelcome) ShowWelcomePage(tab);
            else if (tab.PendingUrl != null) NavigateTab(tab, tab.PendingUrl);
            else ShowStartPage(tab);
        }

        tab.Ready = true;
        SetMemoryLevel(tab, tab == _current);
        if (tab == _current && tab.IsStart) FocusAddress();
        return true;
    }

    /// <summary>
    /// Ciasteczka i dane stron leżą w folderze profilu i WebView2 sam zapisuje je między uruchomieniami.
    /// Jeśli wyłączono „Pamiętaj logowania”, znikają przy zamknięciu programu, a dla pewności także tutaj, na starcie
    /// (np. gdy poprzednio zabrakło prądu). Przy „poprzednich kartach” wracają też ciasteczka sesyjne (SessionVault).
    /// </summary>
    private async Task ApplyCookiePolicyAsync(CoreWebView2 core)
    {
        SiteData.ApplyTracking(core, _settings.Tracking);
        if (_settings.KeepCookies)
        {
            if (_settings.StartupMode == "continue") SessionVault.Restore(core);
            return;
        }
        SessionVault.Forget();
        try
        {
            await core.Profile.ClearBrowsingDataAsync(SiteData.AllSiteData);
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex, "czyszczenie ciasteczek przy starcie");
        }
    }

    /// <summary>Dowolny działający widok silnika (dane witryn są wspólne dla całego profilu).</summary>
    private CoreWebView2? AnyCore() => _tabs.Select(t => t.Core).FirstOrDefault(c => c != null);

    /// <summary>Wysyła stronie Ustawień listę witryn z ciasteczkami i zgodami.</summary>
    private async Task SendSitesAsync()
    {
        try
        {
            var core = AnyCore();
            if (core == null) return;
            var sites = await SiteData.ListAsync(core);
            var json = "{\"t\":\"sites\",\"list\":" + JsonSerializer.Serialize(sites.Select(s => new
            {
                s = s.Site,
                c = s.Cookies,
                i = IconCache.PageUrl("https://" + s.Site),
                p = s.Permissions.Select(p => new { n = p.Name, a = p.Allowed, o = p.Origin, k = (int)p.Kind }),
            })) + "}";
            foreach (var tab in _tabs.Where(t => t.IsSettings && t.Core != null && !t.Closed)) tab.Core!.PostWebMessageAsJson(json);
        }
        catch (Exception ex)
        {
            ErrorLog.Report(ex, "lista danych witryn");
        }
    }

    private async Task ClearSiteAsync(string site, bool reload)
    {
        try
        {
            var core = AnyCore();
            if (core == null) return;
            await SiteData.ClearSiteAsync(core, site);
            _toast.ShowToast("Usunięto ciasteczka i dane witryny " + site + ".");
            if (reload) Current?.Core?.Reload();
        }
        catch (Exception ex)
        {
            ErrorLog.Report(ex, "usuwanie danych witryny");
        }
    }

    /// <summary>Panel pod kłódką: połączenie, ciasteczka tej strony i jej zgody.</summary>
    private async Task ShowSitePanelAsync()
    {
        var tab = Current;
        if (tab?.Core == null || tab.Kind != PageKind.Web || MenuGuard.ClosedJustNow("site")) return;
        MenuGuard.CloseAll();
        MainMenuPanel.CloseCurrent();
        _omni.Close();
        try
        {
            var url = tab.Url;
            var secure = url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            var info = await SiteData.OneAsync(tab.Core, url);
            if (tab != _current || tab.Closed) return;

            var entries = new List<MainMenuPanel.Entry>
            {
                MainMenuPanel.Title(info.Site, secure ? "Połączenie jest szyfrowane (HTTPS)" : "Połączenie nie jest szyfrowane",
                    secure ? IconKind.Lock : IconKind.Warning),
                MainMenuPanel.Line(),
                MainMenuPanel.Note(info.Cookies == 0 ? "Ta strona nie zapisała ciasteczek" : "Ciasteczka tej strony", IconKind.Cookie,
                    info.Cookies == 0 ? "" : info.Cookies.ToString()),
            };
            foreach (var p in info.Permissions)
            {
                var permission = p;
                entries.Add(MainMenuPanel.Item(p.Name + (p.Allowed ? ": dozwolone" : ": zablokowane"), IconKind.Key, async () =>
                {
                    try
                    {
                        if (tab.Core == null) return;
                        await SiteData.ResetPermissionAsync(tab.Core, permission.Origin, permission.Kind);
                        _toast.ShowToast(permission.Name + ": strona zapyta ponownie.");
                    }
                    catch (Exception ex) { ErrorLog.Report(ex, "zapominanie zgody"); }
                }, "zapomnij"));
            }
            entries.Add(MainMenuPanel.Note("Zablokowane reklamy na tej karcie", IconKind.Shield, tab.Blocked.ToString()));
            entries.Add(MainMenuPanel.Line());
            var clear = MainMenuPanel.Item("Usuń dane tej witryny", IconKind.Broom, () =>
            {
                if (ConfirmDialog.Ask(this, _theme, "Dane witryny",
                        "Usunąć ciasteczka i dane witryny " + info.Site + "? Jeśli masz tam konto, trzeba będzie zalogować się ponownie.", "Usuń dane", true))
                    _ = ClearSiteAsync(info.Site, true);
            });
            clear.Danger = true;
            entries.Add(clear);
            entries.Add(MainMenuPanel.Item("Wszystkie witryny…", IconKind.Gear, () => OpenSettings("ciasteczka")));

            var button = _toolbar.Address.SiteButton;
            new MainMenuPanel(_theme, entries, ShortcutFor)
                .ShowBelow(this, button.PointToScreen(new Point(0, button.Height + (int)(6 * DeviceDpi / 96f))), "site", alignLeft: true);
        }
        catch (Exception ex)
        {
            ErrorLog.Report(ex, "informacje o stronie");
        }
    }

    private void ShowRuntimeMissing()
    {
        if (_runtimeWarningShown) return;
        _runtimeWarningShown = true;

        if (ConfirmDialog.Ask(this, _theme, "Brakuje składnika Windows",
                "Do działania Breezy Browser potrzebny jest bezpłatny składnik Microsoft Edge WebView2 Runtime. Otworzyć stronę pobierania?",
                "Otwórz stronę"))
        {
            try
            {
                Process.Start(new ProcessStartInfo("https://go.microsoft.com/fwlink/p/?LinkId=2124703")
                { UseShellExecute = true });
            }
            catch
            {
                // brak domyślnej przeglądarki – trudno
            }
        }
    }

    /// <summary>
    /// Tło widoku: strony własne i jeszcze niezaładowane dostają kolor motywu (bez białego błysku),
    /// zwykłe strony internetowe – biel, żeby strona bez własnego tła nie zrobiła się turkusowa.
    /// </summary>
    private void SetViewBackground(BrowserTab tab)
    {
        try
        {
            var back = tab.WebPainted ? Color.White : _theme.Behind;
            tab.View.BackColor = back;
            tab.View.DefaultBackgroundColor = back;
        }
        catch
        {
            // starszy runtime: tło zostaje domyślne
        }
    }

    private void Reveal(BrowserTab tab)
    {
        if (tab.Revealed || tab.Closed) return;
        tab.Revealed = true;
        if (tab == _current) UpdateOverlay();
    }

    /// <summary>Gdyby strona własna nie zgłosiła końca ładowania, po chwili i tak ją pokazujemy.</summary>
    private async Task RevealLaterAsync(BrowserTab tab)
    {
        await Task.Delay(2500);
        if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(() => Reveal(tab)));
    }

    private void ConfigureTab(BrowserTab tab, CoreWebView2 core)
    {
        var s = core.Settings;
        s.IsStatusBarEnabled = true;
        s.AreDefaultContextMenusEnabled = true;
        s.AreDevToolsEnabled = true;
        s.IsZoomControlEnabled = true;
        s.IsPinchZoomEnabled = true;
        s.IsSwipeNavigationEnabled = true;
        s.IsBuiltInErrorPageEnabled = true;
        s.IsPasswordAutosaveEnabled = true;   // wbudowany menedżer haseł Chromium
        s.IsGeneralAutofillEnabled = true;    // autouzupełnianie formularzy

        // ikony stron dla kafelków: strona startowa widzi tylko folder Icons
        try
        {
            Directory.CreateDirectory(IconCache.Dir);
            core.SetVirtualHostNameToFolderMapping(IconCache.Host, IconCache.Dir, CoreWebView2HostResourceAccessKind.DenyCors);
        }
        catch
        {
            // bez tego kafelki pokażą litery
        }

        // własne zdjęcie tapety: tylko folder Wallpaper jest widoczny dla strony startowej
        try
        {
            Directory.CreateDirectory(Profiles.WallpaperDir);
            core.SetVirtualHostNameToFolderMapping(StartPage.WallpaperHost, Profiles.WallpaperDir,
                CoreWebView2HostResourceAccessKind.DenyCors);
        }
        catch
        {
            // bez tego tylko własne zdjęcie się nie pokaże
        }

        core.NavigationStarting += (_, e) =>
        {
            // Rodzaj strony ustala program (nie adres): własną stronę ładujemy przez NavigateToString i wtedy
            // ustawiamy PendingKind. Każda inna nawigacja oznacza zwykłą stronę internetową.
            var again = IsReturn(e);
            var inside = (e.Uri ?? "").StartsWith("data:text/html", StringComparison.OrdinalIgnoreCase) || e.Uri == "about:blank";
            tab.Kind = tab.PendingKind ?? (again && inside ? tab.InternalKind : PageKind.Web);   // „Wstecz” do nowej karty
            tab.PendingKind = null;
            if (tab.Kind != PageKind.Web) tab.InternalKind = tab.Kind;
            tab.ErrorPage = false;
            tab.Stage = 0.12f;
            tab.NavTarget = e.Uri ?? "";
            if (tab.Kind != PageKind.Web && tab.WebPainted)
            {
                tab.WebPainted = false;
                SetViewBackground(tab);
            }
            tab.Item.UseAppIcon = tab.Kind != PageKind.Web;
            if (tab.Kind != PageKind.Web) SetTabIcon(tab, null);
            tab.Item.Loading = true;
            tab.Blocked = 0;
            if (tab.Kind == PageKind.Web) tab.Item.Address = tab.NavTarget;
            _tabStrip.Touch();
            if (tab == _current)
            {
                UpdateBars();
                UpdateUi();
                UpdateProgress(tab);
            }
        };

        core.ContentLoading += (_, e) =>
        {
            tab.ErrorPage = e.IsErrorPage;
            if (!e.IsErrorPage) SetProblem(tab, null);
            tab.Stage = 0.55f;
            if (tab == _current) UpdateProgress(tab);
            if (tab.Kind != PageKind.Web || tab.WebPainted) return;
            tab.WebPainted = true;
            SetViewBackground(tab);
        };

        core.DOMContentLoaded += (_, _) =>
        {
            tab.Stage = 0.82f;
            if (tab == _current) UpdateProgress(tab);
        };

        core.NavigationCompleted += (_, e) =>
        {
            SetProblem(tab, tab.ErrorPage && !e.IsSuccess ? PageProblem.From(e.WebErrorStatus, tab.NavTarget) : null);
            Reveal(tab);
            tab.Item.Loading = false;
            _tabStrip.Touch();
            var source = core.Source ?? "";
            tab.Url = source;
            if (!_private && e.IsSuccess && IsWeb(source)) _history.Visit(source, core.DocumentTitle);
            tab.Item.Address = source;
            if (tab == _current)
            {
                UpdateUi();
                UpdateProgress(tab);
            }
            if (tab.IsStart) PushStartState(tab);
            else if (tab.IsSettings || tab.IsWelcome) SyncSettingsTabs();
        };

        core.ProcessFailed += (_, e) => BeginInvoke(new Action(() => OnProcessFailed(tab, e.ProcessFailedKind)));

        // głośnik na karcie: pokazuje, która strona gra, i pozwala ją wyciszyć
        try
        {
            core.IsDocumentPlayingAudioChanged += (_, _) =>
            {
                tab.Item.Audible = core.IsDocumentPlayingAudio;
                _tabStrip.Invalidate();
            };
            core.IsMutedChanged += (_, _) =>
            {
                tab.Item.Muted = core.IsMuted;
                _tabStrip.Invalidate();
            };
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex, "dźwięk karty");   // starszy silnik bez tej funkcji
        }

        core.SourceChanged += (_, _) =>
        {
            tab.Url = core.Source ?? "";
            if (tab == _current)
            {
                UpdateAddress(false);
                UpdateStar();
            }
        };

        core.HistoryChanged += (_, _) =>
        {
            if (tab == _current) UpdateNavButtons();
        };

        core.DocumentTitleChanged += (_, _) =>
        {
            tab.Title = core.DocumentTitle ?? "";
            if (!_private && tab.Kind == PageKind.Web && IsWeb(tab.Url)) _history.UpdateTitle(tab.Url, tab.Title);
            UpdateTabItem(tab);
            if (tab == _current) UpdateTitle();
        };

        core.FaviconChanged += (_, _) => _ = LoadFaviconAsync(tab);

        // Nowe okna (linki target=_blank, okna logowania) otwieramy jako karty. Używamy
        // nowego CoreWebView2 zamiast samego adresu, żeby działały okna powiązane (window.opener).
        core.NewWindowRequested += async (_, e) =>
        {
            var deferral = e.GetDeferral();
            try
            {
                var popup = AddTab(null, true, popup: true);
                if (popup.InitTask != null && await popup.InitTask && popup.Core != null)
                {
                    e.NewWindow = popup.Core;
                    e.Handled = true;
                }
                else
                {
                    e.Handled = true;
                    if (!popup.Closed) CloseTab(popup);
                }
            }
            catch
            {
                e.Handled = true;
            }
            finally
            {
                deferral.Complete();
            }
        };

        core.WindowCloseRequested += (_, _) =>
        {
            BeginInvoke(new Action(() =>
            {
                if (!tab.Closed) CloseTab(tab);
            }));
        };

        core.WebMessageReceived += (_, e) =>
        {
            string? msg;
            try { msg = e.TryGetWebMessageAsString(); } catch { return; }
            if (msg == null) return;

            if (msg == "priv:" + KeyToken)
            {
                BeginInvoke(new Action(OpenPrivateWindow));
            }
            else if (msg.StartsWith("key:", StringComparison.Ordinal))
            {
                // "key:<klucz>:<skrót>" – bez poprawnego klucza wiadomość pochodzi od strony, a nie od klawiatury
                var known = "key:" + KeyToken + ":";
                if (msg.StartsWith(known, StringComparison.Ordinal))
                {
                    var combo = msg[known.Length..];
                    BeginInvoke(new Action(() => HandleShortcut(combo)));
                }
            }
            else if (msg.StartsWith("go:", StringComparison.Ordinal))
            {
                // "go:<token>:<tekst>" – token ma tylko nasza strona startowa (zwykła strona internetowa go nie zna)
                var rest = msg[3..];
                var colon = rest.IndexOf(':');
                if (colon > 0 && rest[..colon] == PageToken.Value && !tab.Closed)
                    NavigateTo(rest[(colon + 1)..], tab);
            }
            else if (msg.StartsWith("tile:", StringComparison.Ordinal))
            {
                HandleTileMessage(tab, msg);
            }
            else if (msg.StartsWith("eng:", StringComparison.Ordinal))
            {
                // "eng:<token>:<nazwa wyszukiwarki>" – wybór wyszukiwarki z pola na stronie startowej
                var parts = msg.Split(':', 3);
                if (parts.Length == 3 && parts[1] == PageToken.Value && tab.IsStart && !tab.Closed)
                {
                    var engine = parts[2];
                    BeginInvoke(new Action(() => ApplySearchEngine(engine)));
                }
            }
            else if (msg.StartsWith("{", StringComparison.Ordinal))
            {
                HandlePageMessage(tab, msg);
            }
        };

        core.ContextMenuRequested += (_, e) => OnPageContextMenu(e);

        core.ContainsFullScreenElementChanged += (_, _) =>
        {
            if (tab == _current) SetFullscreen(core.ContainsFullScreenElement);
        };

        _downloads.Attach(core);

        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += (_, e) =>
        {
            if (!_settings.BlockAds) return;
            // Dokument z adresu, do którego świadomie weszliśmy, nie jest blokowany; ramki reklamowe (iframe) tak.
            var isMainFrameDocument = e.ResourceContext == CoreWebView2WebResourceContext.Document &&
                string.Equals(e.Request.Uri, tab.NavTarget, StringComparison.OrdinalIgnoreCase);
            if (!_adBlock.ShouldBlock(e.Request.Uri, e.ResourceContext, isMainFrameDocument)) return;
            e.Response = core.Environment.CreateWebResourceResponse(null!, 403, "Blocked", "");
            tab.Blocked++;
        };

        _ = core.AddScriptToExecuteOnDocumentCreatedAsync(KeyScript);
    }

    /// <summary>„Wstecz”, „Dalej” albo odświeżenie (a nie wejście pod nowy adres).</summary>
    private static bool IsReturn(CoreWebView2NavigationStartingEventArgs e)
    {
        try { return e.NavigationKind != CoreWebView2NavigationKind.NewDocument; }
        catch { return false; }   // starszy silnik bez tej informacji
    }

    private void UpdateProgress(BrowserTab tab)
    {
        if (tab.Kind == PageKind.Web) _toolbar.Address.SetProgress(tab.Item.Loading, tab.Stage);
        else _toolbar.Address.ResetProgress(false, 0f);
    }

    /// <summary>Awaria strony nie zamyka programu: karta pokazuje, co się stało, i przycisk „Spróbuj ponownie”.</summary>
    private void OnProcessFailed(BrowserTab tab, CoreWebView2ProcessFailedKind kind)
    {
        if (tab.Closed || IsDisposed) return;
        ErrorLog.Write(new InvalidOperationException("ProcessFailed: " + kind), "proces silnika");
        switch (kind)
        {
            case CoreWebView2ProcessFailedKind.RenderProcessExited:
                tab.Item.Loading = false;
                tab.Item.Audible = false;
                SetProblem(tab, PageProblem.Crashed);
                break;
            case CoreWebView2ProcessFailedKind.BrowserProcessExited:
                foreach (var t in _tabs)
                {
                    t.Item.Loading = false;
                    SetProblem(t, PageProblem.EngineDown);
                }
                break;
            case CoreWebView2ProcessFailedKind.RenderProcessUnresponsive when tab == _current:
                _toast.ShowToast("Strona nie odpowiada.", "Odśwież", () => tab.Core?.Reload());
                break;
        }
        _tabStrip.Touch();
        if (tab == _current) UpdateUi();
    }

    private async Task LoadFaviconAsync(BrowserTab tab)
    {
        try
        {
            var core = tab.Core;
            if (core == null || tab.Closed) return;

            if (string.IsNullOrEmpty(core.FaviconUri))
            {
                SetTabIcon(tab, null);
                return;
            }

            using var stream = await core.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png);
            if (stream == null || tab.Closed) return;

            using var raw = Image.FromStream(stream);
            if (raw.Width < 1 || raw.Height < 1) return;
            var bmp = new Bitmap(32, 32);
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(raw, 0, 0, 32, 32);
            }
            if (!_private && tab.Kind == PageKind.Web) IconCache.Save(core.Source, bmp);
            SetTabIcon(tab, bmp);
        }
        catch (Exception ex)
        {
            // brak ikony strony to nie błąd; zapisujemy tylko do dziennika (bez komunikatu)
            ErrorLog.Paint(ex, "ikona strony");
        }
    }

    private void SetTabIcon(BrowserTab tab, Image? icon)
    {
        if (tab.Closed)
        {
            icon?.Dispose();
            return;
        }
        var old = tab.Item.Icon;
        tab.Item.Icon = icon;
        old?.Dispose();
        _tabStrip.Invalidate();
    }

    private void UpdateTabItem(BrowserTab tab)
    {
        tab.Item.Title = tab.Kind switch
        {
            PageKind.Settings => "Ustawienia",
            PageKind.Welcome => "Witaj",
            PageKind.Start => "Nowa karta",
            _ => !string.IsNullOrWhiteSpace(tab.Title) ? tab.Title : string.IsNullOrEmpty(tab.Url) ? "Nowa karta" : tab.Url,
        };
        tab.Item.UseAppIcon = tab.Kind != PageKind.Web;
        if (tab.Url.Length > 0 && tab.Kind == PageKind.Web) tab.Item.Address = tab.Url;
        _tabStrip.Invalidate();
    }

    // ======================================================================
    //  Nawigacja
    // ======================================================================

    private static bool IsWeb(string? url) =>
        url != null &&
        (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
         url.StartsWith("https://", StringComparison.OrdinalIgnoreCase));

    // Adres czy wyszukiwanie – decyduje SearchService (ten sam kod dla paska adresu i strony startowej).
    private string ResolveInput(string raw) => SearchService.Resolve(raw, _settings);

    private void NavigateTo(string input, BrowserTab? tab = null)
    {
        tab ??= Current;
        if (tab == null || string.IsNullOrWhiteSpace(input)) return;
        NavigateTab(tab, ResolveInput(input));
    }

    private void NavigateTab(BrowserTab tab, string url)
    {
        var core = tab.Core;
        if (core == null)
        {
            tab.PendingUrl = url;
            return;
        }

        try
        {
            core.Navigate(url);
        }
        catch (ArgumentException)
        {
            core.Navigate(_settings.BuildSearchUrl(url));
        }
    }

    private void ShowStartPage(BrowserTab tab)
    {
        if (tab.Core == null) return;
        tab.Kind = PageKind.Start;
        tab.PendingKind = PageKind.Start;
        tab.Title = "";
        tab.Core.NavigateToString(StartPage.Build(_settings, _tiles, _bookmarks, _history, _theme, _private));
        UpdateTabItem(tab);
        if (tab == _current) UpdateUi();
    }

    private void ShowSettingsPage(BrowserTab tab)
    {
        if (tab.Core == null) return;
        tab.Kind = PageKind.Settings;
        tab.PendingKind = PageKind.Settings;
        tab.Title = "Ustawienia";
        tab.Core.NavigateToString(SettingsPage.Build(_settings, _theme, _update));
        UpdateTabItem(tab);
        if (tab == _current) UpdateUi();
    }

    private void ShowWelcomePage(BrowserTab tab)
    {
        if (tab.Core == null) return;
        tab.Kind = PageKind.Welcome;
        tab.PendingKind = PageKind.Welcome;
        tab.Title = "";
        tab.Core.NavigateToString(WelcomePage.Build(_settings, _theme));
        UpdateTabItem(tab);
        if (tab == _current) UpdateUi();
    }

    /// <summary>Koniec konfiguracji (albo „Pomiń”): zapamiętujemy to i ta sama karta staje się nową kartą.</summary>
    private void FinishWelcome(BrowserTab tab)
    {
        _settings.WelcomeDone = true;
        _settings.Save();
        ShowStartPage(tab);
        UpdateBars();
        SyncSettingsTabs();
        if (tab == _current) FocusAddress();
    }

    /// <summary>Zmiana wyszukiwarki (ze strony startowej): zapisuje i odświeża Ustawienia oraz strony startowe.</summary>
    private void ApplySearchEngine(string engine)
    {
        if (!AppSettings.Engines.ContainsKey(engine)) return;
        _settings.SearchEngine = engine;
        _settings.Save();
        SyncSettingsTabs();
        RefreshStartPages();
    }

    /// <summary>Dosyła otwartym nowym kartom świeży stan. Karta się nie przeładowuje, więc wpisany tekst zostaje.</summary>
    private void RefreshStartPages()
    {
        foreach (var tab in _tabs.Where(t => t.IsStart && !t.Closed)) PushStartState(tab);
    }

    private void PushStartState(BrowserTab tab)
    {
        if (tab.Core == null || !tab.IsStart) return;
        try
        {
            tab.Core.PostWebMessageAsJson("{\"t\":\"state\",\"s\":" +
                StartPage.StateJson(_settings, _tiles, _bookmarks, _history, _theme, _private) + "}");
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex, "odświeżanie nowej karty");
        }
    }

    private void GoHome()
    {
        var tab = Current;
        if (tab == null) return;

        var home = _settings.HomePage;
        if (string.IsNullOrWhiteSpace(home) || home == AppSettings.StartPageToken) ShowStartPage(tab);
        else NavigateTab(tab, home);
    }

    private void TranslatePage()
    {
        var tab = Current;
        if (tab == null || !IsWeb(tab.Url))
        {
            _toast.ShowToast("Tłumaczenie działa na stronach internetowych (http/https).");
            return;
        }

        var lang = Uri.EscapeDataString(_settings.TranslateTo);
        NavigateTab(tab, $"https://translate.google.com/translate?sl=auto&tl={lang}&hl={lang}&u={Uri.EscapeDataString(tab.Url)}");
    }

    private void OpenFile()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Otwórz plik w przeglądarce",
            Filter = "PDF i strony|*.pdf;*.html;*.htm;*.txt|Wszystkie pliki|*.*",
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        var url = new Uri(dialog.FileName).AbsoluteUri;
        if (Current != null && Current.IsStart) NavigateTab(Current, url);
        else AddTab(url, true);
    }

    // ======================================================================
    //  Odświeżanie interfejsu
    // ======================================================================

    private void UpdateUi()
    {
        if (Current == null) return;
        UpdateNavButtons();
        _toolbar.Reload.Icon = Current.Item.Loading ? IconKind.Stop : IconKind.Reload;
        UpdateAddress(false);
        UpdateStar();
        UpdateShield();
        UpdateTitle();
    }

    private void UpdateNavButtons()
    {
        var core = Current?.Core;
        _toolbar.Back.Enabled = core?.CanGoBack ?? false;
        _toolbar.Forward.Enabled = core?.CanGoForward ?? false;
    }

    private void UpdateAddress(bool force)
    {
        var tab = Current;
        if (tab == null) return;

        var box = _toolbar.Address.Box;
        if (force || !box.Focused)
        {
            var url = tab.Url;
            _toolbar.Address.SetText(tab.Kind == PageKind.Settings ? "breezy://ustawienia"
                : tab.Kind != PageKind.Web || string.IsNullOrEmpty(url) || url == "about:blank" ||
                  url.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ? "" : url);
        }
        _toolbar.Address.Mode = tab.Kind != PageKind.Web ? AddressMode.Search :
            tab.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? AddressMode.Secure :
            tab.Url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? AddressMode.Insecure :
            AddressMode.Search;
    }

    private void UpdateStar()
    {
        var url = Current?.Kind == PageKind.Web ? Current.Url : "";
        var marked = IsWeb(url) && _bookmarks.Contains(url);
        _toolbar.Address.Star.Filled = marked;
        _toolbar.Address.Star.Accent = marked;
        _toolbar.Address.Star.Enabled = IsWeb(url);
    }

    private void UpdateShield()
    {
        var on = _settings.BlockAds;
        var count = Current?.Blocked ?? 0;
        _toolbar.Shield.Filled = on;
        _toolbar.Shield.Accent = on;
        _toolbar.Shield.Badge = on && count > 0 ? (count > 99 ? "99+" : count.ToString()) : "";

        var tip = on
            ? $"Blokowanie reklam: włączone (na tej karcie zablokowano {count})\nKliknij, aby wyłączyć"
            : "Blokowanie reklam: wyłączone\nKliknij, aby włączyć";
        if (tip != _lastShieldTip)
        {
            _lastShieldTip = tip;
            _tips.SetToolTip(_toolbar.Shield, tip);
        }
    }

    private void UpdateDownloadsBadge()
    {
        var active = _downloads.ActiveCount;
        _toolbar.Downloads.Badge = active > 0 ? active.ToString() : "";
    }

    private void UpdateProfileButton()
    {
        var name = Profiles.Current;
        _toolbar.Profile.Letter = name.Length > 0 ? name[..1].ToUpperInvariant() : "?";
        _toolbar.Profile.LetterColor = Gfx.ColorFor(name);
    }

    private void UpdateTitle()
    {
        var title = Current?.Item.Title;
        var name = _private ? AppInfo.Name + " (okno prywatne)" : AppInfo.Name;
        Text = string.IsNullOrWhiteSpace(title) ? name : $"{title} – {name}";
    }

    private void OnSecondTick()
    {
        UpdateShield();

        _tickCount++;
        if (_tickCount % 10 == 0) _history.Flush();
        if (_tickCount % 30 == 0 && !_private)
        {
            // na wypadek awarii prądu: karty i sesja z ostatnich 30 sekund są już na dysku
            SaveSession();
            if (_settings.KeepCookies && _settings.StartupMode == "continue" && AnyCore() is { } core) _ = SessionVault.SaveAsync(core);
        }
    }

    // ======================================================================
    //  Zakładki, blokowanie reklam, historia, pobieranie
    // ======================================================================

    private void ToggleBookmark()
    {
        var tab = Current;
        if (tab == null || tab.Kind != PageKind.Web || !IsWeb(tab.Url)) return;

        if (_bookmarks.Contains(tab.Url))
        {
            _bookmarks.Remove(tab.Url);
        }
        else
        {
            var title = string.IsNullOrWhiteSpace(tab.Title) ? new Uri(tab.Url).Host : tab.Title;
            _bookmarks.Add(title, tab.Url);
            _ = IconCache.EnsureAsync(tab.Url);
        }
        UpdateStar();
    }

    private void ToggleAdBlock()
    {
        _settings.BlockAds = !_settings.BlockAds;
        _settings.Save();
        UpdateShield();
        SyncSettingsTabs();
        RefreshStartPages();
        if (Current?.Kind == PageKind.Web) Current.Core?.Reload();
    }

    private void ShowHistory()
    {
        using var form = new HistoryForm(_history, _theme, url => AddTab(url, true));
        form.ShowDialog(this);
    }

    private void ShowDownloads(bool fromNewDownload)
    {
        if (_downloadsForm != null && !_downloadsForm.IsDisposed)
        {
            _downloadsForm.Show();
            _downloadsForm.Activate();
            return;
        }

        var form = new DownloadsForm(_downloads, _theme);
        form.Location = new Point(Math.Max(Left, Right - (int)(form.Width * DeviceDpi / 96f) - 24), Top + (int)(100 * DeviceDpi / 96f));
        form.FormClosed += (_, _) => _downloadsForm = null;
        _downloadsForm = form;
        form.Show(this);
    }

    private async Task ClearDataAsync(ClearOptions options)
    {
        if (options.History)
        {
            if (options.Since is { } from) _history.ClearSince(from);
            else _history.Clear();
            RefreshStartPages();   // znika też lista najczęściej odwiedzanych
        }
        if (options.Downloads) _downloads.ClearFinished();

        var kinds = default(CoreWebView2BrowsingDataKinds);
        if (options.Cookies)
        {
            kinds |= SiteData.AllSiteData;
            SessionVault.Forget();
        }
        if (options.Cache) kinds |= CoreWebView2BrowsingDataKinds.DiskCache;
        if (options.Passwords)
            kinds |= CoreWebView2BrowsingDataKinds.PasswordAutosave | CoreWebView2BrowsingDataKinds.GeneralAutofill;

        var core = AnyCore();
        if (kinds == default || core == null) return;
        if (options.Since is { } since) await core.Profile.ClearBrowsingDataAsync(kinds, since, DateTime.Now);
        else await core.Profile.ClearBrowsingDataAsync(kinds);
        await SendSitesAsync();
    }

    // ======================================================================
    //  Start programu i sesja
    // ======================================================================

    private sealed class SessionData
    {
        public List<string> Urls { get; set; } = new();
        public List<string> Titles { get; set; } = new();
        public int Active { get; set; }
        /// <summary>Ile pierwszych kart jest przypiętych (wracają przy każdym uruchomieniu).</summary>
        public int Pinned { get; set; }
    }

    private string _savedSession = "";
    private static string SessionFile => Path.Combine(Profiles.Dir, "session.json");

    /// <summary>Pierwsze karty po uruchomieniu: strona startowa, karty z poprzedniej sesji albo wybrana strona.</summary>
    private void OpenStartupTabs()
    {
        if (_private)
        {
            AddTab(null, false);
            return;
        }
        try
        {
            var data = Json.Read<SessionData>(SessionFile);
            var all = data.Urls.Take(40).ToList();
            var keep = _settings.StartupMode == "continue" ? all.Count : Math.Clamp(data.Pinned, 0, all.Count);
            for (var i = 0; i < keep; i++)
            {
                if (!IsWeb(all[i])) continue;
                var tab = AddTab(all[i], false, lazy: true, title: i < data.Titles.Count ? data.Titles[i] : null);
                if (i < data.Pinned) _tabStrip.SetPinned(_tabs.IndexOf(tab), true);
            }

            if (!_settings.WelcomeDone)
            {
                AddTab(null, false, page: PageKind.Welcome);
                return;
            }
            if (_settings.StartupMode == "continue")
            {
                if (_tabs.Count > 0)
                {
                    SelectTab(Math.Clamp(data.Active, 0, _tabs.Count - 1));
                    return;
                }
            }
            else if (_settings.StartupMode == "page" && !string.IsNullOrWhiteSpace(_settings.StartupPage))
            {
                var url = ResolveInput(_settings.StartupPage);
                if (IsWeb(url))
                {
                    AddTab(url, false);
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Report(ex, "otwieranie sesji");
        }
        AddTab(null, false);
    }

    /// <summary>Zapamiętuje otwarte strony (tylko gdy wybrano „kontynuuj od miejsca, w którym skończyłem”).</summary>
    private void SaveSession()
    {
        try
        {
            if (_private) return;
            string UrlOf(BrowserTab t) => t.Core != null && t.Kind == PageKind.Web ? t.Url : t.PendingUrl ?? "";
            var everything = _settings.StartupMode == "continue";
            var web = _tabs.Where(t => !t.Closed && (everything || t.Item.Pinned) && IsWeb(UrlOf(t))).ToList();
            var data = new SessionData
            {
                Urls = web.Select(UrlOf).ToList(),
                Titles = web.Select(t => t.Item.Title).ToList(),
                Active = _current != null ? Math.Max(0, web.IndexOf(_current)) : 0,
                Pinned = web.Count(t => t.Item.Pinned),
            };
            var stamp = string.Join('\n', data.Urls) + data.Active + "/" + data.Pinned;
            if (stamp == _savedSession) return;
            _savedSession = stamp;
            Json.Write(SessionFile, data);
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex, "zapis sesji");
        }
    }

    /// <summary>Nowa ikona strony: kafelki na otwartych stronach startowych podmieniają literę na ikonę bez przeładowania.</summary>
    private void PushTileIcons()
    {
        if (!IsHandleCreated || IsDisposed) return;
        try
        {
            if (!_tabs.Any(t => t.IsStart)) return;
            var urls = _tiles.Items.Select(t => t.Url).Concat(_bookmarks.Items.Take(16).Select(b => b.Url));
            if (!_private) urls = urls.Concat(_history.TopSites(12, _settings.HiddenTopSites).Select(t => t.Url));
            var map = urls.Distinct()
                .Select(url => (Url: url, Icon: IconCache.PageUrl(url)))
                .Where(x => x.Icon.Length > 0)
                .ToDictionary(x => x.Url, x => x.Icon);
            var json = "{\"t\":\"icons\",\"map\":" + JsonSerializer.Serialize(map) + "}";
            foreach (var tab in _tabs.Where(t => t.IsStart && t.Core != null && !t.Closed))
            {
                try { tab.Core!.PostWebMessageAsJson(json); }
                catch { /* strona jeszcze się ładuje */ }
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex, "ikony kafelków");
        }
    }

    // ======================================================================
    //  Menu
    // ======================================================================

    private ContextMenuStrip NewMenu() => MenuStyle.Create(_theme);

    private ToolStripMenuItem MenuEntry(string text, Action onClick, string? shortcut = null,
        IconKind icon = IconKind.None, bool isChecked = false) =>
        MenuStyle.Item(_theme, text, onClick, shortcut, icon, isChecked);

    private ToolStripMenuItem SubMenu(string text, IconKind icon = IconKind.None) =>
        MenuStyle.SubMenu(_theme, text, icon);

    private void ShowMainMenu()
    {
        if (MenuGuard.ClosedJustNow("main")) return; // to samo kliknięcie właśnie zamknęło menu
        MenuGuard.CloseAll();
        ProfilePanel.CloseCurrent();
        MainMenuPanel.CloseCurrent();

        _omni.Close();

        var themes = Theme.All.Select(theme => MainMenuPanel.Item(theme.Name, IconKind.None, () => SetTheme(theme),
            isChecked: theme.Name == _theme.Name, swatch: theme.Swatch));

        var web = Current?.Kind == PageKind.Web && IsWeb(Current.Url);
        var marked = web && _bookmarks.Contains(Current!.Url);

        // pogrupowane tematycznie: karty i okna, Twoje rzeczy, bieżąca strona, przeglądarka
        var entries = new List<MainMenuPanel.Entry>
        {
            MainMenuPanel.Item("Nowa karta", IconKind.Plus, () => AddTab(null, false), "Ctrl+T"),
            MainMenuPanel.Item("Nowe okno prywatne", IconKind.Private, OpenPrivateWindow, "Ctrl+Shift+N"),
            MainMenuPanel.Expandable("Karty", IconKind.Tabs, _tabs.Count.ToString(), new[]
            {
                MainMenuPanel.Item("Przywróć zamkniętą", IconKind.Reload, ReopenClosed, "Ctrl+Shift+T").When(_closedUrls.Count > 0),
                MainMenuPanel.Item("Pokaż wszystkie", IconKind.ChevronDown, ShowTabListFromMenu, "Ctrl+Shift+A"),
                MainMenuPanel.Item("Zamknij pozostałe", IconKind.Close, () => { if (Current != null) CloseOthers(Current); }).When(_tabs.Count > 1),
            }),
            MainMenuPanel.Line(),
            MainMenuPanel.Expandable("Zakładki", IconKind.Bookmark, "", BookmarkEntries()),
            MainMenuPanel.Item("Historia", IconKind.History, ShowHistory, "Ctrl+H"),
            MainMenuPanel.Item("Pobrane pliki", IconKind.Download, () => ShowDownloads(false), "Ctrl+J"),
            MainMenuPanel.Line(),
            MainMenuPanel.Zoom("Powiększenie", ZoomText, StepZoom),
            MainMenuPanel.Expandable("Ta strona", IconKind.Globe, "", new[]
            {
                MainMenuPanel.Item(marked ? "Usuń z zakładek" : "Dodaj do zakładek", IconKind.Star, ToggleBookmark, "Ctrl+D").When(web),
                MainMenuPanel.Item("Przetłumacz", IconKind.Theme, TranslatePage).When(web),
                MainMenuPanel.Item("Drukuj…", IconKind.Print, () => { _ = Current?.Core?.ExecuteScriptAsync("window.print()"); }).When(web),
                MainMenuPanel.Item("Narzędzia deweloperskie", IconKind.Code, () => Current?.Core?.OpenDevToolsWindow(), "F12").When(web),
            }),
            MainMenuPanel.Item("Pełny ekran", IconKind.Fullscreen, () => SetFullscreen(!_fullscreen), "F11"),
            MainMenuPanel.Item("Otwórz plik…", IconKind.Folder, OpenFile, "Ctrl+O"),
            MainMenuPanel.Line(),
            MainMenuPanel.Expandable("Motyw", IconKind.Theme, _theme.Name, themes),
            MainMenuPanel.Expandable("Prywatność", IconKind.Shield, "", new[]
            {
                MainMenuPanel.Item("Blokuj reklamy", IconKind.Shield, ToggleAdBlock, isChecked: _settings.BlockAds),
                MainMenuPanel.Item("Ciasteczka i dane witryn", IconKind.Cookie, () => OpenSettings("ciasteczka")),
                MainMenuPanel.Item("Wyczyść dane…", IconKind.Broom, () => _ = ClearDataFromSettingsAsync(), "Ctrl+Shift+Del"),
            }),
            MainMenuPanel.Item("Ustawienia", IconKind.Gear, () => OpenSettings(), "Ctrl+,"),
            MainMenuPanel.Item("O programie", IconKind.Info, ShowAbout, AppInfo.Version),
        };

        var menu = new MainMenuPanel(_theme, entries, ShortcutFor);
        menu.ShowBelow(this, _toolbar.Menu.PointToScreen(new Point(_toolbar.Menu.Width, _toolbar.Menu.Height)));
    }

    private void ShowTabListFromMenu() =>
        ShowTabList(_tabStrip.PointToScreen(new Point(_tabStrip.Width - (int)(150 * DeviceDpi / 96f), _tabStrip.Height)));

    /// <summary>Lista w menu „Zakładki”: przełącznik paska i pierwsze zakładki.</summary>
    private List<MainMenuPanel.Entry> BookmarkEntries()
    {
        var list = new List<MainMenuPanel.Entry>
        {
            MainMenuPanel.Item("Pokaż pasek zakładek", IconKind.None, ToggleBookmarksBar, "Ctrl+Shift+B",
                isChecked: _settings.ShowBookmarksBar),
        };
        if (_bookmarks.Items.Count > 0) list.Add(MainMenuPanel.Line());
        foreach (var bm in _bookmarks.Items.Take(12))
        {
            var url = bm.Url;
            var entry = MainMenuPanel.Item(string.IsNullOrWhiteSpace(bm.Title) ? url : bm.Title, IconKind.Globe,
                () => { if (Current != null) NavigateTab(Current, url); });
            entry.Picture = IconCache.Get(url);
            list.Add(entry);
        }
        return list;
    }

    private void OpenPrivateWindow()
    {
        // jedno naciśnięcie = jedno okno (skrót może dotrzeć dwiema drogami)
        var now = Environment.TickCount64;
        if (now - _lastPrivateLaunch < 1500) return;
        _lastPrivateLaunch = now;
        try
        {
            if (!_private) _history.Flush();
            _settings.ReloadIfChanged();
            Profiles.LaunchPrivate();
        }
        catch (Exception ex)
        {
            ErrorLog.Report(ex, "nowe okno prywatne");
            _toast.ShowToast("Nie udało się otworzyć okna prywatnego.");
        }
    }

    // ---------- powiększenie strony ----------

    private double CurrentZoom()
    {
        try { return Current?.View.ZoomFactor ?? 1.0; }
        catch { return 1.0; }
    }

    private string ZoomText() => (int)Math.Round(CurrentZoom() * 100) + "%";

    /// <summary>-1 pomniejsz, 0 wróć do 100%, +1 powiększ – po tych samych stopniach, co w Chrome.</summary>
    private void StepZoom(int direction)
    {
        var tab = Current;
        if (tab?.Core == null) return;
        var zoom = CurrentZoom();
        var next = direction == 0 ? 1.0
            : direction > 0 ? ZoomSteps.FirstOrDefault(z => z > zoom + 0.005)
            : ZoomSteps.LastOrDefault(z => z < zoom - 0.005);
        if (next <= 0) return;   // już na końcu skali
        try { tab.View.ZoomFactor = next; }
        catch { /* widok jeszcze się uruchamia */ }
    }

    private void ShowProfileMenu()
    {
        if (MenuGuard.ClosedJustNow("profile")) return; // to samo kliknięcie właśnie zamknęło panel
        MenuGuard.CloseAll();
        ProfilePanel.CloseCurrent();

        var panel = new ProfilePanel(_theme, () => OpenSettings("interfejs"), NewProfile);
        var anchor = _toolbar.Profile.PointToScreen(new Point(_toolbar.Profile.Width, _toolbar.Profile.Height + 6));
        var x = Math.Max(Screen.FromControl(this).WorkingArea.Left, anchor.X - panel.Width);
        panel.Location = new Point(x, anchor.Y);
        panel.Show(this);
    }

    private void NewProfile()
    {
        var answer = FieldsDialog.Ask(this, _theme, "Nowy profil", "Utwórz", ("Nazwa (profil ma osobne zakładki, historię, hasła i ciasteczka)", ""));
        if (answer != null && answer[0].Length > 0) Profiles.Launch(answer[0]);
    }

    private void ToggleBookmarksBar()
    {
        _settings.ShowBookmarksBar = !_settings.ShowBookmarksBar;
        _settings.Save();
        UpdateBars();
        SyncSettingsTabs();
    }

    private void SetTheme(Theme theme)
    {
        _settings.Theme = theme.Name;
        _settings.Save();
        ChangeTheme(ResolveTheme());
        RefreshStartPages();
        SyncSettingsTabs();
    }

    private void ShowAbout()
    {
        using var about = new AboutForm(_theme, _update, () => Application.Exit());
        about.ShowDialog(this);
    }

    private void OpenLogFolder()
    {
        try
        {
            Directory.CreateDirectory(ErrorLog.Dir);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{ErrorLog.Dir}\"") { UseShellExecute = true });
        }
        catch
        {
            // nic więcej nie zrobimy
        }
    }

    // ======================================================================
    //  Kafelki strony startowej
    // ======================================================================

    private void HandleTileMessage(BrowserTab tab, string msg)
    {
        // "tile:<token>:<polecenie>[:<adres>]"
        if (!tab.IsStart || tab.Closed) return;
        var parts = msg.Split(':', 4);
        if (parts.Length < 3 || parts[1] != PageToken.Value) return;
        var command = parts[2];
        var url = parts.Length > 3 ? parts[3] : "";

        BeginInvoke(new Action(() =>
        {
            try
            {
                switch (command)
                {
                    case "remove":
                    {
                        var tile = _tiles.Items.FirstOrDefault(t => t.Url == url);
                        if (tile == null) break;
                        var copy = new Tile { Title = tile.Title, Url = tile.Url };
                        _tiles.Remove(tile.Url);
                        _toast.ShowToast("Usunięto kafelek „" + copy.Title + "”.", "Cofnij", () => _tiles.Add(copy.Title, copy.Url));
                        break;
                    }
                    case "new":
                        if (Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == "http" || u.Scheme == "https"))
                            AddTab(url, true);
                        break;
                    case "move":
                    {
                        // "tile:<token>:move:<od>:<do>" (numery kafelków w kolejności na stronie)
                        var nums = url.Split(':');
                        if (nums.Length == 2 && int.TryParse(nums[0], out var from) && int.TryParse(nums[1], out var to))
                            _tiles.Move(from, to);
                        break;
                    }
                    case "restore":
                        _tiles.RestoreDefaults();
                        IconCache.EnsureMany(_tiles.Items.Select(t => t.Url));
                        break;
                }
            }
            catch (Exception ex)
            {
                ErrorLog.Report(ex, "kafelki");
            }
        }));
    }

    /// <summary>Polecenia nowej karty: zapis kafelka, przypięcie strony, podpowiedzi, pogoda, wybrany widok.</summary>
    private void HandleStartMessage(BrowserTab tab, string type, JsonElement root)
    {
        string Text(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        void Reply(object message)
        {
            try { tab.Core?.PostWebMessageAsJson(JsonSerializer.Serialize(message)); }
            catch { /* karta właśnie się zamyka */ }
        }

        switch (type)
        {
            case "tileSave":
            {
                var old = Text("old");
                var url = Text("url");
                var error = _tiles.Check(url, old);
                if (error.Length == 0)
                {
                    if (old.Length > 0) _tiles.Update(old, Text("title"), url);
                    else _tiles.Add(Text("title"), url);
                    _ = IconCache.EnsureAsync(url);
                }
                Reply(new { t = "tileSaved", ok = error.Length == 0, msg = error });
                break;
            }
            case "pin":
                if (_tiles.Add(Text("title"), Text("url"))) _toast.ShowToast("Dodano do kafelków: " + Text("title") + ".");
                else _toast.ShowToast("Ta strona jest już na Twoich kafelkach.");
                break;
            case "hideTop":
            {
                var host = IconCache.HostOf(Text("url"));
                if (host.Length == 0 || _settings.HiddenTopSites.Contains(host)) break;
                _settings.HiddenTopSites.Add(host);
                _settings.Save();
                _toast.ShowToast("Nie będę pokazywać strony " + host + ".", "Cofnij", () =>
                {
                    _settings.HiddenTopSites.Remove(host);
                    _settings.Save();
                    RefreshStartPages();
                });
                break;
            }
            case "view":
                if (Text("v") is "tiles" or "top" or "bookmarks")
                {
                    _settings.TilesView = Text("v");
                    _settings.Save();
                }
                break;
            case "wx":
                if (root.TryGetProperty("x", out var forecast)) StartPage.RememberWeather(Text("city"), forecast);
                break;
            case "tab":
                SwitchToTab(Text("u"));
                break;
            case "suggest" when root.TryGetProperty("id", out var id) && id.TryGetInt32(out var number):
                _ = SuggestToPageAsync(tab, number, Text("q"), Reply);
                break;
        }
    }

    private int _pageSuggest;

    /// <summary>Podpowiedzi dla pola na nowej karcie – te same, co w pasku adresu.</summary>
    private async Task SuggestToPageAsync(BrowserTab tab, int id, string text, Action<object> reply)
    {
        object Pack(List<Suggestion> list) => new
        {
            t = "suggest",
            id,
            items = list.Select(s => new
            {
                k = s.Kind.ToString().ToLowerInvariant(),
                text = s.Text,
                detail = s.Detail,
                value = s.Value,
                icon = s.Kind is SuggestionKind.Search or SuggestionKind.Query ? "" : IconCache.PageUrl(s.Value),
            }),
        };
        try
        {
            var mine = ++_pageSuggest;
            var own = SuggestLocal(text);
            reply(Pack(own));
            if (_private) return;
            await Task.Delay(140);
            if (mine != _pageSuggest || tab.Closed) return;
            var phrases = await SuggestService.RemoteAsync(text, _settings, CancellationToken.None);
            if (mine == _pageSuggest && phrases.Count > 0 && !tab.Closed) reply(Pack(SuggestService.Merge(own, phrases, _settings.EngineLabel, 7)));
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex, "podpowiedzi na nowej karcie");
        }
    }

    // ======================================================================
    //  Menu prawego przycisku na stronie (w stylu Breezy zamiast systemowego)
    // ======================================================================

    private void OnPageContextMenu(CoreWebView2ContextMenuRequestedEventArgs e)
    {
        CoreWebView2Deferral? deferral = null;
        var done = false;
        void Finish()
        {
            if (done) return;
            done = true;
            try { deferral?.Complete(); } catch { /* menu i tak się zamknęło */ }
        }

        try
        {
            if (e.MenuItems.Count == 0) return;
            deferral = e.GetDeferral();

            var menu = NewMenu();
            AddNativeItems(menu.Items, e.MenuItems, e, Finish);
            while (menu.Items.Count > 0 && menu.Items[^1] is ToolStripSeparator)
                menu.Items.RemoveAt(menu.Items.Count - 1);

            if (menu.Items.Count == 0)
            {
                Finish(); // zostaje zwykłe menu przeglądarki
                return;
            }

            e.Handled = true;
            menu.Closed += (_, _) => BeginInvoke(new Action(Finish)); // zamknięte bez wyboru
            menu.Show(Cursor.Position);
        }
        catch
        {
            e.Handled = false;
            Finish();
        }
    }

    private void AddNativeItems(ToolStripItemCollection target, IList<CoreWebView2ContextMenuItem> items,
        CoreWebView2ContextMenuRequestedEventArgs e, Action finish)
    {
        foreach (var native in items)
        {
            var label = (native.Label ?? "").Replace("&", "");
            switch (native.Kind)
            {
                case CoreWebView2ContextMenuItemKind.Separator:
                    if (target.Count > 0 && target[^1] is not ToolStripSeparator)
                        target.Add(new ToolStripSeparator());
                    break;

                case CoreWebView2ContextMenuItemKind.Submenu:
                {
                    var sub = SubMenu(label);
                    sub.Enabled = native.IsEnabled;
                    AddNativeItems(sub.DropDownItems, native.Children, e, finish);
                    if (sub.DropDownItems.Count > 0) target.Add(sub);
                    break;
                }

                default:
                {
                    var id = native.CommandId;
                    var shortcut = string.IsNullOrWhiteSpace(native.ShortcutKeyDescription) ? null : native.ShortcutKeyDescription;
                    var item = MenuEntry(label, () =>
                    {
                        e.SelectedCommandId = id;
                        finish();
                    }, shortcut, IconKind.None, native.IsChecked);
                    item.Enabled = native.IsEnabled;
                    TrySetNativeIcon(item, native);
                    target.Add(item);
                    break;
                }
            }
        }
    }

    private static void TrySetNativeIcon(ToolStripMenuItem item, CoreWebView2ContextMenuItem native)
    {
        if (item.Image != null) return; // zaznaczone pozycje mają już znacznik
        try
        {
            using var stream = native.Icon;
            if (stream == null) return;
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            ms.Position = 0;
            using var raw = Image.FromStream(ms);
            var size = (int)Math.Round(16f * MenuStyle.Scale);
            item.Image = new Bitmap(raw, size, size);
        }
        catch
        {
            // brak ikony nie przeszkadza
        }
    }

    // ======================================================================
    //  Ustawienia w karcie
    // ======================================================================

    /// <summary>Otwiera ustawienia w nowej karcie; jeśli już są otwarte, tylko przełącza na nie.</summary>
    private void OpenSettings(string section = "")
    {
        _settingsSection = section;
        var existing = _tabs.FirstOrDefault(t => t.IsSettings && !t.Closed);
        if (existing != null)
        {
            SelectTab(_tabs.IndexOf(existing));
            SyncSettingsTabs();
            return;
        }
        AddTab(null, true, page: PageKind.Settings);
    }

    private string _settingsSection = "";   // dział, do którego strona ustawień ma się przewinąć po otwarciu

    /// <summary>Stosuje bieżące ustawienia w całym oknie (motyw, rogi, paski, strona startowa).</summary>
    private void ApplyAllSettings()
    {
        Gfx.Roundness = Gfx.RoundnessFor(_settings.CornerRadius);
        AnimClock.Mode = _settings.Motion;
        _tabStrip.Shape = _settings.TabShape;
        _tabStrip.TopGap = _settings.TabTopGap;
        _tabStrip.Height = _tabStrip.PreferredHeight;
        ChangeTheme(ResolveTheme());
        if (AnyCore() is { } core) SiteData.ApplyTracking(core, _settings.Tracking);

        UpdateBars();
        _toolbar.ProfileOnLeft = _settings.ProfileButtonSide == "left";
        UpdateBackdrop();
        UpdateShield();
        RefreshStartPages();
        _tabStrip.Invalidate();
        _toolbar.Invalidate(true);
        _bookmarkBar.Invalidate();
    }

    /// <summary>Odsyła stronie ustawień pełny, aktualny stan (po każdej zmianie, także zrobionej z menu).</summary>
    private void SyncSettingsTabs(string? errorKey = null, string? errorMessage = null)
    {
        foreach (var tab in _tabs.Where(t => t.IsSettings && t.Core != null && !t.Closed))
        {
            try
            {
                var json = "{\"t\":\"state\",\"s\":" + SettingsPage.StateJson(_settings, _theme, _update, errorKey, errorMessage) + "}";
                tab.Core!.PostWebMessageAsJson(json);
                if (_settingsSection.Length > 0 && !tab.Item.Loading)
                {
                    tab.Core.PostWebMessageAsJson("{\"t\":\"goto\",\"id\":" + JsonSerializer.Serialize(_settingsSection) + "}");
                    _settingsSection = "";
                }
            }
            catch
            {
                // strona jeszcze się ładuje
            }
        }
        foreach (var tab in _tabs.Where(t => t.IsWelcome && t.Core != null && !t.Closed))
        {
            try { tab.Core!.PostWebMessageAsJson("{\"t\":\"welcome\",\"s\":" + WelcomePage.StateJson(_settings, _theme) + "}"); }
            catch { /* strona jeszcze się ładuje */ }
        }
    }

    /// <summary>Wiadomości JSON od własnych stron (nowa karta, ustawienia, ekran powitalny), zawsze z tokenem.</summary>
    private void HandlePageMessage(BrowserTab tab, string json)
    {
        if (tab.Kind == PageKind.Web || tab.Closed) return;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return;
            if (!root.TryGetProperty("tok", out var tok) || tok.GetString() != PageToken.Value) return;
            if (!root.TryGetProperty("t", out var type)) return;
            if (tab.IsStart)
            {
                HandleStartMessage(tab, type.GetString() ?? "", root);
                return;
            }

            switch (type.GetString())
            {
                case "set" when root.TryGetProperty("k", out var key) && root.TryGetProperty("v", out var value):
                    ApplySetting(key.GetString() ?? "", value);
                    break;
                case "action" when root.TryGetProperty("a", out var action):
                {
                    var name = action.GetString() ?? "";
                    if (name == "finishWelcome")
                    {
                        if (tab.IsWelcome) BeginInvoke(new Action(() => FinishWelcome(tab)));
                        break;
                    }
                    BeginInvoke(new Action(() => RunSettingsAction(name))); // okna dialogowe poza obsługą zdarzenia strony
                    break;
                }
                case "clearSite" when tab.IsSettings && root.TryGetProperty("s", out var site):
                    _ = ClearSiteAsync(site.GetString() ?? "", false);
                    break;
                case "forgetPermission" when tab.IsSettings && tab.Core != null && root.TryGetProperty("o", out var origin) &&
                                             root.TryGetProperty("k", out var kind) && kind.TryGetInt32(out var permission):
                    _ = SiteData.ResetPermissionAsync(tab.Core, origin.GetString() ?? "", (CoreWebView2PermissionKind)permission);
                    break;
            }
        }
        catch
        {
            // uszkodzony lub niepełny komunikat ignorujemy
        }
    }

    private void ApplySetting(string key, JsonElement value)
    {
        string? error = null;

        switch (key)
        {
            case "Theme":
            {
                var name = value.GetString();
                if (Theme.All.Any(t => t.Name == name)) _settings.Theme = name!;
                break;
            }
            case "Wallpaper":
            {
                var wall = value.GetString();
                if (wall is "auto" or "breezy" or "niebo" or "zmierzch" or "las" or "grafit" or "poranek") _settings.Wallpaper = wall;
                else if (wall == "photo" && StartPage.WallpaperFile() != null) _settings.Wallpaper = "photo";
                break;
            }
            case "AnimatedBackground": _settings.AnimatedBackground = value.GetBoolean(); break;
            case "KeepCookies": _settings.KeepCookies = value.GetBoolean(); break;
            case "AccentColor":
            {
                var text = value.GetString() ?? "";
                if (text.Length == 0) _settings.AccentColor = "";
                else if (AppSettings.TryParseHex(text, out var color)) _settings.AccentColor = AppSettings.ToHex(color);
                break;
            }
            case "CornerRadius":
            {
                var radius = value.GetString();
                if (radius is "small" or "medium" or "full") _settings.CornerRadius = radius;
                break;
            }
            case "TabShape":
            {
                var shape = value.GetString();
                if (shape is "semi" or "pill" or "square") _settings.TabShape = shape;
                break;
            }
            case "TabTopGap":
            {
                if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var gap)) _settings.TabTopGap = Math.Clamp(gap, 0, 14);
                break;
            }
            case "Motion":
                if (value.GetString() is "auto" or "full" or "reduced") _settings.Motion = value.GetString()!;
                break;
            case "Tracking":
                if (value.GetString() is "off" or "basic" or "balanced" or "strict") _settings.Tracking = value.GetString()!;
                break;
            case "SearchSuggestions": _settings.SearchSuggestions = value.GetBoolean(); break;
            case "ShowTiles": _settings.ShowTiles = value.GetBoolean(); break;
            case "StartupMode":
            {
                var mode = value.GetString();
                if (mode is "start" or "continue" or "page") _settings.StartupMode = mode;
                break;
            }
            case "StartupPage":
            {
                var page = (value.GetString() ?? "").Trim();
                if (page.Length > 0 && !page.Contains("://")) page = "https://" + page;
                _settings.StartupPage = page;
                break;
            }
            case "ShowSearchOnStart": _settings.ShowSearchOnStart = value.GetBoolean(); break;
            case "HomePage":
            {
                var home = (value.GetString() ?? "").Trim();
                if (home.Length == 0) home = AppSettings.StartPageToken;
                else if (!home.Contains("://") && !home.StartsWith("about:", StringComparison.OrdinalIgnoreCase))
                    home = "https://" + home;
                _settings.HomePage = home;
                break;
            }
            case "City":
            {
                var city = (value.GetString() ?? "").Trim();
                _settings.City = city.Length == 0 ? "Warszawa" : city;
                break;
            }
            case "Use24HourClock": _settings.Use24HourClock = value.GetBoolean(); break;
            case "SearchEngine":
            {
                var engine = value.GetString();
                if (engine != null && (AppSettings.Engines.ContainsKey(engine) || engine == AppSettings.CustomEngineName))
                {
                    _settings.SearchEngine = engine;
                    if (engine == AppSettings.CustomEngineName && !AppSettings.IsValidCustomUrl(_settings.CustomSearchUrl))
                    {
                        key = "CustomSearchUrl";
                        error = "Wpisz własny adres z {query}, np. https://example.com/search?q={query}. Do tego czasu działa Google.";
                    }
                }
                break;
            }
            case "CustomSearchUrl":
            {
                var url = (value.GetString() ?? "").Trim();
                if (url.Length == 0 || AppSettings.IsValidCustomUrl(url)) _settings.CustomSearchUrl = url;
                else error = "Adres musi zaczynać się od https:// i zawierać {query}, np. https://example.com/search?q={query}";
                break;
            }
            case "ShowBookmarksBar": _settings.ShowBookmarksBar = value.GetBoolean(); break;
            case "ProfileButtonSide":
            {
                var side = value.GetString();
                if (side is "left" or "right") _settings.ProfileButtonSide = side;
                break;
            }
            case "BlockAds": _settings.BlockAds = value.GetBoolean(); break;
            case "TranslateTo":
            {
                var code = value.GetString();
                if (SettingsPage.Languages.Any(l => l.Code == code)) _settings.TranslateTo = code!;
                break;
            }
            default:
                return;
        }

        _settings.Save();
        ApplyAllSettings();
        SyncSettingsTabs(error != null ? key : null, error);
    }

    private void RunSettingsAction(string action)
    {
        switch (action)
        {
            case "pickPhoto": PickWallpaperPhoto(); break;
            case "pickFolder":
            {
                using var dialog = new FolderBrowserDialog { Description = "Wybierz folder, do którego trafią pobrane pliki" };
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    _settings.DownloadFolder = dialog.SelectedPath;
                    _settings.Save();
                    SyncSettingsTabs();
                }
                break;
            }
            case "newProfile":
            {
                NewProfile();
                break;
            }
            case "clearData": _ = ClearDataFromSettingsAsync(); break;
            case "loadSites": _ = SendSitesAsync(); break;
            case "clearSites": _ = ClearAllSitesAsync(); break;
            case "openWelcome":
            {
                var open = _tabs.FirstOrDefault(t => t.IsWelcome && !t.Closed);
                if (open != null) SelectTab(_tabs.IndexOf(open));
                else AddTab(null, true, page: PageKind.Welcome);
                break;
            }
            case "openLogs": OpenLogFolder(); break;
            case "restoreTiles":
                _tiles.RestoreDefaults();
                IconCache.EnsureMany(_tiles.Items.Select(t => t.Url));
                break;
            case "checkUpdate": _ = _update.CheckAsync(); break;
            case "installUpdate": _ = InstallUpdateAsync(); break;
            case "openData":
                try
                {
                    Directory.CreateDirectory(Profiles.Root);
                    Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Profiles.Root}\"") { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    ErrorLog.Write(ex, "otwieranie folderu danych");
                    _toast.ShowToast("Nie udało się otworzyć folderu: " + ex.Message);
                }
                break;
            case "reset":
                _settings.ResetToDefaults();
                _settings.Save();
                ApplyAllSettings();
                SyncSettingsTabs();
                break;
        }
    }

    private async Task ClearAllSitesAsync()
    {
        try
        {
            if (AnyCore() is not { } core) return;
            await core.Profile.ClearBrowsingDataAsync(SiteData.AllSiteData);
            SessionVault.Forget();
            _toast.ShowToast("Usunięto ciasteczka i dane wszystkich witryn.");
            await SendSitesAsync();
        }
        catch (Exception ex)
        {
            ErrorLog.Report(ex, "usuwanie danych witryn");
        }
    }

    private void PickWallpaperPhoto()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Wybierz zdjęcie na tapetę",
            Filter = "Zdjęcia|*.jpg;*.jpeg;*.png;*.webp;*.bmp|Wszystkie pliki|*.*",
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        if (!StartPage.ImportWallpaper(dialog.FileName, out var error))
        {
            _toast.ShowToast("Nie udało się użyć zdjęcia: " + error);
            return;
        }

        _settings.Wallpaper = "photo";
        _settings.Save();
        ApplyAllSettings();
        SyncSettingsTabs();
    }

    private async Task InstallUpdateAsync()
    {
        try
        {
            if (await _update.InstallAsync()) Application.Exit();
        }
        catch (Exception ex)
        {
            ErrorLog.Report(ex, "instalowanie aktualizacji");
        }
    }

    private async Task ClearDataFromSettingsAsync()
    {
        try
        {
            using var dialog = new ClearDataForm(_theme);
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            await ClearDataAsync(dialog.Options);
            _toast.ShowToast("Wybrane dane zostały wyczyszczone.");
        }
        catch (Exception ex)
        {
            ErrorLog.Report(ex, "czyszczenie danych");
            _toast.ShowToast("Nie udało się wyczyścić danych: " + ex.Message);
        }
    }

    // ======================================================================
    //  Skróty klawiszowe
    // ======================================================================

    private bool HandleShortcut(string combo)
    {
        // ten sam skrót może dotrzeć dwiema drogami (strona i okno) – wykonujemy go raz
        var now = Environment.TickCount64;
        if (combo == _lastCombo && now - _lastComboAt < 180 && !combo.StartsWith("zoom", StringComparison.Ordinal)) return true;
        _lastCombo = combo;
        _lastComboAt = now;

        switch (combo)
        {
            case { Length: 6 } when combo.StartsWith("ctrl+", StringComparison.Ordinal) && combo[5] is >= '1' and <= '9':
                SelectByNumber(combo[5] - '0');
                return true;
            case "ctrl+shift+a": ShowTabListFromMenu(); return true;
            case "ctrl+shift+delete": _ = ClearDataFromSettingsAsync(); return true;
            case "ctrl+shift+pageup": ShiftTab(-1); return true;
            case "ctrl+shift+pagedown": ShiftTab(1); return true;
            case "ctrl+t": AddTab(null, false); return true;
            case "ctrl+w": if (Current != null) CloseTab(Current); return true;
            case "ctrl+shift+t": ReopenClosed(); return true;
            case "ctrl+tab": CycleTab(1); return true;
            case "ctrl+shift+tab": CycleTab(-1); return true;
            case "ctrl+l":
            case "f6": FocusAddress(); return true;
            case "ctrl+d": ToggleBookmark(); return true;
            case "ctrl+h": ShowHistory(); return true;
            case "ctrl+j": ShowDownloads(false); return true;
            case "ctrl+o": OpenFile(); return true;
            case "ctrl+shift+n": OpenPrivateWindow(); return true;
            case "ctrl+shift+b": ToggleBookmarksBar(); return true;
            case "zoom+": StepZoom(1); return true;
            case "zoom-": StepZoom(-1); return true;
            case "zoom0": StepZoom(0); return true;
            case "ctrl+,": OpenSettings(); return true;
            case "f11": SetFullscreen(!_fullscreen); return true;
            case "f5":
            case "ctrl+r": ReloadTab(Current); return true;
            case "alt+left": { var c = Current?.Core; if (c?.CanGoBack == true) c.GoBack(); return true; }
            case "alt+right": { var c = Current?.Core; if (c?.CanGoForward == true) c.GoForward(); return true; }
            case "alt+home": GoHome(); return true;
            default: return false;
        }
    }

    private static string? ComboFor(Keys keyData) => keyData switch
    {
        >= (Keys.Control | Keys.D1) and <= (Keys.Control | Keys.D9) => "ctrl+" + ((keyData & Keys.KeyCode) - Keys.D0),
        Keys.Control | Keys.Shift | Keys.A => "ctrl+shift+a",
        Keys.Control | Keys.Shift | Keys.Delete => "ctrl+shift+delete",
        Keys.Control | Keys.Shift | Keys.PageUp => "ctrl+shift+pageup",
        Keys.Control | Keys.Shift | Keys.PageDown => "ctrl+shift+pagedown",
        Keys.Control | Keys.T => "ctrl+t",
        Keys.Control | Keys.W => "ctrl+w",
        Keys.Control | Keys.Shift | Keys.T => "ctrl+shift+t",
        Keys.Control | Keys.Tab => "ctrl+tab",
        Keys.Control | Keys.Shift | Keys.Tab => "ctrl+shift+tab",
        Keys.Control | Keys.L => "ctrl+l",
        Keys.F6 => "f6",
        Keys.Control | Keys.D => "ctrl+d",
        Keys.Control | Keys.H => "ctrl+h",
        Keys.Control | Keys.J => "ctrl+j",
        Keys.Control | Keys.O => "ctrl+o",
        Keys.Control | Keys.Shift | Keys.N => "ctrl+shift+n",
        Keys.Control | Keys.Shift | Keys.B => "ctrl+shift+b",
        Keys.Control | Keys.Oemplus => "zoom+",
        Keys.Control | Keys.Add => "zoom+",
        Keys.Control | Keys.OemMinus => "zoom-",
        Keys.Control | Keys.Subtract => "zoom-",
        Keys.Control | Keys.D0 => "zoom0",
        Keys.Control | Keys.NumPad0 => "zoom0",
        Keys.Control | Keys.Oemcomma => "ctrl+,",
        Keys.F11 => "f11",
        Keys.F5 => "f5",
        Keys.Control | Keys.R => "ctrl+r",
        Keys.Alt | Keys.Left => "alt+left",
        Keys.Alt | Keys.Right => "alt+right",
        Keys.Alt | Keys.Home => "alt+home",
        _ => null,
    };

    /// <summary>Akcja skrótu klawiszowego naciśniętego przy otwartym menu (menu zwija się i ją wykonuje).</summary>
    private Action? ShortcutFor(Keys keyData)
    {
        var combo = ComboFor(keyData);
        return combo == null ? null : () => HandleShortcut(combo);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        var combo = ComboFor(keyData);
        // gdy fokus jest na stronie, Ctrl +/−/0 obsługuje sam silnik – inaczej powiększenie skoczyłoby o dwa stopnie
        if (combo != null && combo.StartsWith("zoom", StringComparison.Ordinal) && Current?.View.ContainsFocus == true)
            return base.ProcessCmdKey(ref msg, keyData);
        if (combo != null && HandleShortcut(combo)) return true;

        if (keyData == Keys.Escape && _fullscreen)
        {
            SetFullscreen(false);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void FocusAddress()
    {
        _toolbar.Address.Box.Focus();
        _toolbar.Address.Box.SelectAll();
    }

    // ======================================================================
    //  Pełny ekran (np. wideo) – bez przebudowy uchwytu okna, żeby nie psuć WebView2
    // ======================================================================

    private const int GwlStyle = -16;
    private const long WsCaption = 0x00C00000L;
    private const long WsThickFrame = 0x00040000L;
    private const uint SwpFrameChanged = 0x0020, SwpNoMove = 0x0002, SwpNoSize = 0x0001, SwpNoZOrder = 0x0004;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr value);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    private void SetFullscreen(bool on)
    {
        if (on == _fullscreen || !IsHandleCreated) return;
        _fullscreen = on;
        if (on) Padding = Padding.Empty;

        try
        {
            if (on)
            {
                _savedState = WindowState;
                _savedBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                _savedStyle = GetWindowLongPtr(Handle, GwlStyle).ToInt64();

                UpdateBars();
                WindowState = FormWindowState.Normal;
                SetWindowLongPtr(Handle, GwlStyle, new IntPtr(_savedStyle & ~(WsCaption | WsThickFrame)));
                SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, SwpFrameChanged | SwpNoMove | SwpNoSize | SwpNoZOrder);
                Bounds = Screen.FromControl(this).Bounds;
            }
            else
            {
                SetWindowLongPtr(Handle, GwlStyle, new IntPtr(_savedStyle));
                SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, SwpFrameChanged | SwpNoMove | SwpNoSize | SwpNoZOrder);
                Bounds = _savedBounds;
                WindowState = _savedState;

                UpdateBars();
            }
        }
        catch
        {
            // w razie problemu zostajemy w zwykłym oknie
            _fullscreen = false;
            UpdateBars();
        }

        UpdateFrame();
        UpdateBackdrop();
    }
}
