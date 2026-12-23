using System.Diagnostics;
using Microsoft.Web.WebView2.Core;

namespace WindBrowser;

/// <summary>Lista pobrań rysowana w stylu motywu: ikony typów plików, paski postępu, przewijanie kółkiem myszy.</summary>
internal sealed class DownloadList : ChromeControl
{
    private readonly DownloadManager _manager;
    private int _scroll;
    private DownloadItem? _selected, _hover;

    public event Action? SelectionChanged;
    public event Action<DownloadItem>? ItemOpened;

    public DownloadList(DownloadManager manager)
    {
        _manager = manager;
        Backdrop = null;
        SetStyle(ControlStyles.Selectable, true);
    }

    public DownloadItem? Selected => _selected != null && _manager.Items.Contains(_selected) ? _selected : null;

    private float RowHeight => 72f * Sc;
    private float ContentHeight => _manager.Items.Count * RowHeight;
    private int MaxScroll => Math.Max(0, (int)(ContentHeight - Height));

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        _scroll = Math.Clamp(_scroll - e.Delta / 2, 0, MaxScroll);
        Invalidate();
    }

    private DownloadItem? ItemAt(Point p)
    {
        var index = (int)((p.Y + _scroll) / RowHeight);
        var items = _manager.Items;
        return index >= 0 && index < items.Count ? items[index] : null;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var item = ItemAt(e.Location);
        if (item != _hover)
        {
            _hover = item;
            Cursor = item != null ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = null;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        _selected = ItemAt(e.Location);
        SelectionChanged?.Invoke();
        Invalidate();
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (ItemAt(e.Location) is { } item) ItemOpened?.Invoke(item);
    }

    private static (string Label, Color Color) KindOf(string fileName)
    {
        var ext = Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant();
        return ext switch
        {
            "pdf" => ("PDF", Color.FromArgb(0xE5, 0x4B, 0x4B)),
            "zip" or "rar" or "7z" or "gz" or "tar" => (ext.ToUpperInvariant(), Color.FromArgb(0xE0, 0x9A, 0x2B)),
            "jpg" or "jpeg" or "png" or "gif" or "webp" or "bmp" or "svg" => ("IMG", Color.FromArgb(0x9B, 0x6B, 0xE8)),
            "mp4" or "mkv" or "avi" or "mov" or "webm" => ("VID", Color.FromArgb(0xE0, 0x5A, 0x9B)),
            "mp3" or "wav" or "flac" or "ogg" => ("MP3", Color.FromArgb(0xD9, 0x6A, 0x3C)),
            "doc" or "docx" or "odt" or "rtf" => ("DOC", Color.FromArgb(0x3B, 0x82, 0xE8)),
            "xls" or "xlsx" or "csv" or "ods" => ("XLS", Color.FromArgb(0x2F, 0xA8, 0x6B)),
            "exe" or "msi" => ("EXE", Color.FromArgb(0x4A, 0x9E, 0x7A)),
            "" => ("PLIK", Color.FromArgb(0x7A, 0x8A, 0x99)),
            _ => (ext.Length > 4 ? ext[..4].ToUpperInvariant() : ext.ToUpperInvariant(), Color.FromArgb(0x4B, 0x9C, 0xB5)),
        };
    }

    protected override void PaintChrome(PaintEventArgs e)
    {
        var g = e.Graphics;
        Begin(g);
        var items = _manager.Items;

        if (items.Count == 0)
        {
            var ic = new RectangleF((Width - 56f * Sc) / 2f, Height / 2f - 76f * Sc, 56f * Sc, 56f * Sc);
            Icons.Draw(g, IconKind.Download, ic, Color.FromArgb(150, Theme.TextDim));
            using var title = new SolidBrush(Theme.Text);
            using var sub = new SolidBrush(Theme.TextDim);
            g.DrawString("Brak pobranych plików", UiFonts.UiBold, title,
                new RectangleF(0, Height / 2f - 4f * Sc, Width, 28f * Sc), Gfx.CenterFmt);
            g.DrawString("Pobrane pliki pojawią się tutaj.", UiFonts.Ui, sub,
                new RectangleF(0, Height / 2f + 22f * Sc, Width, 26f * Sc), Gfx.CenterFmt);
            return;
        }

        _scroll = Math.Clamp(_scroll, 0, MaxScroll);
        var rowH = RowHeight;
        for (var i = 0; i < items.Count; i++)
        {
            var top = i * rowH - _scroll;
            if (top + rowH < 0 || top > Height) continue;
            DrawRow(g, items[i], new RectangleF(8f * Sc, top + 4f * Sc, Width - 16f * Sc, rowH - 8f * Sc));
        }

        if (MaxScroll > 0)
        {
            var track = Height - 16f * Sc;
            var barH = Math.Max(30f * Sc, track * Height / ContentHeight);
            var barY = 8f * Sc + (track - barH) * _scroll / MaxScroll;
            using var bar = Gfx.Round(new RectangleF(Width - 7f * Sc, barY, 4f * Sc, barH), 2f * Sc);
            using var bb = new SolidBrush(Color.FromArgb(90, Theme.Text));
            g.FillPath(bb, bar);
        }
    }

    private void DrawRow(Graphics g, DownloadItem d, RectangleF r)
    {
        using (var path = Gfx.Round(r, Gfx.Rad(14f * Sc)))
        {
            var selected = d == Selected;
            using var fill = new SolidBrush(selected ? Theme.ChipHover : d == _hover ? Theme.Chip : Color.FromArgb(0, 0, 0, 0));
            g.FillPath(fill, path);
            if (selected)
            {
                using var pen = new Pen(Color.FromArgb(120, Theme.Accent), 1.2f * Sc);
                g.DrawPath(pen, path);
            }
        }

        var (label, color) = KindOf(d.FileName);
        var icon = new RectangleF(r.X + 12f * Sc, r.Y + (r.Height - 44f * Sc) / 2f, 44f * Sc, 44f * Sc);
        using (var ip = Gfx.Round(icon, Gfx.Rad(12f * Sc)))
        using (var ib = new SolidBrush(color))
            g.FillPath(ib, ip);
        g.DrawString(label, UiFonts.BookmarkInitial, Brushes.White, icon, Gfx.CenterFmt);

        var textX = icon.Right + 14f * Sc;
        var textW = r.Right - textX - 12f * Sc;
        using var name = new SolidBrush(Theme.Text);
        using var dim = new SolidBrush(Theme.TextDim);
        g.DrawString(d.FileName, UiFonts.For(d.FileName, UiFonts.UiBold), name, new RectangleF(textX, r.Y + 8f * Sc, textW, 22f * Sc), Gfx.LeftFmt);

        var detail = d.Total > 0 ? $"{Fmt.Bytes(d.Received)} z {Fmt.Bytes(d.Total)}" : Fmt.Bytes(d.Received);
        var state = d.Active ? d.ProgressText : d.StateText;
        var failed = d.State == CoreWebView2DownloadState.Interrupted;

        if (d.Active)
        {
            var bar = new RectangleF(textX, r.Y + 34f * Sc, textW, 7f * Sc);
            using (var back = Gfx.Round(bar, 3.5f * Sc))
            using (var bb = new SolidBrush(Color.FromArgb(60, Theme.Text)))
                g.FillPath(bb, back);
            if (d.Total > 0)
            {
                var part = Math.Clamp((float)d.Received / d.Total, 0f, 1f);
                var fillBar = new RectangleF(bar.X, bar.Y, Math.Max(7f * Sc, bar.Width * part), bar.Height);
                using var fp = Gfx.Round(fillBar, 3.5f * Sc);
                using var fb = new SolidBrush(Theme.Accent);
                g.FillPath(fb, fp);
            }
            g.DrawString($"{detail} · {state}", UiFonts.Small, dim, new RectangleF(textX, r.Y + 44f * Sc, textW, 20f * Sc), Gfx.LeftFmt);
        }
        else
        {
            using var sb = new SolidBrush(failed ? Color.FromArgb(0xFF, 0x8A, 0x8A) : Theme.TextDim);
            g.DrawString($"{detail} · {state}", UiFonts.Small, sb, new RectangleF(textX, r.Y + 36f * Sc, textW, 22f * Sc), Gfx.LeftFmt);
        }
    }
}

/// <summary>Okno „Pobrane” w stylu Breezy.</summary>
internal sealed class DownloadsForm : BreezyForm
{
    private readonly DownloadManager _manager;
    private readonly DownloadList _list;
    private readonly PillButton _open, _folder, _cancel, _remove, _clear;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 500 };

    public DownloadsForm(DownloadManager manager, Theme theme)
        : base(theme, "Pobrane", new Size(740, 520))
    {
        _manager = manager;
        StartPosition = FormStartPosition.Manual;
        MinimumSize = Size;

        _list = new DownloadList(manager) { Theme = theme, Backdrop = theme.Menu, Bounds = new Rectangle(20, 60, 700, 380) };
        Controls.Add(_list);

        _open = MakeButton("Otwórz", ButtonKind.Primary, () => OpenFile(false));
        _folder = MakeButton("Pokaż w folderze", ButtonKind.Normal, () => OpenFile(true));
        _cancel = MakeButton("Anuluj", ButtonKind.Normal, () => { if (_list.Selected is { } d) _manager.Cancel(d); });
        _remove = MakeButton("Usuń z listy", ButtonKind.Normal, () => { if (_list.Selected is { } d) _manager.Remove(d); });
        _clear = MakeButton("Wyczyść ukończone", ButtonKind.Danger, () => _manager.ClearFinished());

        var x = 20;
        foreach (var (button, width) in new[] { (_open, 96), (_folder, 150), (_cancel, 90), (_remove, 120), (_clear, 190) })
        {
            button.SetBounds(x, 456, width, 40);
            Controls.Add(button);
            x += width + 10;
        }

        _list.SelectionChanged += RefreshButtons;
        _list.ItemOpened += _ => OpenFile(false);
        _manager.Changed += OnChanged;
        _timer.Tick += (_, _) =>
        {
            if (_manager.ActiveCount > 0) _list.Invalidate();
            RefreshButtons();
        };
        _timer.Start();
        FormClosed += (_, _) =>
        {
            _timer.Dispose();
            _manager.Changed -= OnChanged;
        };
        RefreshButtons();
    }

    private void OnChanged()
    {
        if (IsDisposed) return;
        if (InvokeRequired) BeginInvoke(new Action(OnChanged));
        else
        {
            _list.Invalidate();
            RefreshButtons();
        }
    }

    private void RefreshButtons()
    {
        var sel = _list.Selected;
        _cancel.Enabled = sel?.Active == true;
        _open.Enabled = sel?.State == CoreWebView2DownloadState.Completed;
        _folder.Enabled = sel != null;
        _remove.Enabled = sel != null;
        _clear.Enabled = _manager.Items.Any(i => !i.Active);
    }

    private void OpenFile(bool inFolder)
    {
        if (_list.Selected is not { } d) return;
        try
        {
            if (inFolder)
                Process.Start("explorer.exe", $"/select,\"{d.FilePath}\"");
            else if (File.Exists(d.FilePath))
                Process.Start(new ProcessStartInfo(d.FilePath) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex, "otwieranie pobranego pliku");
            MessageBox.Show(this, "Nie udało się otworzyć pliku: " + ex.Message, AppInfo.Name,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
