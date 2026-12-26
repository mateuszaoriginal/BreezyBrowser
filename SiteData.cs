using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace WindBrowser;

/// <summary>Zapamiętana zgoda albo blokada dla strony (np. kamera, powiadomienia).</summary>
internal sealed record SitePermission(string Origin, CoreWebView2PermissionKind Kind, bool Allowed)
{
    public string Name => SiteData.PermissionName(Kind);
}

/// <summary>Jedna witryna na liście danych: ile ma ciasteczek i jakie zgody.</summary>
internal sealed record SiteInfo(string Site, int Cookies, List<SitePermission> Permissions);

/// <summary>
/// Ciasteczka, dane i zgody witryn. Wszystko dzieje się w silniku Chromium (WebView2) na prawdziwych danych profilu:
/// tu tylko czytamy je i usuwamy przez jego własne mechanizmy.
/// </summary>
internal static class SiteData
{
    /// <summary>Ciasteczka i wszystkie magazyny danych stron (localStorage, IndexedDB, service worker, pamięć aplikacji…).</summary>
    public const CoreWebView2BrowsingDataKinds AllSiteData =
        CoreWebView2BrowsingDataKinds.Cookies | CoreWebView2BrowsingDataKinds.AllDomStorage;

    public static string PermissionName(CoreWebView2PermissionKind kind) => kind switch
    {
        CoreWebView2PermissionKind.Camera => "Kamera",
        CoreWebView2PermissionKind.Microphone => "Mikrofon",
        CoreWebView2PermissionKind.Geolocation => "Lokalizacja",
        CoreWebView2PermissionKind.Notifications => "Powiadomienia",
        CoreWebView2PermissionKind.ClipboardRead => "Schowek",
        CoreWebView2PermissionKind.OtherSensors => "Czujniki",
        CoreWebView2PermissionKind.MultipleAutomaticDownloads => "Wiele pobrań naraz",
        CoreWebView2PermissionKind.FileReadWrite => "Zapis plików",
        CoreWebView2PermissionKind.Autoplay => "Autoodtwarzanie",
        CoreWebView2PermissionKind.LocalFonts => "Czcionki z komputera",
        CoreWebView2PermissionKind.MidiSystemExclusiveMessages => "Urządzenia MIDI",
        CoreWebView2PermissionKind.WindowManagement => "Zarządzanie oknami",
        _ => "Inne uprawnienie",
    };

    private static readonly HashSet<string> SecondLevel = new(StringComparer.OrdinalIgnoreCase)
    { "com", "co", "org", "net", "gov", "edu", "ac", "info", "biz", "waw" };

    /// <summary>accounts.google.com i www.google.com to jedna witryna: google.com (a sklep.com.pl zostaje całością).</summary>
    public static string SiteOf(string host)
    {
        host = host.Trim().TrimStart('.').ToLowerInvariant();
        if (host.Length == 0 || host.Contains(':') || System.Net.IPAddress.TryParse(host, out _)) return host;
        var parts = host.Split('.');
        if (parts.Length <= 2) return host;
        var take = parts[^1].Length == 2 && SecondLevel.Contains(parts[^2]) ? 3 : 2;
        return string.Join('.', parts.Skip(Math.Max(0, parts.Length - take)));
    }

    private static string HostOfOrigin(string origin) =>
        Uri.TryCreate(origin, UriKind.Absolute, out var u) ? u.Host : origin;

    public static async Task<List<SitePermission>> PermissionsAsync(CoreWebView2 core)
    {
        try
        {
            var settings = await core.Profile.GetNonDefaultPermissionSettingsAsync();
            return settings
                .Where(s => s.PermissionState != CoreWebView2PermissionState.Default)
                .Select(s => new SitePermission(s.PermissionOrigin, s.PermissionKind, s.PermissionState == CoreWebView2PermissionState.Allow))
                .ToList();
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex, "odczyt zgód stron");   // starszy silnik bez tej funkcji: lista zgód jest pusta
            return new List<SitePermission>();
        }
    }

    /// <summary>Wszystkie witryny, które mają w tym profilu ciasteczka albo zapamiętane zgody.</summary>
    public static async Task<List<SiteInfo>> ListAsync(CoreWebView2 core)
    {
        var cookies = await core.CookieManager.GetCookiesAsync("");
        var permissions = await PermissionsAsync(core);
        var counts = cookies.GroupBy(c => SiteOf(c.Domain)).ToDictionary(g => g.Key, g => g.Count());
        var granted = permissions.GroupBy(p => SiteOf(HostOfOrigin(p.Origin))).ToDictionary(g => g.Key, g => g.ToList());
        return counts.Keys.Union(granted.Keys)
            .Where(site => site.Length > 0)
            .OrderBy(site => site, StringComparer.OrdinalIgnoreCase)
            .Select(site => new SiteInfo(site, counts.GetValueOrDefault(site), granted.GetValueOrDefault(site) ?? new List<SitePermission>()))
            .ToList();
    }

    /// <summary>Stan jednej witryny (panel pod kłódką).</summary>
    public static async Task<SiteInfo> OneAsync(CoreWebView2 core, string url)
    {
        var site = SiteOf(HostOfOrigin(url));
        var cookies = await core.CookieManager.GetCookiesAsync(url);
        var permissions = await PermissionsAsync(core);
        return new SiteInfo(site, cookies.Count, permissions.Where(p => SiteOf(HostOfOrigin(p.Origin)) == site).ToList());
    }

    /// <summary>Usuwa ciasteczka i dane jednej witryny (razem z jej poddomenami). Zgody zostają – mają własny przycisk.</summary>
    public static async Task ClearSiteAsync(CoreWebView2 core, string site)
    {
        site = SiteOf(site);
        var hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { site, "www." + site };
        foreach (var cookie in await core.CookieManager.GetCookiesAsync(""))
        {
            if (SiteOf(cookie.Domain) != site) continue;
            hosts.Add(cookie.Domain.TrimStart('.'));
            core.CookieManager.DeleteCookie(cookie);
        }
        // localStorage, IndexedDB, pamięć aplikacji itd. silnik czyści dla konkretnego adresu (origin)
        foreach (var host in hosts)
        {
            foreach (var scheme in new[] { "https", "http" })
            {
                try
                {
                    var args = JsonSerializer.Serialize(new { origin = $"{scheme}://{host}", storageTypes = "all" });
                    await core.CallDevToolsProtocolMethodAsync("Storage.clearDataForOrigin", args);
                }
                catch (Exception ex)
                {
                    ErrorLog.Write(ex, "usuwanie danych witryny " + host);
                }
            }
        }
    }

    /// <summary>Zapomina jedną zgodę lub blokadę – strona zapyta ponownie.</summary>
    public static async Task ResetPermissionAsync(CoreWebView2 core, string origin, CoreWebView2PermissionKind kind) =>
        await core.Profile.SetPermissionStateAsync(kind, origin, CoreWebView2PermissionState.Default);

    public static CoreWebView2TrackingPreventionLevel TrackingLevel(string setting) => setting switch
    {
        "off" => CoreWebView2TrackingPreventionLevel.None,
        "basic" => CoreWebView2TrackingPreventionLevel.Basic,
        "strict" => CoreWebView2TrackingPreventionLevel.Strict,
        _ => CoreWebView2TrackingPreventionLevel.Balanced,
    };

    /// <summary>Ustawia ochronę przed śledzeniem w profilu silnika.</summary>
    public static void ApplyTracking(CoreWebView2 core, string setting)
    {
        try
        {
            var level = TrackingLevel(setting);
            if (core.Profile.PreferredTrackingPreventionLevel != level) core.Profile.PreferredTrackingPreventionLevel = level;
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex, "ochrona przed śledzeniem");
        }
    }
}

/// <summary>
/// Ciasteczka sesyjne przy „kontynuuj od miejsca, w którym skończyłem”. Zwykłe ciasteczka silnik zapisuje sam,
/// ale sesyjne (bez daty ważności) z zasady znikają przy zamknięciu programu, więc część stron wylogowywała po restarcie.
/// Gdy ktoś wybrał przywracanie kart, przechowujemy je w pliku zaszyfrowanym przez Windows (DPAPI): odczyta go tylko
/// to samo konto użytkownika na tym komputerze.
/// </summary>
internal static class SessionVault
{
    private sealed class Entry
    {
        public string N { get; set; } = "";
        public string V { get; set; } = "";
        public string D { get; set; } = "";
        public string P { get; set; } = "/";
        public bool S { get; set; }
        public bool H { get; set; }
        public int W { get; set; }
    }

    private static readonly byte[] Salt = "Breezy.SessionVault.1"u8.ToArray();
    private static string _lastJson = "";

    private static string FilePath => Path.Combine(Profiles.Dir, "session.bin");

    public static async Task SaveAsync(CoreWebView2 core)
    {
        try
        {
            var cookies = await core.CookieManager.GetCookiesAsync("");
            var entries = cookies.Where(c => c.IsSession).Select(c => new Entry
            {
                N = c.Name, V = c.Value, D = c.Domain, P = c.Path, S = c.IsSecure, H = c.IsHttpOnly, W = (int)c.SameSite,
            }).ToList();
            var json = JsonSerializer.Serialize(entries);
            if (json == _lastJson && File.Exists(FilePath)) return;
            var data = ProtectedData.Protect(System.Text.Encoding.UTF8.GetBytes(json), Salt, DataProtectionScope.CurrentUser);
            Directory.CreateDirectory(Profiles.Dir);
            var tmp = FilePath + ".tmp";
            await File.WriteAllBytesAsync(tmp, data);
            File.Move(tmp, FilePath, true);
            _lastJson = json;
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex, "zapis sesji stron");
        }
    }

    /// <summary>Oddaje silnikowi ciasteczka z poprzedniej sesji (zanim załaduje się pierwsza strona).</summary>
    public static void Restore(CoreWebView2 core)
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            var data = ProtectedData.Unprotect(File.ReadAllBytes(FilePath), Salt, DataProtectionScope.CurrentUser);
            var entries = JsonSerializer.Deserialize<List<Entry>>(data) ?? new List<Entry>();
            foreach (var e in entries)
            {
                try
                {
                    var cookie = core.CookieManager.CreateCookie(e.N, e.V, e.D, e.P);
                    cookie.IsSecure = e.S;
                    cookie.IsHttpOnly = e.H;
                    cookie.SameSite = (CoreWebView2CookieSameSiteKind)e.W;
                    core.CookieManager.AddOrUpdateCookie(cookie);
                }
                catch (ArgumentException)
                {
                    // nietypowe ciasteczko – pomijamy je, reszta się przywróci
                }
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex, "przywracanie sesji stron");
            Forget();
        }
    }

    public static void Forget()
    {
        _lastJson = "";
        try { File.Delete(FilePath); } catch { /* spróbujemy przy następnej okazji */ }
    }
}
