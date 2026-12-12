using System.Diagnostics;
using System.Text.Json;

namespace WindBrowser;

/// <summary>Profile użytkownika: %AppData%\WindBrowser\Profiles\&lt;nazwa&gt;\</summary>
internal static class Profiles
{
    public const string DefaultName = "Domyślny";

    public static string Current { get; private set; } = DefaultName;

    public static string Root => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WindBrowser");

    public static string ProfilesRoot => Path.Combine(Root, "Profiles");
    public static string Dir => Path.Combine(ProfilesRoot, Current);
    public static string WebViewDir => Path.Combine(Dir, "WebView2");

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
