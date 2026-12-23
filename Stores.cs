namespace WindBrowser;

internal sealed class Bookmark
{
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";

    /// <summary>Folder zakładki; pusty = bezpośrednio na pasku. Stare pliki bez tego pola działają bez zmian.</summary>
    public string Folder { get; set; } = "";
}

internal sealed class HistoryEntry
{
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    public DateTime Time { get; set; }
}

/// <summary>Zakładki profilu (bookmarks.json).</summary>
internal sealed class BookmarkStore
{
    private readonly string _path = Path.Combine(Profiles.Dir, "bookmarks.json");

    public List<Bookmark> Items { get; }

    public event Action? Changed;

    private DateTime _stamp;

    public BookmarkStore()
    {
        _stamp = Json.Stamp(_path);
        Items = Json.Read<List<Bookmark>>(_path);
    }

    /// <summary>Wczytuje zakładki zapisane przez inne okno (zwykłe i prywatne korzystają z tego samego pliku).</summary>
    public void ReloadIfChanged()
    {
        var stamp = Json.Stamp(_path);
        if (stamp == _stamp) return;
        _stamp = stamp;
        var fresh = Json.Read<List<Bookmark>>(_path);
        Items.Clear();
        Items.AddRange(fresh);
        Changed?.Invoke();
    }

    private static string Norm(string url) => url.Trim().TrimEnd('/').ToLowerInvariant();

    public bool Contains(string url) =>
        Items.Any(b => Norm(b.Url) == Norm(url));

    public void Add(string title, string url)
    {
        if (Contains(url)) return;
        Items.Add(new Bookmark { Title = title.Trim(), Url = url });
        Save();
    }

    public void Remove(string url)
    {
        Items.RemoveAll(b => Norm(b.Url) == Norm(url));
        Save();
    }

    public void Rename(Bookmark bookmark, string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return;
        bookmark.Title = title.Trim();
        Save();
    }

    /// <summary>Zmienia nazwę i adres zakładki.</summary>
    public void Update(Bookmark bookmark, string title, string url)
    {
        if (!string.IsNullOrWhiteSpace(title)) bookmark.Title = title.Trim();
        if (!string.IsNullOrWhiteSpace(url)) bookmark.Url = url.Trim();
        Save();
    }

    public void SetFolder(Bookmark bookmark, string folder)
    {
        bookmark.Folder = folder.Trim();
        Save();
    }

    /// <summary>Przesuwa zakładkę przed inną (kolejność na pasku); before == null oznacza koniec listy.</summary>
    public void MoveBefore(Bookmark moved, Bookmark? before)
    {
        if (moved == before) return;
        Items.Remove(moved);
        var index = before == null ? Items.Count : Items.IndexOf(before);
        Items.Insert(index < 0 ? Items.Count : index, moved);
        Save();
    }

    public void Add(string title, string url, string folder)
    {
        if (Contains(url)) return;
        Items.Add(new Bookmark { Title = title.Trim(), Url = url, Folder = folder.Trim() });
        Save();
    }

    /// <summary>Nazwy folderów używane przez zakładki (bez „Inne zakładki”).</summary>
    public List<string> Folders() =>
        Items.Select(b => b.Folder).Where(f => f.Length > 0 && f != OtherFolder).Distinct().OrderBy(f => f).ToList();

    public const string OtherFolder = "Inne zakładki";

    private void Save()
    {
        Json.Write(_path, Items);
        _stamp = Json.Stamp(_path);
        Changed?.Invoke();
    }
}

/// <summary>Historia przeglądania profilu (history.json).</summary>
internal sealed class HistoryStore
{
    private const int MaxEntries = 5000;
    private readonly string _path = Path.Combine(Profiles.Dir, "history.json");
    private bool _dirty;

    public List<HistoryEntry> Items { get; }

    public event Action? Changed;

    private DateTime _stamp;

    public HistoryStore()
    {
        _stamp = Json.Stamp(_path);
        Items = Json.Read<List<HistoryEntry>>(_path);
    }

    /// <summary>Gdy inne okno zmieniło historię (np. ją wyczyściło), bierzemy stan z dysku.</summary>
    public void ReloadIfChanged()
    {
        var stamp = Json.Stamp(_path);
        if (stamp == _stamp) return;
        _stamp = stamp;
        var fresh = Json.Read<List<HistoryEntry>>(_path);
        Items.Clear();
        Items.AddRange(fresh);
        _dirty = false;
        Changed?.Invoke();
    }

    public void Visit(string url, string? title)
    {
        if (string.IsNullOrWhiteSpace(url)) return;

        // odświeżenie tej samej strony zaraz po sobie nie tworzy nowego wpisu
        if (Items.Count > 0 && Items[^1].Url == url)
        {
            Items[^1].Time = DateTime.Now;
            if (!string.IsNullOrWhiteSpace(title)) Items[^1].Title = title;
        }
        else
        {
            Items.Add(new HistoryEntry { Url = url, Title = title ?? "", Time = DateTime.Now });
            if (Items.Count > MaxEntries) Items.RemoveRange(0, Items.Count - MaxEntries);
        }

        _dirty = true;
        Changed?.Invoke();
    }

    public void UpdateTitle(string url, string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return;
        for (var i = Items.Count - 1; i >= 0 && i >= Items.Count - 6; i--)
        {
            if (Items[i].Url != url) continue;
            Items[i].Title = title;
            _dirty = true;
            return;
        }
    }

    public void Remove(IEnumerable<HistoryEntry> entries)
    {
        var set = new HashSet<HistoryEntry>(entries);
        Items.RemoveAll(set.Contains);
        _dirty = true;
        Flush();
        Changed?.Invoke();
    }

    public void Clear()
    {
        Items.Clear();
        _dirty = true;
        Flush();
        Changed?.Invoke();
    }

    /// <summary>Zapisuje zmiany na dysk (wołane co kilka sekund i przy zamknięciu).</summary>
    public void Flush()
    {
        if (!_dirty) return;
        _dirty = false;
        Json.Write(_path, Items);
        _stamp = Json.Stamp(_path);
    }
}
