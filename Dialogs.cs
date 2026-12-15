using System.Diagnostics;

namespace WindBrowser;

/// <summary>Historia przeglądania z wyszukiwarką, grupami dni i usuwaniem wpisów.</summary>
internal sealed class HistoryForm : Form
{
    private readonly HistoryStore _store;
    private readonly Action<string> _open;
    private readonly TextBox _search = new() { PlaceholderText = "Szukaj w historii…" };
    private readonly ListView _list = new()
    {
        View = View.Details,
        FullRowSelect = true,
        MultiSelect = true,
        HideSelection = false,
        ShowGroups = true,
    };

    public HistoryForm(HistoryStore store, Theme theme, Action<string> open)
    {
        _store = store;
        _open = open;

        Text = "Historia – " + AppInfo.Name;
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9.5f);
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(900, 560);
        MinimumSize = new Size(560, 360);
        ShowInTaskbar = false;

        _list.Columns.Add("Tytuł", 380);
        _list.Columns.Add("Adres", 340);
        _list.Columns.Add("Godzina", 80);
        _list.Dock = DockStyle.Fill;

        var top = new Panel { Dock = DockStyle.Top, Height = 52, Padding = new Padding(12, 12, 12, 8) };
        _search.Dock = DockStyle.Fill;
        top.Controls.Add(_search);

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 54 };
        var delete = new Button { Text = "Usuń zaznaczone", Size = new Size(150, 32), Location = new Point(12, 11) };
        var clear = new Button { Text = "Wyczyść historię…", Size = new Size(160, 32), Location = new Point(172, 11) };
        var close = new Button { Text = "Zamknij", Size = new Size(96, 32), Anchor = AnchorStyles.Top | AnchorStyles.Right };
        close.Location = new Point(bottom.Width - 110, 11);
        bottom.Controls.AddRange(new Control[] { delete, clear, close });

        Controls.Add(_list);
        Controls.Add(bottom);
        Controls.Add(top);
        CancelButton = close;
        close.DialogResult = DialogResult.Cancel;

        _search.TextChanged += (_, _) => Fill();
        _list.DoubleClick += (_, _) => OpenSelected();
        _list.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete) DeleteSelected();
            else if (e.KeyCode == Keys.Enter) OpenSelected();
        };
        delete.Click += (_, _) => DeleteSelected();
        clear.Click += (_, _) =>
        {
            var answer = MessageBox.Show(this, "Usunąć całą historię przeglądania?", "Wyczyść historię",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer == DialogResult.Yes)
            {
                _store.Clear();
                Fill();
            }
        };

        Skin.Apply(this, theme);
        Fill();
    }

    private static string DayLabel(DateTime day)
    {
        var today = DateTime.Today;
        if (day == today) return "Dzisiaj";
        if (day == today.AddDays(-1)) return "Wczoraj";
        return day.ToString("dddd, d MMMM yyyy");
    }

    private void Fill()
    {
        var query = _search.Text.Trim();
        var groups = new Dictionary<DateTime, ListViewGroup>();
        var shown = 0;

        _list.BeginUpdate();
        _list.Items.Clear();
        _list.Groups.Clear();

        for (var i = _store.Items.Count - 1; i >= 0 && shown < 2000; i--)
        {
            var h = _store.Items[i];
            if (query.Length > 0 &&
                !h.Title.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !h.Url.Contains(query, StringComparison.OrdinalIgnoreCase))
                continue;

            var day = h.Time.Date;
            if (!groups.TryGetValue(day, out var group))
            {
                group = new ListViewGroup(DayLabel(day));
                groups[day] = group;
                _list.Groups.Add(group);
            }

            var title = string.IsNullOrWhiteSpace(h.Title) ? h.Url : h.Title;
            _list.Items.Add(new ListViewItem(new[] { title, h.Url, h.Time.ToString("HH:mm") })
            {
                Group = group,
                Tag = h,
            });
            shown++;
        }

        _list.EndUpdate();
    }

    private void OpenSelected()
    {
        if (_list.SelectedItems.Count == 0) return;
        if (_list.SelectedItems[0].Tag is HistoryEntry entry)
        {
            _open(entry.Url);
            Close();
        }
    }

    private void DeleteSelected()
    {
        var entries = _list.SelectedItems.Cast<ListViewItem>()
            .Select(i => i.Tag).OfType<HistoryEntry>().ToList();
        if (entries.Count == 0) return;
        _store.Remove(entries);
        Fill();
    }
}

/// <summary>Co wyczyścić w danych przeglądania.</summary>
internal sealed record ClearOptions(bool History, bool Cookies, bool Cache, bool Passwords, bool Downloads);

internal sealed class ClearDataForm : Form
{
    private readonly CheckBox _history = new() { Text = "Historia przeglądania", Checked = true, AutoSize = true };
    private readonly CheckBox _cookies = new() { Text = "Pliki cookie i dane witryn (wylogowuje z serwisów)", Checked = true, AutoSize = true };
    private readonly CheckBox _cache = new() { Text = "Pamięć podręczna (obrazy i pliki)", Checked = true, AutoSize = true };
    private readonly CheckBox _passwords = new() { Text = "Zapisane hasła i dane formularzy", AutoSize = true };
    private readonly CheckBox _downloads = new() { Text = "Lista pobranych plików (pliki zostają na dysku)", AutoSize = true };

    public ClearDataForm(Theme theme)
    {
        Text = "Wyczyść dane przeglądania";
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9.5f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(440, 260);

        var y = 20;
        foreach (var c in new[] { _history, _cookies, _cache, _passwords, _downloads })
        {
            c.Location = new Point(24, y);
            Controls.Add(c);
            y += 34;
        }

        var ok = new Button { Text = "Wyczyść", DialogResult = DialogResult.OK, Location = new Point(236, 208), Size = new Size(90, 32) };
        var cancel = new Button { Text = "Anuluj", DialogResult = DialogResult.Cancel, Location = new Point(334, 208), Size = new Size(90, 32) };
        Controls.Add(ok);
        Controls.Add(cancel);
        AcceptButton = ok;
        CancelButton = cancel;
        Skin.Apply(this, theme);
    }

    public ClearOptions Options =>
        new(_history.Checked, _cookies.Checked, _cache.Checked, _passwords.Checked, _downloads.Checked);
}
