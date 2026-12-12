namespace WindBrowser;

/// <summary>Okno ustawień: motyw, wyszukiwarka, strona startowa, pogoda, tłumaczenie, pobieranie, dane.</summary>
internal sealed class SettingsForm : Form
{
    private sealed record Lang(string Code, string Name)
    {
        public override string ToString() => Name;
    }

    private static readonly Lang[] Languages =
    {
        new("pl", "polski"), new("en", "angielski"), new("de", "niemiecki"), new("es", "hiszpański"),
        new("fr", "francuski"), new("it", "włoski"), new("uk", "ukraiński"), new("cs", "czeski"), new("ru", "rosyjski"),
    };

    private readonly AppSettings _settings;
    private readonly Theme _theme;
    private readonly Func<ClearOptions, Task> _clearData;

    private readonly ComboBox _themeBox = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _engine = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly TextBox _home = new() { PlaceholderText = "Puste = strona startowa Wind" };
    private readonly TextBox _city = new() { PlaceholderText = "np. Warszawa" };
    private readonly ComboBox _lang = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly TextBox _folder = new() { PlaceholderText = "Puste = folder Pobrane" };
    private readonly CheckBox _block = new() { Text = "Blokuj reklamy i trackery", AutoSize = true };
    private readonly CheckBox _bookmarks = new() { Text = "Pokaż pasek zakładek", AutoSize = true };
    private readonly CheckBox _clock = new() { Text = "Pokaż zegar na pasku", AutoSize = true };
    private readonly CheckBox _use24 = new() { Text = "Format 24-godzinny", AutoSize = true };
    private readonly Button _clearButton = new() { Text = "Wyczyść dane przeglądania…" };

    public SettingsForm(AppSettings settings, Theme theme, Func<ClearOptions, Task> clearData)
    {
        _settings = settings;
        _theme = theme;
        _clearData = clearData;

        Text = "Ustawienia – " + MainForm.AppName;
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9.5f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(560, 560);

        const int labelX = 24, fieldX = 200, fieldW = 336;
        var y = 22;

        void Row(string label, Control field, int width = fieldW)
        {
            Controls.Add(new Label { Text = label, Location = new Point(labelX, y + 4), AutoSize = true });
            field.SetBounds(fieldX, y, width, 28);
            Controls.Add(field);
            y += 42;
        }

        _themeBox.Items.AddRange(Theme.All.Select(t => (object)t.Name).ToArray());
        _themeBox.SelectedItem = Theme.ByName(settings.Theme).Name;
        Row("Motyw", _themeBox);

        _engine.Items.AddRange(AppSettings.Engines.Keys.Cast<object>().ToArray());
        _engine.SelectedItem = settings.SearchEngine;
        if (_engine.SelectedIndex < 0) _engine.SelectedIndex = 0;
        Row("Wyszukiwarka", _engine);

        _home.Text = settings.HomePage == AppSettings.StartPageToken ? "" : settings.HomePage;
        Row("Strona startowa", _home);

        _city.Text = settings.City;
        Row("Miasto (pogoda)", _city);

        _lang.Items.AddRange(Languages.Cast<object>().ToArray());
        _lang.SelectedItem = Languages.FirstOrDefault(l => l.Code == settings.TranslateTo) ?? Languages[0];
        Row("Tłumacz strony na", _lang);

        _folder.Text = settings.DownloadFolder;
        Controls.Add(new Label { Text = "Folder pobierania", Location = new Point(labelX, y + 4), AutoSize = true });
        _folder.SetBounds(fieldX, y, fieldW - 44, 28);
        Controls.Add(_folder);
        var browse = new Button { Text = "…", Location = new Point(fieldX + fieldW - 40, y - 1), Size = new Size(40, 30) };
        browse.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog { Description = "Wybierz folder, do którego trafią pobrane pliki" };
            if (dialog.ShowDialog(this) == DialogResult.OK) _folder.Text = dialog.SelectedPath;
        };
        Controls.Add(browse);
        y += 50;

        _block.Checked = settings.BlockAds;
        _bookmarks.Checked = settings.ShowBookmarksBar;
        _clock.Checked = settings.ShowClock;
        _use24.Checked = settings.Use24HourClock;
        foreach (var c in new[] { _block, _bookmarks, _clock, _use24 })
        {
            c.Location = new Point(labelX, y);
            Controls.Add(c);
            y += 32;
        }

        y += 8;
        _clearButton.SetBounds(labelX, y, 280, 34);
        _clearButton.Click += async (_, _) => await ClearDataAsync();
        Controls.Add(_clearButton);

        var about = new Label
        {
            Text = $"{MainForm.AppName} {MainForm.Version}  ·  profil: {Profiles.Current}\n" +
                   "Silnik: Chromium (Microsoft Edge WebView2)",
            Location = new Point(labelX, 468),
            AutoSize = true,
        };
        Controls.Add(about);

        var ok = new Button { Text = "Zapisz", Location = new Point(344, 512), Size = new Size(94, 34) };
        ok.Click += (_, _) =>
        {
            Apply();
            DialogResult = DialogResult.OK;
        };
        var cancel = new Button { Text = "Anuluj", DialogResult = DialogResult.Cancel, Location = new Point(444, 512), Size = new Size(94, 34) };
        Controls.Add(ok);
        Controls.Add(cancel);
        AcceptButton = ok;
        CancelButton = cancel;

        Skin.Apply(this, theme);
        about.ForeColor = theme.TextDim;
    }

    private void Apply()
    {
        _settings.Theme = _themeBox.SelectedItem?.ToString() ?? Theme.Windy.Name;
        _settings.SearchEngine = _engine.SelectedItem?.ToString() ?? "Google";

        var home = _home.Text.Trim();
        if (home.Length == 0)
            home = AppSettings.StartPageToken;
        else if (!home.Contains("://") && !home.StartsWith("about:", StringComparison.OrdinalIgnoreCase))
            home = "https://" + home;
        _settings.HomePage = home;

        _settings.City = string.IsNullOrWhiteSpace(_city.Text) ? "Warszawa" : _city.Text.Trim();
        _settings.TranslateTo = (_lang.SelectedItem as Lang)?.Code ?? "pl";
        _settings.DownloadFolder = _folder.Text.Trim();
        _settings.BlockAds = _block.Checked;
        _settings.ShowBookmarksBar = _bookmarks.Checked;
        _settings.ShowClock = _clock.Checked;
        _settings.Use24HourClock = _use24.Checked;
    }

    private async Task ClearDataAsync()
    {
        using var dialog = new ClearDataForm(_theme);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        _clearButton.Enabled = false;
        try
        {
            await _clearData(dialog.Options);
            MessageBox.Show(this, "Wybrane dane zostały wyczyszczone.", MainForm.AppName,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Nie udało się wyczyścić danych: " + ex.Message, MainForm.AppName,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _clearButton.Enabled = true;
        }
    }
}
