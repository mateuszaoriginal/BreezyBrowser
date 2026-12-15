using System.Text;

namespace WindBrowser;

/// <summary>
/// Dziennik błędów: każdy nieoczekiwany błąd trafia do pliku %AppData%\BreezyBrowser\Logs\breezy-RRRR-MM-DD.log,
/// a użytkownik zamiast okna z wyjątkiem widzi krótki, przyjazny komunikat.
/// </summary>
internal static class ErrorLog
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, long> LastLogged = new();
    private static long _lastNotice;

    public static string Dir => Path.Combine(Profiles.Root, "Logs");

    /// <summary>Wywoływane (z dowolnego wątku), gdy warto pokazać użytkownikowi komunikat.</summary>
    public static event Action<string>? Notice;

    /// <summary>Zapisuje błąd w dzienniku. Nigdy nie rzuca wyjątku.</summary>
    public static void Write(Exception? ex, string where)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Dir);
                var file = Path.Combine(Dir, $"breezy-{DateTime.Now:yyyy-MM-dd}.log");
                var sb = new StringBuilder();
                sb.Append('[').Append(DateTime.Now.ToString("HH:mm:ss")).Append("] ")
                  .Append(AppInfo.Name).Append(' ').Append(AppInfo.Version).Append(" | ").Append(where).AppendLine();
                sb.AppendLine(ex?.ToString() ?? "(brak szczegółów)");
                sb.AppendLine();
                File.AppendAllText(file, sb.ToString(), Encoding.UTF8);
                Cleanup();
            }
        }
        catch
        {
            // dziennik nie może sam psuć programu
        }
    }

    /// <summary>Zapisuje błąd i pokazuje użytkownikowi komunikat (nie częściej niż co kilka sekund).</summary>
    public static void Report(Exception? ex, string where)
    {
        Write(ex, where);
        try
        {
            var now = Environment.TickCount64;
            lock (Gate)
            {
                if (now - _lastNotice < 8000) return;
                _lastNotice = now;
            }
            Notice?.Invoke("Coś poszło nie tak, ale program działa dalej. Szczegóły zapisano w dzienniku.");
        }
        catch
        {
            // komunikat jest dodatkiem
        }
    }

    /// <summary>
    /// Błąd rysowania: do dziennika trafia najwyżej raz na 30 s z danego miejsca (rysowanie powtarza się wiele razy
    /// na sekundę), a użytkownik nie dostaje komunikatu, bo kontrolka sama się odrysuje.
    /// </summary>
    public static void Paint(Exception ex, string control)
    {
        var now = Environment.TickCount64;
        lock (Gate)
        {
            if (LastLogged.TryGetValue(control, out var last) && now - last < 30000) return;
            LastLogged[control] = now;
        }
        Write(ex, "rysowanie: " + control);
    }

    /// <summary>Usuwa dzienniki starsze niż 14 dni.</summary>
    private static void Cleanup()
    {
        try
        {
            foreach (var f in Directory.GetFiles(Dir, "breezy-*.log"))
            {
                if (File.GetLastWriteTime(f) < DateTime.Now.AddDays(-14)) File.Delete(f);
            }
        }
        catch
        {
            // nieważne
        }
    }
}
