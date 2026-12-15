using System.Drawing.Drawing2D;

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
}
