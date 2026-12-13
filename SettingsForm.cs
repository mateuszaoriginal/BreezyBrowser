namespace WindBrowser;

/// <summary>
/// Okno ustawień z sekcjami: Wygląd, Start, Wyszukiwanie, Karty i pasek, Ogólne.
/// Po lewej lista sekcji, po prawej ich zawartość. "Zapisz" sprawdza dane i zamyka okno,
/// a MainForm po zamknięciu zapisuje plik i odświeża wygląd.
/// </summary>
internal sealed class SettingsForm : Form
{
    private sealed record Choice(string Code, string Name)
    {
        public override string ToString() => Name;
    }

    private static readonly Choice[] Languages =
    {
        new("pl", "polski"), new("en", "angielski"), new("de", "niemiecki"), new("es", "hiszpański"),
        new("fr", "francuski"), new("it", "włoski"), new("uk", "ukraiński"), new("cs", "czeski"), new("ru", "rosyjski"),
    };

    private static readonly Choice[] Wallpapers =
    {
        new("breezy", "Breezy (domyślna)"), new("zmierzch", "Zmierzch"), new("las", "Las"),
        new("grafit", "Grafit"), new("poranek", "Poranek (jasna)"), new("photo", "Własne zdjęcie"),
    };

    private static readonly Choice[] Corners =
    {
        new("small", "Małe"), new("medium", "Średnie"), new("full", "Pełne (okrągłe)"),
    };

    private static readonly Choice[] Sides =
    {
        new("right", "Po prawej (domyślnie)"), new("left", "Po lewej"),
    };

    private readonly AppSettings _settings;
    private readonly Theme _theme;
    private readonly Func<ClearOptions, Task> _clearData;

    private readonly List<Panel> _pages = new();
    private readonly List<Button> _navButtons = new();

    // Wygląd
    private readonly ComboBox _themeBox = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _wallpaper = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Button _pickPhoto = new() { Text = "Wybierz zdjęcie…" };
    private readonly Label _photoInfo = new() { AutoSize = true };
    private readonly Panel _swatch = new() { BorderStyle = BorderStyle.FixedSingle };
    private readonly Button _pickAccent = new() { Text = "Wybierz kolor…" };
    private readonly Button _resetAccent = new() { Text = "Domyślny" };
    private readonly ComboBox _corners = new() { DropDownStyle = ComboBoxStyle.DropDownList };

    // Start
    private readonly CheckBox _showSearch = new() { Text = "Pokaż duże pole wyszukiwania na stronie startowej", AutoSize = true };
    private readonly TextBox _home = new() { PlaceholderText = "Puste = strona startowa Breezy" };
    private readonly TextBox _city = new() { PlaceholderText = "np. Warszawa" };
    private readonly CheckBox _use24 = new() { Text = "Zegar na stronie startowej: format 24-godzinny", AutoSize = true };

    // Wyszukiwanie
    private readonly ComboBox _engine = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly TextBox _customUrl = new() { PlaceholderText = "https://example.com/search?q={query}" };
    private readonly Label _customHint = new() { AutoSize = true };

    // Karty i pasek
    private readonly CheckBox _bookmarks = new() { Text = "Pokaż pasek zakładek pod paskiem adresu", AutoSize = true };
    private readonly ComboBox _profileSide = new() { DropDownStyle = ComboBoxStyle.DropDownList };

    // Ogólne
    private readonly CheckBox _block = new() { Text = "Blokuj reklamy i trackery", AutoSize = true };
    private readonly ComboBox _lang = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly TextBox _folder = new() { PlaceholderText = "Puste = folder Pobrane" };
    private readonly Button _clearButton = new() { Text = "Wyczyść dane przeglądania…" };

    private string _accent;
    private string? _pendingPhoto;
    private string _lastWallpaper;
    private Panel _content = null!;

    public SettingsForm(AppSettings settings, Theme theme, Func<ClearOptions, Task> clearData)
    {
        _settings = settings;
        _theme = theme;
        _clearData = clearData;
        _accent = settings.AccentColor;
        _lastWallpaper = settings.Wallpaper;

        Text = "Ustawienia – " + AppInfo.Name;
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9.5f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(760, 560);

        BuildLayout();
        BuildAppearance();
        BuildStart();
        BuildSearch();
        BuildTabs();
        BuildGeneral();
        LoadValues();

        Skin.Apply(this, theme);
        StyleChrome();
        ShowPage(0);
    }

    // ---------- układ okna ----------

    private void BuildLayout()
    {
        var names = new[] { "Wygląd", "Start", "Wyszukiwanie", "Karty i pasek", "Ogólne" };
        var nav = new Panel { Location = new Point(0, 0), Size = new Size(190, 560) };
        var title = new Label { Text = "Ustawienia", Font = new Font("Segoe UI Semibold", 13f), Location = new Point(20, 18), AutoSize = true };
        nav.Controls.Add(title);

        for (var i = 0; i < names.Length; i++)
        {
            var index = i;
            var button = new Button
            {
                Text = "   " + names[i],
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(12, 66 + i * 44),
                Size = new Size(166, 38),
            };
            button.Click += (_, _) => ShowPage(index);
            nav.Controls.Add(button);
            _navButtons.Add(button);
        }
        Controls.Add(nav);

        _content = new Panel { Location = new Point(190, 0), Size = new Size(570, 500) };
        Controls.Add(_content);

        var ok = new Button { Text = "Zapisz", Location = new Point(560, 512), Size = new Size(94, 34) };
        ok.Click += (_, _) =>
        {
            if (!Apply()) return;
            DialogResult = DialogResult.OK;
        };
        var cancel = new Button { Text = "Anuluj", DialogResult = DialogResult.Cancel, Location = new Point(660, 512), Size = new Size(84, 34) };
        Controls.Add(ok);
        Controls.Add(cancel);
        AcceptButton = ok;
        CancelButton = cancel;

        for (var i = 0; i < names.Length; i++)
        {
            var page = new Panel { Location = new Point(0, 0), Size = new Size(570, 500), Visible = false };
            _content.Controls.Add(page);
            _pages.Add(page);
        }
    }

    private void ShowPage(int index)
    {
        for (var i = 0; i < _pages.Count; i++) _pages[i].Visible = i == index;
        for (var i = 0; i < _navButtons.Count; i++)
        {
            _navButtons[i].BackColor = i == index ? _theme.MenuHover : _theme.PageBack;
            _navButtons[i].FlatAppearance.BorderColor = i == index ? _theme.Accent : _theme.PageBack;
        }
    }

    /// <summary>Po nałożeniu motywu: lewa lista, podgląd koloru i szare podpisy.</summary>
    private void StyleChrome()
    {
        var nav = Controls.OfType<Panel>().First();
        nav.BackColor = _theme.Menu;
        foreach (var b in _navButtons)
        {
            b.FlatAppearance.MouseOverBackColor = _theme.MenuHover;
            b.FlatAppearance.BorderSize = 1;
        }
        foreach (var l in nav.Controls.OfType<Label>()) l.BackColor = _theme.Menu;
        foreach (var label in new[] { _photoInfo, _customHint }) label.ForeColor = _theme.TextDim;
        foreach (var dim in _dimLabels) dim.ForeColor = _theme.TextDim;
        UpdateSwatch();
    }

    private readonly List<Label> _dimLabels = new();

    private int _y;
    private Panel _page = null!;

    private void BeginPage(int index, string heading)
    {
        _page = _pages[index];
        _y = 24;
        _page.Controls.Add(new Label { Text = heading, Font = new Font("Segoe UI Semibold", 13f), Location = new Point(24, _y), AutoSize = true });
        _y += 48;
    }

    private void Row(string label, Control field, int width = 320)
    {
        _page.Controls.Add(new Label { Text = label, Location = new Point(24, _y + 4), AutoSize = true });
        field.SetBounds(200, _y, width, 28);
        _page.Controls.Add(field);
        _y += 42;
    }

    private void Check(CheckBox box)
    {
        box.Location = new Point(24, _y);
        _page.Controls.Add(box);
        _y += 34;
    }

    private Label Note(string text, int x = 24, int width = 510)
    {
        var note = new Label { Text = text, Location = new Point(x, _y), Size = new Size(width, 40), AutoSize = false };
        _page.Controls.Add(note);
        _dimLabels.Add(note);
        _y += 44;
        return note;
    }

    // ---------- sekcje ----------

    private void BuildAppearance()
    {
        BeginPage(0, "Wygląd");

        _themeBox.Items.AddRange(Theme.All.Select(t => (object)t.Name).ToArray());
        Row("Motyw", _themeBox);

        _wallpaper.Items.AddRange(Wallpapers.Cast<object>().ToArray());
        _wallpaper.SelectedIndexChanged += (_, _) => WallpaperChanged();
        Row("Tapeta strony startowej", _wallpaper);

        _pickPhoto.SetBounds(200, _y - 6, 150, 30);
        _pickPhoto.Click += (_, _) => PickPhoto();
        _page.Controls.Add(_pickPhoto);
        _photoInfo.Location = new Point(360, _y - 1);
        _page.Controls.Add(_photoInfo);
        _y += 40;

        _swatch.SetBounds(200, _y, 28, 28);
        _pickAccent.SetBounds(238, _y - 1, 130, 30);
        _resetAccent.SetBounds(376, _y - 1, 100, 30);
        _pickAccent.Click += (_, _) => PickAccent();
        _resetAccent.Click += (_, _) =>
        {
            _accent = "";
            UpdateSwatch();
        };
        _page.Controls.Add(new Label { Text = "Kolor akcentu", Location = new Point(24, _y + 4), AutoSize = true });
        _page.Controls.Add(_swatch);
        _page.Controls.Add(_pickAccent);
        _page.Controls.Add(_resetAccent);
        _y += 42;

        _corners.Items.AddRange(Corners.Cast<object>().ToArray());
        Row("Zaokrąglenie rogów", _corners);

        Note("Tapeta i kolor akcentu działają na stronie startowej oraz w paskach przeglądarki. " +
             "Własne zdjęcie jest kopiowane do folderu programu – oryginał zostaje na swoim miejscu.");
    }

    private void BuildStart()
    {
        BeginPage(1, "Start");
        Check(_showSearch);
        _y += 6;
        Row("Strona startowa", _home);
        Row("Miasto (pogoda)", _city);
        Check(_use24);
        Note("Puste pole „Strona startowa” oznacza wbudowaną stronę Breezy z zegarem, pogodą i kalendarzem.");
    }

    private void BuildSearch()
    {
        BeginPage(2, "Wyszukiwanie");

        _engine.Items.AddRange(AppSettings.Engines.Keys.Cast<object>().ToArray());
        _engine.Items.Add(AppSettings.CustomEngineName);
        _engine.SelectedIndexChanged += (_, _) => EngineChanged();
        Row("Wyszukiwarka", _engine);
        Row("Własny adres", _customUrl);
        _customHint.Text = "Wpisz adres z {query} w miejscu szukanej frazy, np. https://example.com/search?q={query}";
        _customHint.Location = new Point(24, _y - 8);
        _customHint.MaximumSize = new Size(510, 0);
        _page.Controls.Add(_customHint);
        _y += 52;
        Note("Z tej wyszukiwarki korzystają: pole na stronie startowej, pasek adresu i wyszukiwanie z menu prawego przycisku.");
    }

    private void BuildTabs()
    {
        BeginPage(3, "Karty i pasek");
        Check(_bookmarks);
        _y += 6;
        _profileSide.Items.AddRange(Sides.Cast<object>().ToArray());
        Row("Przycisk profilu", _profileSide);
        Note("Przycisk profilu (kółko z literą) może stać na początku albo na końcu paska narzędzi. " +
             "Pasek adresu zawsze zostaje na środku okna.");
    }

    private void BuildGeneral()
    {
        BeginPage(4, "Ogólne");
        Check(_block);
        _y += 6;

        _lang.Items.AddRange(Languages.Cast<object>().ToArray());
        Row("Tłumacz strony na", _lang);

        _page.Controls.Add(new Label { Text = "Folder pobierania", Location = new Point(24, _y + 4), AutoSize = true });
        _folder.SetBounds(200, _y, 276, 28);
        _page.Controls.Add(_folder);
        var browse = new Button { Text = "…", Location = new Point(480, _y - 1), Size = new Size(40, 30) };
        browse.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog { Description = "Wybierz folder, do którego trafią pobrane pliki" };
            if (dialog.ShowDialog(this) == DialogResult.OK) _folder.Text = dialog.SelectedPath;
        };
        _page.Controls.Add(browse);
        _y += 46;

        _page.Controls.Add(new Label { Text = "Profil", Location = new Point(24, _y + 6), AutoSize = true });
        _page.Controls.Add(new Label { Text = Profiles.Current, Location = new Point(200, _y + 6), AutoSize = true, Font = new Font("Segoe UI Semibold", 9.5f) });
        var newProfile = new Button { Text = "Nowy profil…", Location = new Point(380, _y), Size = new Size(140, 30) };
        newProfile.Click += (_, _) => NewProfile();
        _page.Controls.Add(newProfile);
        _y += 44;

        _clearButton.SetBounds(24, _y, 260, 34);
        _clearButton.Click += async (_, _) => await ClearDataAsync();
        _page.Controls.Add(_clearButton);
        var openFolder = new Button { Text = "Otwórz folder danych", Location = new Point(294, _y), Size = new Size(226, 34) };
        openFolder.Click += (_, _) => OpenDataFolder();
        _page.Controls.Add(openFolder);
        _y += 54;

        var about = new Label
        {
            Text = $"{AppInfo.Name} {AppInfo.Version}\nSilnik: Chromium (Microsoft Edge WebView2)\nDane: {Profiles.Root}",
            Location = new Point(24, _y),
            Size = new Size(510, 66),
            AutoSize = false,
        };
        _page.Controls.Add(about);
        _dimLabels.Add(about);
    }

    // ---------- wartości ----------

    private void LoadValues()
    {
        _themeBox.SelectedItem = Theme.ByName(_settings.Theme).Name;
        _wallpaper.SelectedItem = Wallpapers.FirstOrDefault(w => w.Code == _settings.Wallpaper) ?? Wallpapers[0];
        _corners.SelectedItem = Corners.FirstOrDefault(c => c.Code == _settings.CornerRadius) ?? Corners[2];

        _showSearch.Checked = _settings.ShowSearchOnStart;
        _home.Text = _settings.HomePage == AppSettings.StartPageToken ? "" : _settings.HomePage;
        _city.Text = _settings.City;
        _use24.Checked = _settings.Use24HourClock;

        _engine.SelectedItem = _settings.SearchEngine;
        if (_engine.SelectedIndex < 0) _engine.SelectedIndex = 0;
        _customUrl.Text = _settings.CustomSearchUrl;
        EngineChanged();

        _bookmarks.Checked = _settings.ShowBookmarksBar;
        _profileSide.SelectedItem = Sides.FirstOrDefault(s => s.Code == _settings.ProfileButtonSide) ?? Sides[0];

        _block.Checked = _settings.BlockAds;
        _lang.SelectedItem = Languages.FirstOrDefault(l => l.Code == _settings.TranslateTo) ?? Languages[0];
        _folder.Text = _settings.DownloadFolder;

        UpdatePhotoInfo();
    }

    private void EngineChanged()
    {
        var custom = _engine.SelectedItem?.ToString() == AppSettings.CustomEngineName;
        _customUrl.Enabled = custom;
        _customHint.Visible = custom;
    }

    private string SelectedWallpaper => (_wallpaper.SelectedItem as Choice)?.Code ?? "breezy";

    private void WallpaperChanged()
    {
        if (SelectedWallpaper == "photo" && _pendingPhoto == null && StartPage.WallpaperFile() == null)
        {
            // własne zdjęcie bez zdjęcia nie ma sensu – od razu pytamy o plik
            if (!PickPhoto())
            {
                _wallpaper.SelectedItem = Wallpapers.First(w => w.Code == _lastWallpaper);
                return;
            }
        }
        _lastWallpaper = SelectedWallpaper;
        UpdatePhotoInfo();
    }

    private bool PickPhoto()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Wybierz zdjęcie na tapetę",
            Filter = "Zdjęcia|*.jpg;*.jpeg;*.png;*.webp;*.bmp|Wszystkie pliki|*.*",
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return false;

        var ext = Path.GetExtension(dialog.FileName).ToLowerInvariant();
        if (ext is not (".jpg" or ".jpeg" or ".png" or ".webp" or ".bmp"))
        {
            MessageBox.Show(this, "Obsługiwane formaty: JPG, PNG, WEBP i BMP.", AppInfo.Name,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }

        _pendingPhoto = dialog.FileName;
        _wallpaper.SelectedItem = Wallpapers.First(w => w.Code == "photo");
        _lastWallpaper = "photo";
        UpdatePhotoInfo();
        return true;
    }

    private void UpdatePhotoInfo()
    {
        _photoInfo.Text = _pendingPhoto != null
            ? Path.GetFileName(_pendingPhoto)
            : SelectedWallpaper == "photo" && StartPage.WallpaperFile() != null ? "zapisane zdjęcie" : "";
        if (_photoInfo.Text.Length > 26) _photoInfo.Text = _photoInfo.Text[..23] + "…";
    }

    private void PickAccent()
    {
        using var dialog = new ColorDialog { FullOpen = true, AnyColor = true };
        if (AppSettings.TryParseHex(_accent, out var current)) dialog.Color = current;
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        _accent = AppSettings.ToHex(dialog.Color);
        UpdateSwatch();
    }

    private void UpdateSwatch() =>
        _swatch.BackColor = AppSettings.TryParseHex(_accent, out var c) ? c : _theme.Accent;

    private void NewProfile()
    {
        var name = Prompt.Show(this, _theme, "Nowy profil", "Nazwa nowego profilu:");
        if (name == null) return;
        try
        {
            Profiles.Launch(name);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Nie udało się uruchomić profilu: " + ex.Message, AppInfo.Name,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void OpenDataFolder()
    {
        try
        {
            Directory.CreateDirectory(Profiles.Root);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{Profiles.Root}\"")
            {
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Nie udało się otworzyć folderu: " + ex.Message, AppInfo.Name,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    /// <summary>Sprawdza pola i zapisuje wartości do ustawień. Zwraca false, gdy coś jest źle (okno zostaje otwarte).</summary>
    private bool Apply()
    {
        var engine = _engine.SelectedItem?.ToString() ?? "Google";
        var customUrl = _customUrl.Text.Trim();
        if (engine == AppSettings.CustomEngineName && !AppSettings.IsValidCustomUrl(customUrl))
        {
            ShowPage(2);
            MessageBox.Show(this,
                "Własny adres wyszukiwarki musi zaczynać się od https:// i zawierać {query}, np.\nhttps://example.com/search?q={query}",
                AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
            _customUrl.Focus();
            return false;
        }

        var wallpaper = SelectedWallpaper;
        if (wallpaper == "photo")
        {
            if (_pendingPhoto != null)
            {
                if (!StartPage.ImportWallpaper(_pendingPhoto, out var error))
                {
                    ShowPage(0);
                    MessageBox.Show(this, "Nie udało się użyć zdjęcia: " + error, AppInfo.Name,
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return false;
                }
            }
            else if (StartPage.WallpaperFile() == null)
            {
                wallpaper = "breezy";
            }
        }

        _settings.Theme = _themeBox.SelectedItem?.ToString() ?? Theme.Windy.Name;
        _settings.Wallpaper = wallpaper;
        _settings.AccentColor = _accent;
        _settings.CornerRadius = (_corners.SelectedItem as Choice)?.Code ?? "full";

        _settings.ShowSearchOnStart = _showSearch.Checked;
        var home = _home.Text.Trim();
        if (home.Length == 0)
            home = AppSettings.StartPageToken;
        else if (!home.Contains("://") && !home.StartsWith("about:", StringComparison.OrdinalIgnoreCase))
            home = "https://" + home;
        _settings.HomePage = home;
        _settings.City = string.IsNullOrWhiteSpace(_city.Text) ? "Warszawa" : _city.Text.Trim();
        _settings.Use24HourClock = _use24.Checked;

        _settings.SearchEngine = engine;
        _settings.CustomSearchUrl = customUrl;

        _settings.ShowBookmarksBar = _bookmarks.Checked;
        _settings.ProfileButtonSide = (_profileSide.SelectedItem as Choice)?.Code ?? "right";

        _settings.BlockAds = _block.Checked;
        _settings.TranslateTo = (_lang.SelectedItem as Choice)?.Code ?? "pl";
        _settings.DownloadFolder = _folder.Text.Trim();
        return true;
    }

    private async Task ClearDataAsync()
    {
        using var dialog = new ClearDataForm(_theme);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        _clearButton.Enabled = false;
        try
        {
            await _clearData(dialog.Options);
            MessageBox.Show(this, "Wybrane dane zostały wyczyszczone.", AppInfo.Name,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Nie udało się wyczyścić danych: " + ex.Message, AppInfo.Name,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _clearButton.Enabled = true;
        }
    }
}
