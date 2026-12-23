using Microsoft.Web.WebView2.Core;

namespace WindBrowser;

/// <summary>Okno „Ciasteczka”: strony, które zapisały ciasteczka w tym profilu, z możliwością usunięcia.</summary>
internal sealed class CookiesForm : BreezyForm
{
    private sealed record Site(string Domain, List<CoreWebView2Cookie> Cookies)
    {
        public override string ToString() => Domain;
    }

    private readonly CoreWebView2CookieManager _manager;
    private readonly FieldBox _search;
    private readonly ListBox _list = new()
    {
        DrawMode = DrawMode.OwnerDrawFixed,
        BorderStyle = BorderStyle.None,
        IntegralHeight = false,
        SelectionMode = SelectionMode.MultiExtended,
    };
    private readonly Label _summary = new() { AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };
    private readonly PillButton _remove, _removeAll;
    private List<Site> _sites = new();

    public CookiesForm(Theme theme, CoreWebView2CookieManager manager)
        : base(theme, "Ciasteczka", new Size(560, 540))
    {
        _manager = manager;

        _search = new FieldBox { Backdrop = theme.Menu, Theme = theme };
        _search.SetBounds(22, 64, 516, 40);
        _search.Box.PlaceholderText = "Szukaj strony…";
        _search.Box.TextChanged += (_, _) => Fill();

        _summary.SetBounds(26, 108, 508, 24);
        _summary.Font = UiFonts.Small;
        _summary.ForeColor = theme.TextDim;
        _summary.BackColor = theme.Menu;
        _summary.Text = "Wczytuję…";

        _list.SetBounds(22, 136, 516, 330);
        _list.BackColor = theme.Menu;
        _list.ForeColor = theme.Text;
        _list.Font = UiFonts.Ui;
        _list.DrawItem += DrawSite;
        _list.SelectedIndexChanged += (_, _) => UpdateButtons();
        _list.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete) RemoveSelected();
        };

        _remove = MakeButton("Usuń zaznaczone", ButtonKind.Normal, RemoveSelected);
        _removeAll = MakeButton("Usuń wszystkie", ButtonKind.Danger, RemoveAll);
        var close = MakeButton("Zamknij", ButtonKind.Primary, Close);
        _remove.SetBounds(22, 482, 170, 38);
        _removeAll.SetBounds(200, 482, 160, 38);
        close.SetBounds(428, 482, 110, 38);

        Controls.Add(_search);
        Controls.Add(_summary);
        Controls.Add(_list);
        Controls.Add(_remove);
        Controls.Add(_removeAll);
        Controls.Add(close);
        UpdateButtons();
        Shown += async (_, _) =>
        {
            _list.ItemHeight = (int)(34 * Sc);
            await LoadAsync();
        };
    }

    private async Task LoadAsync()
    {
        try
        {
            var cookies = await _manager.GetCookiesAsync("");
            if (IsDisposed) return;
            _sites = cookies
                .GroupBy(c => c.Domain.TrimStart('.'), StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .Select(g => new Site(g.Key, g.ToList()))
                .ToList();
            Fill();
        }
        catch (Exception ex)
        {
            ErrorLog.Report(ex, "lista ciasteczek");
            if (!IsDisposed) _summary.Text = "Nie udało się wczytać ciasteczek. Szczegóły są w dzienniku.";
        }
    }

    private void Fill()
    {
        var query = _search.Box.Text.Trim();
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var site in _sites)
        {
            if (query.Length == 0 || site.Domain.Contains(query, StringComparison.OrdinalIgnoreCase))
                _list.Items.Add(site);
        }
        _list.EndUpdate();
        _summary.Text = _sites.Count == 0
            ? "Brak zapisanych ciasteczek."
            : $"Strony: {_sites.Count} · ciasteczka: {_sites.Sum(s => s.Cookies.Count)}";
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        _remove.Enabled = _list.SelectedIndices.Count > 0;
        _removeAll.Enabled = _sites.Count > 0;
    }

    private void RemoveSelected()
    {
        var selected = _list.SelectedItems.Cast<Site>().ToList();
        if (selected.Count == 0) return;
        try
        {
            foreach (var site in selected)
            {
                foreach (var cookie in site.Cookies) _manager.DeleteCookie(cookie);
                _sites.Remove(site);
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Report(ex, "usuwanie ciasteczek");
        }
        Fill();
    }

    private void RemoveAll()
    {
        var answer = MessageBox.Show(this, "Usunąć wszystkie ciasteczka? Strony mogą poprosić o ponowne zalogowanie.",
            "Ciasteczka", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return;
        try
        {
            _manager.DeleteAllCookies();
            _sites.Clear();
        }
        catch (Exception ex)
        {
            ErrorLog.Report(ex, "usuwanie ciasteczek");
        }
        Fill();
    }

    private void DrawSite(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _list.Items.Count || _list.Items[e.Index] is not Site site) return;
        var g = e.Graphics;
        var selected = (e.State & DrawItemState.Selected) != 0;
        using (var back = new SolidBrush(selected ? Palette.MenuHover : Palette.Menu)) g.FillRectangle(back, e.Bounds);

        var pad = (int)(10 * Sc);
        var countWidth = (int)(130 * Sc);
        TextRenderer.DrawText(g, site.Domain, _list.Font,
            new Rectangle(e.Bounds.X + pad, e.Bounds.Y, e.Bounds.Width - countWidth - 2 * pad, e.Bounds.Height),
            Palette.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, "zapisane: " + site.Cookies.Count, UiFonts.Small,
            new Rectangle(e.Bounds.Right - countWidth - pad, e.Bounds.Y, countWidth, e.Bounds.Height),
            Palette.TextDim, TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.NoPrefix);
    }
}
