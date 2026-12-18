using Microsoft.Web.WebView2.Core;

namespace WindBrowser;

/// <summary>
/// Prosty filtr reklam i trackerów: blokuje zapytania do znanych domen reklamowych
/// (razem z poddomenami) oraz kilka charakterystycznych adresów.
/// To podstawowa lista – nie zastępuje rozbudowanych list typu EasyList.
/// </summary>
internal sealed class AdBlocker
{
    private static readonly HashSet<string> Domains = new(StringComparer.OrdinalIgnoreCase)
    {
        // Google / DoubleClick
        "doubleclick.net", "googlesyndication.com", "googleadservices.com", "googletagservices.com",
        "google-analytics.com", "adservice.google.com", "2mdn.net", "admob.com",
        // sieci reklamowe
        "adnxs.com", "adsrvr.org", "advertising.com", "adform.net", "criteo.com", "criteo.net",
        "taboola.com", "outbrain.com", "rubiconproject.com", "pubmatic.com", "openx.net",
        "casalemedia.com", "indexww.com", "moatads.com", "amazon-adsystem.com", "media.net",
        "smartadserver.com", "teads.tv", "yieldmo.com", "sharethrough.com", "bidswitch.net",
        "contextweb.com", "33across.com", "lijit.com", "sovrn.com", "adcolony.com", "mathtag.com",
        "serving-sys.com", "adroll.com", "tapad.com", "zedo.com", "revcontent.com", "mgid.com",
        "yahoo-ads.com", "adsymptotic.com", "adtechus.com", "adtech.de", "adition.com",
        // reklamy pop-up i agresywne
        "popads.net", "propellerads.com", "exoclick.com", "trafficjunky.com", "adsterra.com",
        "onclickads.net", "popcash.net", "juicyads.com",
        // trackery i pomiar
        "scorecardresearch.com", "quantserve.com", "bluekai.com", "krxd.net", "demdex.net",
        "everesttech.net", "rlcdn.com", "turn.com", "adobedtm.com", "omtrdc.net", "chartbeat.net",
        "an.facebook.com", "ads.twitter.com", "analytics.twitter.com", "ads.linkedin.com",
        // dodatkowe sieci i trackery
        "adsafeprotected.com", "doubleverify.com", "hotjar.com", "mouseflow.com", "crazyegg.com",
        "trc.taboola.com", "adnxs.com", "serving-sys.com", "flashtalking.com", "innovid.com",
        "pubmatic.com", "improvedigital.com", "smaato.net", "inmobi.com", "applovin.com", "unityads.unity3d.com",
        "ads.yahoo.com", "advertising.yahoo.com", "ads.linkedin.com", "ads-api.twitter.com", "static.ads-twitter.com",
        "ads.tiktok.com", "analytics.tiktok.com", "ads.pinterest.com", "ads.reddit.com", "adsmoloco.com",
        // Polska
        "adocean.pl", "gemius.pl", "gemius.com", "adkontekst.pl", "ads.onet.pl", "ads.wp.pl", "adocean-global.com",
        "stat.interia.pl", "ad.interia.pl", "ads.allegro.pl", "ssp.onet.pl", "dsp.wp.pl",
    };

    private static readonly string[] UrlFragments =
    {
        "/pagead/", "/adsbygoogle.js", "/ads/ga-audiences",
    };

    /// <param name="isMainFrameDocument">True dla strony, do której użytkownik wszedł świadomie (nigdy jej nie blokujemy);
    /// dokumenty ładowane w ramkach (iframe) z domen reklamowych są blokowane.</param>
    public bool ShouldBlock(string url, CoreWebView2WebResourceContext context, bool isMainFrameDocument = false)
    {
        if (isMainFrameDocument) return false;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return false;

        var host = uri.IdnHost;
        while (true)
        {
            if (Domains.Contains(host)) return true;
            var dot = host.IndexOf('.');
            if (dot < 0) break;
            host = host[(dot + 1)..];
            if (host.IndexOf('.') < 0) break; // została sama końcówka (np. „com”)
        }

        var path = uri.AbsolutePath;
        foreach (var fragment in UrlFragments)
        {
            if (path.Contains(fragment, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}
