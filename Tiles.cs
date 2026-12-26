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
        new() { Title = "Gmail", Url = "https://mail.google.com" },
        new() { Title = "Mapy", Url = "https://www.google.com/maps" },
        new() { Title = "Pogoda", Url = "https://pogoda.interia.pl" },
        new() { Title = "Onet", Url = "https://www.onet.pl" },
        new() { Title = "OLX", Url = "https://www.olx.pl" },
        new() { Title = "Filmweb", Url = "https://www.filmweb.pl" },
        new() { Title = "Facebook", Url = "https://www.facebook.com" },
        new() { Title = "Netflix", Url = "https://www.netflix.com" },
    };

    private DateTime _stamp;

    /// <summary>Wczytuje kafelki zapisane przez inne okno.</summary>
    public void ReloadIfChanged()
    {
        var stamp = Json.Stamp(_path);
        if (stamp == _stamp) return;
        _stamp = stamp;
        var fresh = Json.Read<List<Tile>>(_path);
        Items.Clear();
        Items.AddRange(fresh);
        Changed?.Invoke();
    }

    public TileStore()
    {
        _stamp = Json.Stamp(_path);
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

    /// <summary>Sprawdza adres kafelka przed zapisem. Pusty tekst = w porządku, inaczej zrozumiały powód.</summary>
    public string Check(string url, string oldUrl)
    {
        url = url.Trim();
        if (url.Length == 0) return "Wpisz adres strony, np. wikipedia.org.";
        if (!url.Contains("://")) url = "https://" + url;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "http" && u.Scheme != "https") ||
            !SearchService.LooksLikeAddress(u.IsDefaultPort ? u.Host : u.Host + ":" + u.Port))
            return "To nie wygląda na adres strony. Spróbuj np. wikipedia.org.";
        if (Items.Any(t => Norm(t.Url) == Norm(url) && Norm(t.Url) != Norm(oldUrl))) return "Taki kafelek już jest.";
        return "";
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

    /// <summary>Przenosi kafelek na nowe miejsce (przeciąganie na stronie startowej).</summary>
    public void Move(int from, int to)
    {
        if (from < 0 || from >= Items.Count || to < 0 || to >= Items.Count || from == to) return;
        var tile = Items[from];
        Items.RemoveAt(from);
        Items.Insert(to, tile);
        Save();
    }

    /// <summary>Przywraca zestaw domyślnych kafelków (własne zostają usunięte).</summary>
    public void RestoreDefaults()
    {
        Items.Clear();
        Items.AddRange(Defaults.Select(t => new Tile { Title = t.Title, Url = t.Url }));
        Save();
    }

    private void Save()
    {
        Json.Write(_path, Items);
        Changed?.Invoke();
    }
}
