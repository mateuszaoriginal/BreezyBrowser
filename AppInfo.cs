using System.Reflection;

namespace WindBrowser;

/// <summary>
/// Nazwa i wersja programu w jednym miejscu.
/// Wersja jest czytana z samego programu (ustawia ją znacznik Version w WindBrowser.csproj),
/// więc okno, „O programie”, Ustawienia i strona startowa zawsze pokazują to samo.
/// </summary>
internal static class AppInfo
{
    public const string Name = "Breezy Browser";

    public static string Version { get; } = ReadVersion();

    private static string ReadVersion()
    {
        try
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            if (v != null) return $"{v.Major}.{v.Minor}.{Math.Max(v.Build, 0)}";
        }
        catch
        {
            // zostaje wartość awaryjna
        }
        return "1.1.6";
    }
}
