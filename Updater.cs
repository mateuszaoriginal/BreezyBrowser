using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;

namespace WindBrowser;

internal sealed record UpdateInfo(Version Version, string Tag, string AssetUrl, string AssetName, long Size, string PageUrl);

internal enum UpdateState { Idle, Checking, UpToDate, Available, Downloading, Installing, Error }

/// <summary>
/// Aktualizacje z GitHub Releases: sprawdza najnowsze wydanie, pobiera instalator (BreezyBrowser-Setup-x.y.z.exe)
/// i uruchamia go po cichu na istniejącej instalacji (to samo AppId, więc bez dubli i z zachowaniem danych w
/// %AppData%\BreezyBrowser), po czym program uruchamia się ponownie.
/// </summary>
internal static class Updater
{
    public const string Repo = "mateuszaoriginal/BreezyBrowser";
    public const string ReleasesPage = "https://github.com/" + Repo + "/releases";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("BreezyBrowser/" + AppInfo.Version);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static Version Current =>
        Version.TryParse(AppInfo.Version, out var v) ? v : new Version(0, 0, 0);

    /// <summary>Program zainstalowany instalatorem (obok pliku .exe leży unins000.exe); wersja przenośna nie.</summary>
    public static bool IsInstalled => File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));

    private static bool TrustedHost(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == "https" &&
        (u.Host == "github.com" || u.Host.EndsWith(".github.com") || u.Host.EndsWith(".githubusercontent.com"));

    /// <summary>Zwraca nowsze wydanie albo null, gdy mamy już najnowszą wersję. Błąd sieci to wyjątek.</summary>
    public static async Task<UpdateInfo?> CheckAsync(CancellationToken ct = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));

        using var response = await Http.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest", timeout.Token);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null; // brak wydań
        response.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token));
        var root = doc.RootElement;
        var tag = root.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var version)) return null;
        if (version <= Current) return null;

        var page = root.TryGetProperty("html_url", out var h) ? h.GetString() ?? ReleasesPage : ReleasesPage;
        if (root.TryGetProperty("assets", out var assets))
        {
            foreach (var asset in assets.EnumerateArray())
            {
                var name = asset.GetProperty("name").GetString() ?? "";
                var url = asset.GetProperty("browser_download_url").GetString() ?? "";
                if (name.StartsWith("BreezyBrowser-Setup-", StringComparison.OrdinalIgnoreCase) &&
                    name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && TrustedHost(url))
                {
                    var size = asset.TryGetProperty("size", out var s) ? s.GetInt64() : 0;
                    return new UpdateInfo(version, tag, url, name, size, page);
                }
            }
        }
        return new UpdateInfo(version, tag, "", "", 0, page); // wydanie bez instalatora: tylko strona wydania
    }

    public static async Task<string> DownloadAsync(UpdateInfo info, IProgress<double> progress, CancellationToken ct = default)
    {
        if (!TrustedHost(info.AssetUrl)) throw new InvalidOperationException("Nieprawidłowy adres pliku aktualizacji.");

        var dir = Path.Combine(Path.GetTempPath(), "BreezyUpdate");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, Path.GetFileName(info.AssetName));

        using var response = await Http.GetAsync(info.AssetUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength ?? info.Size;

        await using (var input = await response.Content.ReadAsStreamAsync(ct))
        await using (var output = File.Create(path))
        {
            var buffer = new byte[81920];
            long done = 0;
            int read;
            while ((read = await input.ReadAsync(buffer, ct)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read), ct);
                done += read;
                if (total > 0) progress.Report((double)done / total);
            }
        }

        if (info.Size > 0 && new FileInfo(path).Length != info.Size)
        {
            File.Delete(path);
            throw new IOException("Pobrany plik jest niekompletny. Spróbuj ponownie.");
        }
        return path;
    }

    /// <summary>Uruchamia instalator po cichu, a po jego zakończeniu włącza program ponownie.</summary>
    public static void LaunchInstaller(string installerPath)
    {
        var exe = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "BreezyBrowser.exe");
        var args = "/c \"\"" + installerPath + "\" /SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS" +
                   " && start \"\" \"" + exe + "\"\"";
        Process.Start(new ProcessStartInfo("cmd.exe", args) { CreateNoWindow = true, UseShellExecute = false });
    }
}

/// <summary>Stan sprawdzania i instalowania aktualizacji, wspólny dla okna „O programie” i Ustawień.</summary>
internal sealed class UpdateFlow
{
    private bool _busy;

    public UpdateState State { get; private set; } = UpdateState.Idle;
    public string Text { get; private set; } = "";
    public UpdateInfo? Info { get; private set; }
    public double Progress { get; private set; }

    public event Action? Changed;

    private void Set(UpdateState state, string text)
    {
        State = state;
        Text = text;
        Changed?.Invoke();
    }

    public async Task CheckAsync()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            Set(UpdateState.Checking, "Sprawdzam, czy jest nowsza wersja…");
            var info = await Updater.CheckAsync();
            Info = info;
            if (info == null)
                Set(UpdateState.UpToDate, $"Masz najnowszą wersję ({AppInfo.Version}).");
            else if (info.AssetUrl.Length == 0)
                Set(UpdateState.Available, $"Jest nowa wersja {info.Version}, ale wydanie nie zawiera instalatora. Otwórz stronę wydania.");
            else if (!Updater.IsInstalled)
                Set(UpdateState.Available, $"Jest nowa wersja {info.Version}. To wersja przenośna, więc pobierz nową ze strony wydania.");
            else
                Set(UpdateState.Available, $"Jest nowa wersja {info.Version}. Dane i ustawienia zostaną zachowane.");
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex, "sprawdzanie aktualizacji");
            Set(UpdateState.Error, "Nie udało się sprawdzić aktualizacji. Sprawdź połączenie z internetem i spróbuj ponownie.");
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>Pobiera i instaluje aktualizację. Zwraca true, gdy instalator ruszył i program powinien się zamknąć.</summary>
    public async Task<bool> InstallAsync()
    {
        var info = Info;
        if (info == null || _busy) return false;

        if (info.AssetUrl.Length == 0 || !Updater.IsInstalled)
        {
            try { Process.Start(new ProcessStartInfo(info.PageUrl) { UseShellExecute = true }); } catch { /* brak przeglądarki */ }
            return false;
        }

        _busy = true;
        try
        {
            Progress = 0;
            Set(UpdateState.Downloading, "Pobieram aktualizację…");
            var progress = new Progress<double>(p =>
            {
                Progress = p;
                Text = $"Pobieram aktualizację… {p:P0}";
                Changed?.Invoke();
            });
            var path = await Updater.DownloadAsync(info, progress);
            Set(UpdateState.Installing, "Instaluję i uruchamiam program ponownie…");
            Updater.LaunchInstaller(path);
            return true;
        }
        catch (Exception ex)
        {
            ErrorLog.Write(ex, "instalowanie aktualizacji");
            Set(UpdateState.Error, "Nie udało się pobrać aktualizacji. Spróbuj ponownie lub pobierz ją ze strony wydania.");
            return false;
        }
        finally
        {
            _busy = false;
        }
    }
}
