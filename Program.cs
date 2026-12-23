namespace WindBrowser;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // Żaden błąd nie pokazuje systemowego okna „Wystąpił nieobsługiwany wyjątek”: trafia do dziennika,
        // a użytkownik widzi krótki komunikat. Musi być ustawione przed utworzeniem pierwszego okna.
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ErrorLog.Report(e.Exception, "wyjątek w oknie (ThreadException)");
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            ErrorLog.Write(e.ExceptionObject as Exception, "nieobsłużony wyjątek (domena aplikacji)");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            ErrorLog.Report(e.Exception, "zadanie w tle");
            e.SetObserved();
        };

        // Dane ze starej wersji (Wind Browser) kopiowane jednorazowo do folderu Breezy Browser.
        Profiles.MigrateLegacyData();

        // Każdy profil to osobny katalog z ustawieniami, historią, zakładkami i ciasteczkami.
        var profile = Profiles.DefaultName;
        var isPrivate = false;
        foreach (var arg in args)
        {
            if (arg.Equals("--private", StringComparison.OrdinalIgnoreCase))
                isPrivate = true;
            if (arg.StartsWith("--profile=", StringComparison.OrdinalIgnoreCase))
                profile = arg["--profile=".Length..].Trim('"');
        }
        Profiles.Use(profile);

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm(isPrivate));
    }
}
