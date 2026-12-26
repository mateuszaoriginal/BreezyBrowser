using System.Diagnostics;
using System.Text.Json;

namespace WindBrowser;

/// <summary>Profile użytkownika: %AppData%\BreezyBrowser\Profiles\&lt;nazwa&gt;\</summary>
internal static class Profiles
{
    public const string DefaultName = "Domyślny";

    /// <summary>Nazwa folderu danych z wersji 1.0.x (program nazywał się wtedy Wind Browser).</summary>
    private const string LegacyFolderName = "WindBrowser";

    public static string Current { get; private set; } = DefaultName;

    private static string AppData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    public static string Root => Path.Combine(AppData, "BreezyBrowser");

    public static string ProfilesRoot => Path.Combine(Root, "Profiles");
    public static string Dir => Path.Combine(ProfilesRoot, Current);
    public static string WebViewDir => Path.Combine(Dir, "WebView2");

    /// <summary>Folder z własną tapetą strony startowej (kopia wybranego zdjęcia).</summary>
    public static string WallpaperDir => Path.Combine(Dir, "Wallpaper");

    /// <summary>
    /// Przy pierwszym uruchomieniu nowej wersji kopiuje dane (zakładki, historia, ustawienia, hasła, ciasteczka)
    /// ze starego folderu WindBrowser do BreezyBrowser. Stary folder zostaje nietknięty jako kopia zapasowa.
    /// Kopia robi się tylko raz: gdy folder BreezyBrowser już istnieje, nic się nie dzieje.
    /// </summary>
    public static void MigrateLegacyData()
    {
        try
        {
            var legacy = Path.Combine(AppData, LegacyFolderName);
            if (!Directory.Exists(legacy) || Directory.Exists(Root)) return;
            CopyDirectory(legacy, Root);
        }
        catch
        {
            // jeśli kopiowanie się nie uda, program zaczyna z czystym profilem – stare dane nie giną
        }
    }

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.GetFiles(source))
        {
            try
            {
                File.Copy(file, Path.Combine(target, Path.GetFileName(file)), false);
            }
            catch
            {
                // pliki zablokowane przez inny proces pomijamy
            }
        }
        foreach (var dir in Directory.GetDirectories(source))
            CopyDirectory(dir, Path.Combine(target, Path.GetFileName(dir)));
    }

    public static void Use(string name)
    {
        Current = Sanitize(name);
        Directory.CreateDirectory(Dir);
    }

    public static string Sanitize(string? name)
    {
        var bad = Path.GetInvalidFileNameChars();
        var clean = new string((name ?? "").Where(c => !bad.Contains(c)).ToArray()).Trim().TrimEnd('.');
        if (clean.Length > 30) clean = clean[..30].Trim();
        return clean.Length == 0 ? DefaultName : clean;
    }

    public static List<string> All()
    {
        var list = new List<string>();
        try
        {
            if (Directory.Exists(ProfilesRoot))
            {
                foreach (var dir in Directory.GetDirectories(ProfilesRoot))
                    list.Add(Path.GetFileName(dir));
            }
        }
        catch
        {
            // brak dostępu – pokażemy tylko bieżący profil
        }

        if (!list.Contains(DefaultName)) list.Add(DefaultName);
        if (!list.Contains(Current)) list.Add(Current);
        list.Sort(StringComparer.CurrentCultureIgnoreCase);
        return list;
    }

    /// <summary>Uruchamia okno prywatne (InPrivate) dla bieżącego profilu.</summary>
    public static void LaunchPrivate()
    {
        var exe = Environment.ProcessPath ?? Application.ExecutablePath;
        Process.Start(new ProcessStartInfo(exe, $"--profile=\"{Current}\" --private") { UseShellExecute = false });
    }

    /// <summary>Uruchamia nowe okno przeglądarki z wybranym profilem.</summary>
    public static void Launch(string name)
    {
        var clean = Sanitize(name);
        Directory.CreateDirectory(Path.Combine(ProfilesRoot, clean));
        var exe = Environment.ProcessPath ?? Application.ExecutablePath;
        Process.Start(new ProcessStartInfo(exe, $"--profile=\"{clean}\"") { UseShellExecute = false });
    }
}

/// <summary>Zapis i odczyt małych plików JSON (ustawienia, zakładki, historia).</summary>
internal static class Json
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static T Read<T>(string path) where T : new()
    {
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize<T>(File.ReadAllText(path)) ?? new T();
        }
        catch
        {
            // uszkodzony plik – zaczynamy od pustych danych
        }
        return new T();
    }

    /// <summary>Czas ostatniego zapisu pliku (default, gdy go nie ma) – do wykrywania zmian z innego okna.</summary>
    public static DateTime Stamp(string path)
    {
        try { return File.Exists(path) ? File.GetLastWriteTimeUtc(path) : default; }
        catch { return default; }
    }

    public static void Write<T>(string path, T value)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(value, Options));
            File.Move(tmp, path, true);
        }
        catch
        {
            // brak zapisu nie może zatrzymać przeglądarki
        }
    }
}

internal static class Fmt
{
    /// <summary>Polska odmiana: 1 karta, 3 karty, 5 kart, 22 karty.</summary>
    public static string Count(int n, string one, string few, string many)
    {
        var word = n == 1 ? one : n % 10 is >= 2 and <= 4 && n % 100 is < 12 or > 14 ? few : many;
        return n + " " + word;
    }

    public static string Bytes(long bytes)
    {
        if (bytes < 0) bytes = 0;
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double v = bytes;
        var i = 0;
        while (v >= 1024 && i < units.Length - 1)
        {
            v /= 1024;
            i++;
        }
        return i == 0 ? $"{v:0} {units[i]}" : $"{v:0.#} {units[i]}";
    }
}
