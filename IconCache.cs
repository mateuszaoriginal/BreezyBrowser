using System.Drawing.Drawing2D;
using System.Text.RegularExpressions;

namespace WindBrowser;

/// <summary>
/// Ikony stron (favicony) zapisane na dysku w %AppData%\BreezyBrowser\Icons\host.png. Korzystają z nich pasek zakładek
/// i kafelki strony startowej, więc nic nie jest pobierane z zewnętrznych serwisów. Ikona pojawia się po pierwszej
/// wizycie na stronie; wcześniej widać kolorową literę.
/// </summary>
internal static class IconCache
{
    /// <summary>Adres wirtualny, pod którym strona startowa widzi folder z ikonami.</summary>
    public const string Host = "breezy.icons";

    private static readonly Dictionary<string, Image?> Memory = new();
    private static readonly HashSet<string> SavedThisRun = new();
    private static readonly HashSet<string> Tried = new();
    private static readonly SemaphoreSlim Gate = new(3);
    private static SynchronizationContext? _ui;
    private static readonly HttpClient Http = CreateClient();
    private static readonly Regex LinkRx = new("<link\\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex RelRx = new("rel\\s*=\\s*[\"']([^\"']*)[\"']", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex HrefRx = new("href\\s*=\\s*[\"']([^\"']+)[\"']", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static HttpClient CreateClient()
    {
        var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = true, MaxAutomaticRedirections = 4 })
        {
            Timeout = TimeSpan.FromSeconds(7),
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) BreezyBrowser/1.1 Chrome/120 Safari/537.36");
        return client;
    }

    /// <summary>Wywołaj raz z wątku interfejsu: zdarzenie Saved zawsze wraca na ten wątek.</summary>
    public static void Init() => _ui ??= SynchronizationContext.Current;

    public static string Dir => Path.Combine(Profiles.Root, "Icons");

    public static string HostOf(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return "";
        var text = url.Trim();
        if (!text.Contains("://")) text = "https://" + text;
        return Uri.TryCreate(text, UriKind.Absolute, out var u) && !string.IsNullOrEmpty(u.Host)
            ? u.Host.ToLowerInvariant().StartsWith("www.") ? u.Host.ToLowerInvariant()[4..] : u.Host.ToLowerInvariant()
            : "";
    }

    private static string FileFor(string host)
    {
        var safe = new string(host.Where(c => char.IsLetterOrDigit(c) || c is '.' or '-').ToArray());
        return Path.Combine(Dir, safe + ".png");
    }

    /// <summary>Zapisuje ikonę strony (raz na uruchomienie dla danego adresu).</summary>
    public static void Save(string? pageUrl, Image icon)
    {
        try
        {
            var host = HostOf(pageUrl);
            if (host.Length == 0 || !SavedThisRun.Add(host)) return;
            Directory.CreateDirectory(Dir);
            using var copy = new Bitmap(icon);
            copy.Save(FileFor(host), System.Drawing.Imaging.ImageFormat.Png);
            lock (Memory) Memory.Remove(host);
            Saved?.Invoke();
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex, "zapis ikony strony");
        }
    }

    /// <summary>Ikona strony do rysowania na pasku zakładek (16 px, w pamięci) albo null.</summary>
    public static Image? Get(string? url)
    {
        var host = HostOf(url);
        if (host.Length == 0) return null;
        lock (Memory)
        {
            if (Memory.TryGetValue(host, out var cached)) return cached;
            Image? image = null;
            try
            {
                var file = FileFor(host);
                if (File.Exists(file))
                {
                    using var raw = Image.FromFile(file);
                    var bmp = new Bitmap(32, 32);
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(raw, 0, 0, 32, 32);
                    }
                    image = bmp;
                }
            }
            catch
            {
                image = null;
            }
            Memory[host] = image;
            return image;
        }
    }

    public static bool Has(string? url)
    {
        var host = HostOf(url);
        return host.Length > 0 && File.Exists(FileFor(host));
    }

    /// <summary>Adres ikony widoczny dla strony startowej albo pusty tekst.</summary>
    public static string PageUrl(string? url)
    {
        var host = HostOf(url);
        return host.Length > 0 && File.Exists(FileFor(host))
            ? $"https://{Host}/{Uri.EscapeDataString(Path.GetFileName(FileFor(host)))}"
            : "";
    }

    /// <summary>Wywoływane, gdy pojawiła się nowa ikona (odświeżenie zakładek i strony startowej).</summary>
    public static event Action? Saved;

    // ---------- pobieranie brakujących ikon ----------

    /// <summary>
    /// Pobiera ikonę strony, jeśli jeszcze jej nie mamy (zakładki dodane wcześniej, kafelki, strony, na których nie byłeś w tej wersji).
    /// Łączy się wyłącznie z samą stroną (jej /favicon.ico albo ikoną wskazaną w jej kodzie), nie z zewnętrznymi serwisami.
    /// Błąd (brak ikony, brak sieci) nic nie psuje: zostaje litera.
    /// </summary>
    public static async Task EnsureAsync(string? pageUrl)
    {
        var host = HostOf(pageUrl);
        if (host.Length == 0 || host == "localhost" || File.Exists(FileFor(host))) return;
        lock (Tried)
        {
            if (!Tried.Add(host)) return;
        }

        try
        {
            await Gate.WaitAsync().ConfigureAwait(false);
            try
            {
                using var bmp = await FetchAsync(host, pageUrl!).ConfigureAwait(false);
                if (bmp == null) return;
                Directory.CreateDirectory(Dir);
                bmp.Save(FileFor(host), System.Drawing.Imaging.ImageFormat.Png);
                lock (Memory) Memory.Remove(host);
                var handler = Saved;
                if (handler != null)
                {
                    if (_ui != null) _ui.Post(_ => { try { handler(); } catch (Exception ex) { ErrorLog.Write(ex, "ikony"); } }, null);
                    else handler();
                }
            }
            finally
            {
                Gate.Release();
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex, "pobieranie ikony strony");
        }
    }

    public static void EnsureMany(IEnumerable<string?> urls)
    {
        foreach (var url in urls.ToList()) _ = EnsureAsync(url);
    }

    private static async Task<Bitmap?> FetchAsync(string host, string pageUrl)
    {
        var text = pageUrl.Contains("://") ? pageUrl : "https://" + pageUrl;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var page)) return null;
        var scheme = page.Scheme == "http" ? "http" : "https";
        var root = new Uri($"{scheme}://{page.Authority}/");

        // 1) standardowe /favicon.ico
        var bmp = await TryImageAsync(new Uri(root, "/favicon.ico")).ConfigureAwait(false);
        if (bmp != null) return bmp;

        // 2) ikona wskazana w kodzie strony głównej (<link rel="icon" ...>)
        try
        {
            using var response = await Http.GetAsync(root, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;
            await using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            var buffer = new byte[200 * 1024];
            var read = 0;
            int n;
            while (read < buffer.Length && (n = await stream.ReadAsync(buffer.AsMemory(read)).ConfigureAwait(false)) > 0) read += n;
            var html = System.Text.Encoding.UTF8.GetString(buffer, 0, read);
            var baseUri = response.RequestMessage?.RequestUri ?? root;

            Uri? best = null;
            foreach (Match m in LinkRx.Matches(html))
            {
                var tag = m.Value;
                var rel = RelRx.Match(tag);
                var href = HrefRx.Match(tag);
                if (!rel.Success || !href.Success) continue;
                var r = rel.Groups[1].Value.ToLowerInvariant();
                if (!r.Contains("icon")) continue;
                if (href.Groups[1].Value.Contains(".svg", StringComparison.OrdinalIgnoreCase)) continue; // SVG pomijamy
                if (Uri.TryCreate(baseUri, href.Groups[1].Value, out var u) && (u.Scheme == "http" || u.Scheme == "https"))
                {
                    best = u;
                    if (!r.Contains("apple")) break; // zwykła ikona wystarcza; apple-touch-icon tylko jako zapas
                }
            }
            return best == null ? null : await TryImageAsync(best).ConfigureAwait(false);
        }
        catch
        {
            return null;
        }
    }

    private static async Task<Bitmap?> TryImageAsync(Uri uri)
    {
        try
        {
            using var response = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;
            if (response.Content.Headers.ContentLength is > 512 * 1024) return null;
            var bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            if (bytes.Length < 16 || bytes.Length > 512 * 1024) return null;
            if (bytes[0] == '<' || bytes[0] == ' ' || bytes[0] == '\n') return null; // strona HTML zamiast obrazka

            Image? image = null;
            try
            {
                if (bytes[0] == 0 && bytes[1] == 0 && bytes[2] == 1 && bytes[3] == 0)
                {
                    using var ms = new MemoryStream(bytes);
                    using var icon = new Icon(ms, new Size(32, 32));
                    image = icon.ToBitmap();
                }
                else
                {
                    using var ms = new MemoryStream(bytes);
                    using var raw = Image.FromStream(ms);
                    image = new Bitmap(raw);
                }

                var bmp = new Bitmap(32, 32);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(image, 0, 0, 32, 32);
                }
                return bmp;
            }
            finally
            {
                image?.Dispose();
            }
        }
        catch
        {
            return null;
        }
    }
}
