namespace WindBrowser;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // Dane ze starej wersji (Wind Browser) kopiowane jednorazowo do folderu Breezy Browser.
        Profiles.MigrateLegacyData();

        // Każdy profil to osobny katalog z ustawieniami, historią, zakładkami i ciasteczkami.
        var profile = Profiles.DefaultName;
        foreach (var arg in args)
        {
            if (arg.StartsWith("--profile=", StringComparison.OrdinalIgnoreCase))
                profile = arg["--profile=".Length..].Trim('"');
        }
        Profiles.Use(profile);

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
