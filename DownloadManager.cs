using Microsoft.Web.WebView2.Core;

namespace WindBrowser;

internal sealed class DownloadItem
{
    public string FileName { get; set; } = "";
    public string FilePath { get; set; } = "";
    public string Uri { get; set; } = "";
    public long Received { get; set; }
    public long Total { get; set; }
    public CoreWebView2DownloadState State { get; set; } = CoreWebView2DownloadState.InProgress;
    public CoreWebView2DownloadOperation? Operation { get; set; }

    public bool Active => State == CoreWebView2DownloadState.InProgress;

    public string StateText => State switch
    {
        CoreWebView2DownloadState.Completed => "Ukończono",
        CoreWebView2DownloadState.Interrupted => "Przerwano",
        _ => "Pobieranie…",
    };

    public string ProgressText =>
        State == CoreWebView2DownloadState.Completed ? "100%"
        : Total > 0 ? $"{Math.Min(100, Received * 100 / Total)}%"
        : Fmt.Bytes(Received);
}

/// <summary>Własne pobieranie plików: zapis do wybranego folderu, lista, postęp.</summary>
internal sealed class DownloadManager
{
    private readonly Func<string> _folder;

    public List<DownloadItem> Items { get; } = new();

    public event Action? Changed;
    public event Action<DownloadItem>? Started;

    public DownloadManager(Func<string> folder)
    {
        _folder = folder;
    }

    public int ActiveCount => Items.Count(i => i.Active);

    public void Attach(CoreWebView2 core) => core.DownloadStarting += OnStarting;

    private void OnStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        string folder;
        try
        {
            folder = _folder();
            Directory.CreateDirectory(folder);
        }
        catch
        {
            return; // zostaje domyślne okno pobierania WebView2
        }

        var name = CleanName(Path.GetFileName(e.ResultFilePath));
        var path = UniquePath(Path.Combine(folder, name));
        e.ResultFilePath = path;
        e.Handled = true; // własna lista pobierania zamiast okienka WebView2

        var op = e.DownloadOperation;
        var item = new DownloadItem
        {
            FileName = Path.GetFileName(path),
            FilePath = path,
            Uri = op.Uri,
            Operation = op,
            Total = TotalOf(op),
        };

        op.BytesReceivedChanged += (_, _) =>
        {
            item.Received = op.BytesReceived;
            item.Total = TotalOf(op);
            Changed?.Invoke();
        };
        op.StateChanged += (_, _) =>
        {
            item.State = op.State;
            Changed?.Invoke();
        };

        Items.Insert(0, item);
        Started?.Invoke(item);
        Changed?.Invoke();
    }

    private static long TotalOf(CoreWebView2DownloadOperation op)
    {
        try
        {
            var total = Convert.ToInt64((object?)op.TotalBytesToReceive);
            return total > 0 ? total : 0;
        }
        catch
        {
            return 0;
        }
    }

    private static string CleanName(string? name)
    {
        var bad = Path.GetInvalidFileNameChars();
        var clean = new string((name ?? "").Where(c => !bad.Contains(c)).ToArray()).Trim();
        return clean.Length == 0 ? "plik" : clean;
    }

    private static string UniquePath(string path)
    {
        if (!File.Exists(path)) return path;
        var dir = Path.GetDirectoryName(path)!;
        var name = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        for (var i = 1; i < 1000; i++)
        {
            var candidate = Path.Combine(dir, $"{name} ({i}){ext}");
            if (!File.Exists(candidate)) return candidate;
        }
        return path;
    }

    public void Cancel(DownloadItem item)
    {
        try
        {
            if (item.Active) item.Operation?.Cancel();
        }
        catch
        {
            // pobieranie mogło się już zakończyć
        }
    }

    public void Remove(DownloadItem item)
    {
        Cancel(item);
        Items.Remove(item);
        Changed?.Invoke();
    }

    public void ClearFinished()
    {
        Items.RemoveAll(i => !i.Active);
        Changed?.Invoke();
    }
}
