using System.Text.RegularExpressions;

namespace WindBrowser;

/// <summary>
/// Zamienia to, co wpisano w pasku adresu lub w polu wyszukiwania strony startowej, na adres do otwarcia:
/// adres internetowy (np. wp.pl, https://...) otwiera stronę, a zwykły tekst jest szukany
/// w wyszukiwarce z Ustawień (domyślnie Google; może to być też własny adres z {query}).
/// </summary>
internal static class SearchService
{
    private static readonly Regex SchemeRx = new(@"^(https?|file|ftp|about|view-source|edge|chrome):", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex DomainRx = new(@"^([\p{L}\p{N}-]+\.)+\p{L}{2,}$", RegexOptions.Compiled);
    private static readonly Regex Ipv4Rx = new(@"^\d{1,3}(\.\d{1,3}){3}$", RegexOptions.Compiled);
    private static readonly Regex PortRx = new(@":\d+$", RegexOptions.Compiled);

    /// <param name="raw">Tekst wpisany przez użytkownika.</param>
    /// <param name="settings">Ustawienia (wybrana wyszukiwarka).</param>
    public static string Resolve(string raw, AppSettings settings)
    {
        var text = (raw ?? "").Trim();
        if (text.Length == 0) return text;
        if (SchemeRx.IsMatch(text)) return text;
        if (LooksLikeAddress(text))
        {
            // własny komputer i urządzenia w sieci domowej (np. router) prawie nigdy nie mają https
            var host = PortRx.Replace(text.Split('/', '?', '#')[0], "");
            var local = Ipv4Rx.IsMatch(host) || host.Equals("localhost", StringComparison.OrdinalIgnoreCase);
            return (local ? "http://" : "https://") + text;
        }
        return settings.BuildSearchUrl(text);
    }

    /// <summary>Czy wpisany tekst otworzy stronę (true), czy zostanie wyszukany (false).</summary>
    public static bool IsAddress(string text) => SchemeRx.IsMatch(text.Trim()) || LooksLikeAddress(text.Trim());

    /// <summary>Adres bez odstępów, np. wp.pl, github.com/abc, localhost:3000, 192.168.0.1.</summary>
    public static bool LooksLikeAddress(string text)
    {
        if (text.Contains(' ')) return false;
        var host = PortRx.Replace(text.Split('/', '?', '#')[0], "");
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase)) return true;
        return Ipv4Rx.IsMatch(host) || DomainRx.IsMatch(host);
    }
}
