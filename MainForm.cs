using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace WindBrowser;

internal enum PageKind { Web, Start, Settings }

/// <summary>Jedna karta przeglądarki: własny WebView2 + wpis na pasku kart.</summary>
internal sealed class BrowserTab
{
    public WebView2 View { get; } = new() { Dock = DockStyle.Fill, Visible = false };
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
    public bool IsPopup { get; set; }
    public bool Closed { get; set; }
    public bool Ready { get; set; }
    public Task<bool>? InitTask { get; set; }
    public int Blocked { get; set; }
    public CoreWebView2? Core => View.CoreWebView2;
}

internal sealed class MainForm : Form
{
    // Skróty działają także wtedy, gdy fokus jest wewnątrz strony.
    private const string KeyScript = @"(function(){
window.addEventListener('keydown',function(e){
  try{
    var k=(e.key||'').toLowerCase(),c=e.ctrlKey||e.metaKey,m=null;
    if(c&&!e.altKey){
      if(k==='tab')m=e.shiftKey?'ctrl+shift+tab':'ctrl+tab';
      else if(e.shiftKey){if(k==='t')m='ctrl+shift+t';}
      else if(k.length===1&&'twldhjo'.indexOf(k)>=0)m='ctrl+'+k;
    }else if(k==='f11'&&!c&&!e.altKey)m='f11';
    if(m){e.preventDefault();e.stopPropagation();window.chrome.webview.postMessage('key:'+m);}
  }catch(x){}
},true);
})();";

    private readonly AppSettings _settings = AppSettings.Load();
    private readonly BookmarkStore _bookmarks = new();
    private readonly HistoryStore _history = new();
    private readonly DownloadManager _downloads;
    private readonly AdBlocker _adBlock = new();
    private Theme _theme;

    private readonly Panel _content = new() { Dock = DockStyle.Fill };
    private readonly TabStrip _tabStrip = new() { Dock = DockStyle.Top, Height = 42 };
    private readonly Toolbar _toolbar = new() { Dock = DockStyle.Top, Height = 50 };
    private readonly BookmarkBar _bookmarkBar = new() { Dock = DockStyle.Top, Height = 36 };
    private readonly ToolTip _tips = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };

    private readonly List<BrowserTab> _tabs = new();
    private readonly Stack<string> _closedUrls = new();
    private BrowserTab? _current;
    private Task<CoreWebView2Environment>? _envTask;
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

    public MainForm()
    {
        Gfx.Roundness = Gfx.RoundnessFor(_settings.CornerRadius);
        _theme = ResolveTheme();
        _downloads = new DownloadManager(() => _settings.EffectiveDownloadFolder);

        Text = AppInfo.Name;
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new Size(1280, 820);
        MinimumSize = new Size(760, 480);
        StartPosition = FormStartPosition.CenterScreen;
        try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        try { if (Icon != null) _tabStrip.AppIcon = Icon.ToBitmap(); } catch { }

        // Kolejność: najpierw element wypełniający, potem paski (ostatni dodany ląduje na samej górze).
        Controls.Add(_content);
        Controls.Add(_bookmarkBar);
        Controls.Add(_toolbar);
        Controls.Add(_tabStrip);

        _toolbar.Address.Box.Font = new Font("Segoe UI", 10.5f);
        _bookmarkBar.Bind(_bookmarks);
        _bookmarkBar.Visible = _settings.ShowBookmarksBar;
        _toolbar.ProfileOnLeft = _settings.ProfileButtonSide == "left";

        WireTabStrip();
        WireToolbar();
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
        UpdateBackdrop();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        MenuStyle.Scale = DeviceDpi / 96f;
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

    protected override void WndProc(ref Message m)
    {
        if (!_fullscreen && m.Msg == WmNcCalcSize && m.WParam != IntPtr.Zero)
        {
            // Zostawiamy zwykłe obramowanie z lewej, prawej i dołu (rozciąganie, przyciąganie, cień),
            // ale górną część (pasek tytułu) oddajemy paskowi kart.
            var top = Marshal.ReadInt32(m.LParam, 4);
            base.WndProc(ref m);
            var frame = WindowState == FormWindowState.Maximized ? FrameThickness() : 1;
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

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        _tabStrip.Maximized = WindowState == FormWindowState.Maximized;

        // zminimalizowane okno: animacje strony startowej stoją
        var minimized = WindowState == FormWindowState.Minimized;
        if (minimized != _wasMinimized)
        {
            _wasMinimized = minimized;
            foreach (var tab in _tabs) PostAnim(tab, !minimized && tab == _current);
        }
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
        AddTab(null, false);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        _timer.Stop();
        _history.Flush();
        _settings.Save();
    }

    private void ApplyTheme(Theme theme)
    {
        _theme = theme;
        Theme.GlassActive = theme.Glass && Dwm.BackdropSupported;

        BackColor = theme.Chrome;
        _content.BackColor = theme.PageBack;
        _tabStrip.Theme = theme;
        _toolbar.Theme = theme;
        _bookmarkBar.Theme = theme;
        _toolbar.Address.Theme = theme;

        UpdateProfileButton();
        UpdateBackdrop();
        UpdateStar();
        UpdateShield();
        Invalidate(true);
    }

    private void UpdateBackdrop()
    {
        if (!IsHandleCreated) return;
        var top = _fullscreen ? 0 : _tabStrip.Height + _toolbar.Height + (_bookmarkBar.Visible ? _bookmarkBar.Height : 0);
        Dwm.ApplyMain(this, _theme, top);
    }

    // ======================================================================
    //  Podpięcie kontrolek
    // ======================================================================

    private void WireTabStrip()
    {
        _tabStrip.TabSelected += i => SelectTab(i);
        _tabStrip.TabCloseRequested += i =>
        {
            if (i >= 0 && i < _tabs.Count) CloseTab(_tabs[i]);
        };
        _tabStrip.NewTabRequested += () => AddTab(null, false);
        _tabStrip.TabContext += ShowTabMenu;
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
            else tab.Core.Reload();
        };
        t.Home.Click += (_, _) => GoHome();
        t.Shield.Click += (_, _) => ToggleAdBlock();
        t.Downloads.Click += (_, _) => ShowDownloads(false);
        t.Menu.Click += (_, _) => ShowMainMenu();
        t.Profile.Click += (_, _) => ShowProfileMenu();
        t.Address.Star.Click += (_, _) => ToggleBookmark();

        t.Address.Submitted += text =>
        {
            NavigateTo(text);
            Current?.View.Focus();
        };
        t.Address.EscapePressed += () =>
        {
            UpdateAddress(true);
            Current?.View.Focus();
        };

        _tips.SetToolTip(t.Back, "Wstecz (Alt+←)");
        _tips.SetToolTip(t.Forward, "Dalej (Alt+→)");
        _tips.SetToolTip(t.Reload, "Odśwież (F5)");
        _tips.SetToolTip(t.Home, "Strona startowa (Alt+Home)");
        _tips.SetToolTip(t.Downloads, "Pobrane (Ctrl+J)");
        _tips.SetToolTip(t.Menu, "Menu");
        _tips.SetToolTip(t.Profile, "Profil: " + Profiles.Current);
        _tips.SetToolTip(t.Address.Star, "Dodaj do zakładek (Ctrl+D)");
        _tips.SetToolTip(t.Address.SearchButton, "Szukaj");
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
            menu.Items.Add(MenuEntry("Zmień nazwę…", () =>
            {
                var name = Prompt.Show(this, _theme, "Zmień nazwę zakładki", "Nazwa zakładki:", bm.Title);
                if (name != null) _bookmarks.Rename(bm, name);
            }, null, IconKind.Bookmark));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(MenuEntry("Usuń zakładkę", () => _bookmarks.Remove(bm.Url), null, IconKind.Close));
            menu.Show(pos);
        };

        _bookmarkBar.OverflowRequested += (rest, pos) =>
        {
            var menu = NewMenu();
            foreach (var bm in rest)
            {
                var b = bm;
                var title = string.IsNullOrWhiteSpace(b.Title) ? b.Url : b.Title;
                if (title.Length > 48) title = title[..48] + "…";
                menu.Items.Add(MenuEntry(title, () => { if (Current != null) NavigateTab(Current, b.Url); }));
            }
            menu.Show(pos);
        };
    }

    // ======================================================================
    //  Karty
    // ======================================================================

    private BrowserTab AddTab(string? input, bool afterCurrent, bool popup = false, bool settings = false)
    {
        var tab = new BrowserTab
        {
            PendingUrl = input == null ? null : ResolveInput(input),
            IsPopup = popup,
            Kind = settings ? PageKind.Settings : input == null && !popup ? PageKind.Start : PageKind.Web,
        };
        if (settings) tab.Item.Title = "Ustawienia";

        var at = afterCurrent && _current != null ? _tabs.IndexOf(_current) + 1 : _tabs.Count;
        _tabs.Insert(at, tab);
        _content.Controls.Add(tab.View);
        _tabStrip.Insert(at, tab.Item);
        SelectTab(at);

        tab.InitTask = InitTabAsync(tab);
        return tab;
    }

    private void SelectTab(int index)
    {
        if (index < 0 || index >= _tabs.Count) return;
        var next = _tabs[index];

        if (_current != null && _current != next)
        {
            _current.View.Visible = false;
            SetMemoryLevel(_current, false);
            PostAnim(_current, false);
        }
        _current = next;
        next.View.Visible = true;
        SetMemoryLevel(next, true);
        PostAnim(next, WindowState != FormWindowState.Minimized);
        _tabStrip.SelectedIndex = index;
        UpdateUi();

        if (next.Ready && !next.IsStart) next.View.Focus();
        else if (next.Ready && next.IsStart) FocusAddress();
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

        if (tab.Kind == PageKind.Web && IsWeb(tab.Url)) _closedUrls.Push(tab.Url);

        var wasCurrent = tab == _current;
        tab.Closed = true;
        _tabs.RemoveAt(index);
        _tabStrip.RemoveAt(index);
        _content.Controls.Remove(tab.View);
        tab.Item.Icon?.Dispose();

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
        foreach (var tab in _tabs.Where(t => t != keep).ToList()) CloseTab(tab);
    }

    private void ReopenClosed()
    {
        if (_closedUrls.Count > 0) AddTab(_closedUrls.Pop(), false);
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
        menu.Items.Add(MenuEntry("Nowa karta", () => AddTab(null, false), "Ctrl+T", IconKind.Plus));
        menu.Items.Add(MenuEntry("Duplikuj kartę", () => { if (tab.Kind == PageKind.Web && IsWeb(tab.Url)) AddTab(tab.Url, true); }, null, IconKind.Copy));
        menu.Items.Add(MenuEntry("Odśwież", () => tab.Core?.Reload(), null, IconKind.Reload));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(MenuEntry("Zamknij kartę", () => CloseTab(tab), "Ctrl+W", IconKind.Close));
        menu.Items.Add(MenuEntry("Zamknij pozostałe karty", () => CloseOthers(tab), null, IconKind.Close));
        menu.Show(screen);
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
            await tab.View.EnsureCoreWebView2Async(env);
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
                MessageBox.Show(this, "Nie udało się uruchomić silnika przeglądarki:\n" + ex.Message,
                    AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            return false;
        }

        if (tab.Closed || tab.Core == null) return false;
        ConfigureTab(tab, tab.Core);

        if (!tab.IsPopup)
        {
            if (tab.IsSettings) ShowSettingsPage(tab);
            else if (tab.PendingUrl != null) NavigateTab(tab, tab.PendingUrl);
            else ShowStartPage(tab);
        }

        tab.Ready = true;
        SetMemoryLevel(tab, tab == _current);
        if (tab == _current && tab.IsStart) FocusAddress();
        return true;
    }

    private void ShowRuntimeMissing()
    {
        if (_runtimeWarningShown) return;
        _runtimeWarningShown = true;

        var answer = MessageBox.Show(this,
            "Do działania Breezy Browser potrzebny jest składnik Microsoft Edge WebView2 Runtime.\n\n" +
            "Czy otworzyć stronę pobierania?",
            AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        if (answer == DialogResult.Yes)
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
            tab.Kind = tab.PendingKind ?? PageKind.Web;
            tab.PendingKind = null;
            tab.Item.Loading = true;
            tab.Blocked = 0;
            _tabStrip.Touch();
            if (tab == _current) UpdateUi();
        };

        core.NavigationCompleted += (_, e) =>
        {
            tab.Item.Loading = false;
            _tabStrip.Touch();
            var source = core.Source ?? "";
            tab.Url = source;
            if (e.IsSuccess && IsWeb(source)) _history.Visit(source, core.DocumentTitle);
            if (tab == _current) UpdateUi();
        };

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
            if (tab.Kind == PageKind.Web && IsWeb(tab.Url)) _history.UpdateTitle(tab.Url, tab.Title);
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

            if (msg.StartsWith("key:", StringComparison.Ordinal))
            {
                HandleShortcut(msg[4..]);
            }
            else if (msg.StartsWith("go:", StringComparison.Ordinal))
            {
                // "go:<token>:<tekst>" – token ma tylko nasza strona startowa (zwykła strona internetowa go nie zna)
                var rest = msg[3..];
                var colon = rest.IndexOf(':');
                if (colon > 0 && rest[..colon] == PageToken.Value && !tab.Closed)
                    NavigateTo(rest[(colon + 1)..], tab);
            }
            else if (msg.StartsWith("{", StringComparison.Ordinal))
            {
                HandleSettingsMessage(tab, msg);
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
            if (!_adBlock.ShouldBlock(e.Request.Uri, e.ResourceContext)) return;
            e.Response = core.Environment.CreateWebResourceResponse(null!, 403, "Blocked", "");
            tab.Blocked++;
        };

        _ = core.AddScriptToExecuteOnDocumentCreatedAsync(KeyScript);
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
            var bmp = new Bitmap(32, 32);
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(raw, 0, 0, 32, 32);
            }
            SetTabIcon(tab, bmp);
        }
        catch
        {
            // brak ikony strony to nie błąd
        }
    }

    private void SetTabIcon(BrowserTab tab, Image? icon)
    {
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
            PageKind.Start => "Nowa karta",
            _ => !string.IsNullOrWhiteSpace(tab.Title) ? tab.Title : string.IsNullOrEmpty(tab.Url) ? "Nowa karta" : tab.Url,
        };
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
        tab.Core.NavigateToString(StartPage.Build(_settings, _bookmarks));
        UpdateTabItem(tab);
        if (tab == _current) UpdateUi();
    }

    private void ShowSettingsPage(BrowserTab tab)
    {
        if (tab.Core == null) return;
        tab.Kind = PageKind.Settings;
        tab.PendingKind = PageKind.Settings;
        tab.Title = "Ustawienia";
        tab.Core.NavigateToString(SettingsPage.Build(_settings, _theme));
        UpdateTabItem(tab);
        if (tab == _current) UpdateUi();
    }

    private void RefreshStartPages()
    {
        foreach (var tab in _tabs.Where(t => t.IsStart && t.Core != null)) ShowStartPage(tab);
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
            MessageBox.Show(this, "Tłumaczenie działa na stronach internetowych (http/https).", AppInfo.Name,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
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
            box.Text = tab.Kind == PageKind.Settings ? "breezy://ustawienia"
                : tab.Kind == PageKind.Start || string.IsNullOrEmpty(url) || url == "about:blank" ||
                  url.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ? "" : url;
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
        Text = string.IsNullOrWhiteSpace(title) ? AppInfo.Name : $"{title} – {AppInfo.Name}";
    }

    private void OnSecondTick()
    {
        UpdateShield();

        _tickCount++;
        if (_tickCount % 10 == 0) _history.Flush();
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
        }
        UpdateStar();
    }

    private void ToggleAdBlock()
    {
        _settings.BlockAds = !_settings.BlockAds;
        _settings.Save();
        UpdateShield();
        SyncSettingsTabs();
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
        form.Location = new Point(Math.Max(Left, Right - form.Width - 24), Top + 100);
        form.FormClosed += (_, _) => _downloadsForm = null;
        _downloadsForm = form;
        form.Show(this);
    }

    private async Task ClearDataAsync(ClearOptions options)
    {
        if (options.History) _history.Clear();
        if (options.Downloads) _downloads.ClearFinished();

        var kinds = default(CoreWebView2BrowsingDataKinds);
        if (options.Cookies)
            kinds |= CoreWebView2BrowsingDataKinds.Cookies | CoreWebView2BrowsingDataKinds.LocalStorage |
                     CoreWebView2BrowsingDataKinds.IndexedDb;
        if (options.Cache) kinds |= CoreWebView2BrowsingDataKinds.DiskCache;
        if (options.Passwords)
            kinds |= CoreWebView2BrowsingDataKinds.PasswordAutosave | CoreWebView2BrowsingDataKinds.GeneralAutofill;

        var core = _tabs.Select(t => t.Core).FirstOrDefault(c => c != null);
        if (kinds != default && core != null) await core.Profile.ClearBrowsingDataAsync(kinds);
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
        var menu = NewMenu();
        menu.Items.Add(MenuEntry("Nowa karta", () => AddTab(null, false), "Ctrl+T", IconKind.Plus));
        menu.Items.Add(MenuEntry("Otwórz ponownie zamkniętą kartę", ReopenClosed, "Ctrl+Shift+T", IconKind.Reload));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(MenuEntry("Dodaj stronę do zakładek", ToggleBookmark, "Ctrl+D", IconKind.Bookmark));
        menu.Items.Add(MenuEntry("Pasek zakładek", ToggleBookmarksBar, null, IconKind.Bookmark, _settings.ShowBookmarksBar));
        menu.Items.Add(MenuEntry("Historia", ShowHistory, "Ctrl+H", IconKind.History));
        menu.Items.Add(MenuEntry("Pobrane", () => ShowDownloads(false), "Ctrl+J", IconKind.Download));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(MenuEntry("Przetłumacz stronę", TranslatePage, null, IconKind.Globe));
        menu.Items.Add(MenuEntry("Otwórz plik (PDF, HTML)…", OpenFile, "Ctrl+O", IconKind.Folder));
        menu.Items.Add(MenuEntry("Drukuj…", () => { _ = Current?.Core?.ExecuteScriptAsync("window.print()"); }, null, IconKind.Print));
        menu.Items.Add(MenuEntry("Narzędzia deweloperskie", () => Current?.Core?.OpenDevToolsWindow(), "F12", IconKind.Code));
        menu.Items.Add(new ToolStripSeparator());

        var themes = SubMenu("Motyw", IconKind.Theme);
        foreach (var theme in Theme.All)
        {
            var t = theme;
            themes.DropDownItems.Add(MenuEntry(t.Name, () => SetTheme(t), null, IconKind.None, t.Name == _theme.Name));
        }
        menu.Items.Add(themes);

        menu.Items.Add(MenuEntry("Pełny ekran", () => SetFullscreen(!_fullscreen), "F11", IconKind.Fullscreen));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(MenuEntry("Ustawienia", OpenSettings, "Ctrl+,", IconKind.Gear));
        menu.Items.Add(MenuEntry("O programie " + AppInfo.Name, ShowAbout, null, IconKind.Info));

        menu.Show(_toolbar.Menu, new Point(_toolbar.Menu.Width, _toolbar.Menu.Height), ToolStripDropDownDirection.BelowLeft);
    }

    private void ShowProfileMenu()
    {
        var menu = NewMenu();
        foreach (var name in Profiles.All())
        {
            var n = name;
            var isCurrent = n == Profiles.Current;
            menu.Items.Add(MenuEntry(n, () =>
            {
                if (!isCurrent) Profiles.Launch(n);
            }, null, IconKind.None, isCurrent));
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(MenuEntry("Nowy profil…", () =>
        {
            var name = Prompt.Show(this, _theme, "Nowy profil",
                "Nazwa profilu (osobne zakładki, historia, hasła i ciasteczka):");
            if (name != null) Profiles.Launch(name);
        }, null, IconKind.Plus));
        menu.Items.Add(MenuEntry("Ustawienia", OpenSettings, "Ctrl+,", IconKind.Gear));
        menu.Show(_toolbar.Profile, new Point(_toolbar.Profile.Width, _toolbar.Profile.Height), ToolStripDropDownDirection.BelowLeft);
    }

    private void ToggleBookmarksBar()
    {
        _settings.ShowBookmarksBar = !_settings.ShowBookmarksBar;
        _settings.Save();
        _bookmarkBar.Visible = _settings.ShowBookmarksBar;
        UpdateBackdrop();
        SyncSettingsTabs();
    }

    private void SetTheme(Theme theme)
    {
        _settings.Theme = theme.Name;
        _settings.Save();
        ApplyTheme(ResolveTheme());
        RefreshStartPages();
        SyncSettingsTabs();
    }

    private void ShowAbout()
    {
        MessageBox.Show(this,
            $"{AppInfo.Name} {AppInfo.Version}\n\nProfil: {Profiles.Current}\nSilnik: Chromium (Microsoft Edge WebView2)\n\n" +
            "Blokada reklam używa podstawowej listy domen reklamowych i trackerów.",
            "O programie", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
    private void OpenSettings()
    {
        var existing = _tabs.FirstOrDefault(t => t.IsSettings && !t.Closed);
        if (existing != null)
        {
            SelectTab(_tabs.IndexOf(existing));
            return;
        }
        AddTab(null, true, settings: true);
    }

    /// <summary>Stosuje bieżące ustawienia w całym oknie (motyw, rogi, paski, strona startowa).</summary>
    private void ApplyAllSettings()
    {
        Gfx.Roundness = Gfx.RoundnessFor(_settings.CornerRadius);
        ApplyTheme(ResolveTheme());

        _bookmarkBar.Visible = _settings.ShowBookmarksBar && !_fullscreen;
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
                var json = "{\"t\":\"state\",\"s\":" + SettingsPage.StateJson(_settings, _theme, errorKey, errorMessage) + "}";
                tab.Core!.PostWebMessageAsJson(json);
            }
            catch
            {
                // strona jeszcze się ładuje
            }
        }
    }

    private void HandleSettingsMessage(BrowserTab tab, string json)
    {
        if (!tab.IsSettings || tab.Closed) return;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return;
            if (!root.TryGetProperty("tok", out var tok) || tok.GetString() != PageToken.Value) return;
            if (!root.TryGetProperty("t", out var type)) return;

            switch (type.GetString())
            {
                case "set" when root.TryGetProperty("k", out var key) && root.TryGetProperty("v", out var value):
                    ApplySetting(key.GetString() ?? "", value);
                    break;
                case "action" when root.TryGetProperty("a", out var action):
                {
                    var name = action.GetString() ?? "";
                    BeginInvoke(new Action(() => RunSettingsAction(name))); // okna dialogowe poza obsługą zdarzenia strony
                    break;
                }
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
                if (wall is "breezy" or "zmierzch" or "las" or "grafit" or "poranek") _settings.Wallpaper = wall;
                else if (wall == "photo" && StartPage.WallpaperFile() != null) _settings.Wallpaper = "photo";
                break;
            }
            case "AnimatedBackground": _settings.AnimatedBackground = value.GetBoolean(); break;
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
                var name = Prompt.Show(this, _theme, "Nowy profil",
                    "Nazwa profilu (osobne zakładki, historia, hasła i ciasteczka):");
                if (name != null) Profiles.Launch(name);
                break;
            }
            case "clearData": _ = ClearDataFromSettingsAsync(); break;
            case "openData":
                try
                {
                    Directory.CreateDirectory(Profiles.Root);
                    Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Profiles.Root}\"") { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Nie udało się otworzyć folderu: " + ex.Message, AppInfo.Name,
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
            MessageBox.Show(this, "Nie udało się użyć zdjęcia: " + error, AppInfo.Name,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _settings.Wallpaper = "photo";
        _settings.Save();
        ApplyAllSettings();
        SyncSettingsTabs();
    }

    private async Task ClearDataFromSettingsAsync()
    {
        try
        {
            using var dialog = new ClearDataForm(_theme);
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            await ClearDataAsync(dialog.Options);
            MessageBox.Show(this, "Wybrane dane zostały wyczyszczone.", AppInfo.Name,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Nie udało się wyczyścić danych: " + ex.Message, AppInfo.Name,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    // ======================================================================
    //  Skróty klawiszowe
    // ======================================================================

    private bool HandleShortcut(string combo)
    {
        // ten sam skrót może dotrzeć dwiema drogami (strona i okno) – wykonujemy go raz
        var now = Environment.TickCount64;
        if (combo == _lastCombo && now - _lastComboAt < 180) return true;
        _lastCombo = combo;
        _lastComboAt = now;

        switch (combo)
        {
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
            case "ctrl+,": OpenSettings(); return true;
            case "f11": SetFullscreen(!_fullscreen); return true;
            case "f5":
            case "ctrl+r": Current?.Core?.Reload(); return true;
            case "alt+left": { var c = Current?.Core; if (c?.CanGoBack == true) c.GoBack(); return true; }
            case "alt+right": { var c = Current?.Core; if (c?.CanGoForward == true) c.GoForward(); return true; }
            case "alt+home": GoHome(); return true;
            default: return false;
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        string? combo = keyData switch
        {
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
            Keys.Control | Keys.Oemcomma => "ctrl+,",
            Keys.F11 => "f11",
            Keys.F5 => "f5",
            Keys.Control | Keys.R => "ctrl+r",
            Keys.Alt | Keys.Left => "alt+left",
            Keys.Alt | Keys.Right => "alt+right",
            Keys.Alt | Keys.Home => "alt+home",
            _ => null,
        };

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

        try
        {
            if (on)
            {
                _savedState = WindowState;
                _savedBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                _savedStyle = GetWindowLongPtr(Handle, GwlStyle).ToInt64();

                _tabStrip.Visible = false;
                _toolbar.Visible = false;
                _bookmarkBar.Visible = false;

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

                _tabStrip.Visible = true;
                _toolbar.Visible = true;
                _bookmarkBar.Visible = _settings.ShowBookmarksBar;
            }
        }
        catch
        {
            // w razie problemu zostajemy w zwykłym oknie
            _fullscreen = false;
            _tabStrip.Visible = true;
            _toolbar.Visible = true;
            _bookmarkBar.Visible = _settings.ShowBookmarksBar;
        }

        UpdateBackdrop();
    }
}
