namespace WindBrowser;

internal sealed class Tile
{
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
}

/// <summary>
/// Kafelki strony startowej profilu (tiles.json). Przy pierwszym uruchomieniu dostajemy kilka domyślnych;
/// później użytkownik dodaje i usuwa własne („+” oraz menu pod prawym przyciskiem na kafelku).
/// </summary>
internal sealed class TileStore
{
    private readonly string _path = Path.Combine(Profiles.Dir, "tiles.json");

    public List<Tile> Items { get; }

    public event Action? Changed;

    public static readonly Tile[] Defaults =
    {
        new() { Title = "GitHub", Url = "https://github.com" },
        new() { Title = "Wikipedia", Url = "https://pl.wikipedia.org" },
        new() { Title = "Poczta WP", Url = "https://poczta.wp.pl" },
        new() { Title = "YouTube", Url = "https://www.youtube.com" },
        new() { Title = "Allegro", Url = "https://allegro.pl" },
        new() { Title = "Google", Url = "https://www.google.com" },
        new() { Title = "Pogoda", Url = "https://pogoda.interia.pl" },
        new() { Title = "Onet", Url = "https://www.onet.pl" },
    };

    public TileStore()
    {
        if (File.Exists(_path))
        {
            Items = Json.Read<List<Tile>>(_path);
        }
        else
        {
            Items = Defaults.Select(t => new Tile { Title = t.Title, Url = t.Url }).ToList();
            Json.Write(_path, Items);
        }
    }

    private static string Norm(string url) => url.Trim().TrimEnd('/').ToLowerInvariant();

    public bool Add(string title, string url)
    {
        url = url.Trim();
        if (url.Length == 0) return false;
        if (!url.Contains("://")) url = "https://" + url;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "http" && u.Scheme != "https")) return false;
        if (Items.Any(t => Norm(t.Url) == Norm(url))) return false;
        title = string.IsNullOrWhiteSpace(title) ? IconCache.HostOf(url) : title.Trim();
        Items.Add(new Tile { Title = title, Url = url });
        Save();
        return true;
    }

    public bool Update(string oldUrl, string title, string url)
    {
        var tile = Items.FirstOrDefault(i => Norm(i.Url) == Norm(oldUrl));
        if (tile == null) return false;
        url = url.Trim();
        if (!url.Contains("://")) url = "https://" + url;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "http" && u.Scheme != "https")) return false;
        tile.Url = url;
        tile.Title = string.IsNullOrWhiteSpace(title) ? IconCache.HostOf(url) : title.Trim();
        Save();
        return true;
    }

    public void Remove(string url)
    {
        Items.RemoveAll(t => Norm(t.Url) == Norm(url));
        Save();
    }

    public void Rename(string url, string title)
    {
        var tile = Items.FirstOrDefault(t => Norm(t.Url) == Norm(url));
        if (tile == null || string.IsNullOrWhiteSpace(title)) return;
        tile.Title = title.Trim();
        Save();
    }

    private void Save()
    {
        Json.Write(_path, Items);
        Changed?.Invoke();
    }
}
