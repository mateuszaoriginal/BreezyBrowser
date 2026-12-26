using Microsoft.Web.WebView2.Core;

namespace WindBrowser;

/// <summary>Problem z otwarciem strony: co pokazać i co można z tym zrobić.</summary>
internal sealed record PageProblem(IconKind Icon, string Title, string Detail, string Code)
{
    /// <summary>Po powrocie internetu strona odświeży się sama.</summary>
    public bool WaitsForNetwork { get; init; }
    /// <summary>Zatrzymał się cały silnik, a nie tylko ta strona.</summary>
    public bool EngineStopped { get; init; }

    /// <summary>
    /// Błędy sieci opisane zwykłym językiem. Null = to nie jest nasz przypadek: strona sama pokazuje swój błąd (np. 404),
    /// a ostrzeżenia o certyfikacie zostają w silniku, bo tam można świadomie zdecydować, co dalej.
    /// </summary>
    public static PageProblem? From(CoreWebView2WebErrorStatus status, string url)
    {
        var host = IconCache.HostOf(url);
        if (host.Length == 0) host = "ta strona";
        return status switch
        {
            CoreWebView2WebErrorStatus.HostNameNotResolved => new(IconKind.Globe, "Nie znaleziono strony",
                $"Adres „{host}” nie istnieje albo nie ma połączenia z internetem. Sprawdź, czy w adresie nie ma literówki.", "brak adresu serwera (DNS)")
            { WaitsForNetwork = true },
            CoreWebView2WebErrorStatus.Disconnected => new(IconKind.WifiOff, "Brak połączenia z internetem",
                "Sprawdź Wi-Fi lub kabel. Gdy internet wróci, strona otworzy się sama.", "rozłączono")
            { WaitsForNetwork = true },
            CoreWebView2WebErrorStatus.CannotConnect or CoreWebView2WebErrorStatus.ServerUnreachable => new(IconKind.WifiOff, "Nie można połączyć się ze stroną",
                $"Serwer „{host}” nie odpowiada. Może mieć przerwę albo blokuje połączenia.", "brak odpowiedzi serwera")
            { WaitsForNetwork = true },
            CoreWebView2WebErrorStatus.Timeout => new(IconKind.History, "Strona zbyt długo nie odpowiada",
                $"„{host}” nie odpowiada na czas. Spróbuj ponownie za chwilę.", "przekroczono czas oczekiwania")
            { WaitsForNetwork = true },
            CoreWebView2WebErrorStatus.ConnectionAborted or CoreWebView2WebErrorStatus.ConnectionReset => new(IconKind.WifiOff, "Połączenie zostało przerwane",
                $"Połączenie z „{host}” zerwało się w trakcie ładowania.", "połączenie przerwane"),
            CoreWebView2WebErrorStatus.ErrorHttpInvalidServerResponse => new(IconKind.Broken, "Strona odesłała błędną odpowiedź",
                $"Serwer „{host}” odpowiedział w sposób, którego nie da się odczytać.", "błędna odpowiedź serwera"),
            CoreWebView2WebErrorStatus.RedirectFailed => new(IconKind.Broken, "Strona przekierowuje w kółko",
                $"„{host}” odsyła ciągle na kolejne adresy. Często pomaga usunięcie danych tej witryny (kłódka w pasku adresu).", "zbyt wiele przekierowań"),
            _ => null,
        };
    }

    public static readonly PageProblem Crashed = new(IconKind.Broken, "Ta karta przestała działać",
        "Strona zużyła za dużo zasobów albo trafiła na błąd. Pozostałe karty działają dalej.", "proces karty został zatrzymany");

    public static readonly PageProblem EngineDown = new(IconKind.Broken, "Silnik przeglądarki się zatrzymał",
        "Uruchomię go ponownie i otworzę tę stronę od nowa.", "proces silnika został zatrzymany") { EngineStopped = true };
}

/// <summary>
/// Czytelny ekran błędu w stylu Breezy zamiast szarej strony silnika. Leży nad stroną (nie jest osobnym adresem),
/// więc „Wstecz” i historia działają normalnie.
/// </summary>
internal sealed class PageOverlay : ChromeControl, IAnimated
{
    private readonly PillButton _retry = new() { Label = "Spróbuj ponownie", Kind = ButtonKind.Primary };
    private readonly PillButton _other = new() { Label = "Wyszukaj ten adres" };
    private PageProblem? _problem;
    private float _t = 1f;

    public event Action? Retry;
    public event Action? Search;

    public PageOverlay()
    {
        Visible = false;
        Dock = DockStyle.Fill;
        Controls.Add(_retry);
        Controls.Add(_other);
        _retry.Click += (_, _) => Retry?.Invoke();
        _other.Click += (_, _) => Search?.Invoke();
    }

    public PageProblem? Problem => _problem;

    public void ShowProblem(PageProblem problem)
    {
        var fresh = !Visible || _problem != problem;
        _problem = problem;
        _other.Visible = !problem.EngineStopped && problem != PageProblem.Crashed;
        OnThemeChanged();
        Visible = true;
        BringToFront();
        PerformLayout();
        if (fresh && AnimClock.Enabled)
        {
            _t = 0f;
            AnimClock.Request(this);
        }
        Invalidate();
    }

    public void HideProblem()
    {
        _problem = null;
        AnimClock.Cancel(this);
        if (Visible) Visible = false;
    }

    protected override void OnThemeChanged()
    {
        Backdrop = Theme.Flat(Theme.PageBack);
        BackColor = Backdrop.Value;
        foreach (var b in new[] { _retry, _other })
        {
            b.Backdrop = Backdrop;
            b.Theme = Theme;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) AnimClock.Cancel(this);
        base.Dispose(disposing);
    }

    public bool Step(float dt)
    {
        if (IsDisposed || !Visible) return false;
        _t = Math.Min(1f, _t + dt / 0.55f);
        PerformLayout();
        Invalidate();
        return _t < 1f;
    }

    private float Rise => (1f - AnimClock.EaseOut(_t)) * 18f * Sc;
    private float Middle => Height / 2f - 40f * Sc;

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        var h = (int)(42 * Sc);
        var w1 = (int)(190 * Sc);
        var w2 = (int)(190 * Sc);
        var gap = (int)(12 * Sc);
        var top = (int)(Middle + 118f * Sc + Rise);
        var total = _other.Visible || (_problem is { EngineStopped: false } && _problem != PageProblem.Crashed) ? w1 + gap + w2 : w1;
        var x = (Width - total) / 2;
        _retry.SetBounds(x, top, w1, h);
        _other.SetBounds(x + w1 + gap, top, w2, h);
    }

    protected override void PaintChrome(PaintEventArgs e)
    {
        var g = e.Graphics;
        Begin(g);
        if (_problem == null) return;
        var sc = Sc;
        var t = AnimClock.EaseOut(_t);
        var cx = Width / 2f;
        var y = Middle + Rise;

        // miękkie światło i trzy spokojne smugi wiatru za ikoną
        using (var glow = new System.Drawing.Drawing2D.GraphicsPath())
        {
            glow.AddEllipse(cx - 300f * sc, y - 270f * sc, 600f * sc, 370f * sc);
            var center = Color.FromArgb((int)((Theme.Dark ? 34 : 40) * t), Theme.Accent);
            using var brush = new System.Drawing.Drawing2D.PathGradientBrush(glow) { CenterColor = center, SurroundColors = new[] { Color.FromArgb(0, center) } };
            g.FillPath(brush, glow);
        }
        var badge = new RectangleF(cx - 42f * sc, y - 130f * sc, 84f * sc, 84f * sc);
        using (var fill = new SolidBrush(AnimClock.Fade(Theme.Chip, t))) g.FillEllipse(fill, badge);
        using (var ring = new Pen(AnimClock.Fade(Color.FromArgb(90, Theme.Accent), t), 1.2f * sc)) g.DrawEllipse(ring, badge);
        Icons.Draw(g, _problem.Icon, RectangleF.Inflate(badge, -24f * sc, -24f * sc), AnimClock.Fade(Theme.Accent, t));

        var width = Math.Min(Width - 60f * sc, 620f * sc);
        using (var tb = new SolidBrush(AnimClock.Fade(Theme.Text, t)))
            g.DrawString(_problem.Title, UiFonts.Hero, tb, new RectangleF(cx - width / 2f, y - 30f * sc, width, 48f * sc), Gfx.CenterFmt);
        using (var db = new SolidBrush(AnimClock.Fade(Theme.TextDim, t)))
        {
            using var fmt = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord };
            g.DrawString(_problem.Detail, UiFonts.Body, db, new RectangleF(cx - width / 2f, y + 28f * sc, width, 70f * sc), fmt);
            using var small = new SolidBrush(AnimClock.Fade(Color.FromArgb(170, Theme.TextDim), t));
            g.DrawString("Szczegóły: " + _problem.Code, UiFonts.Small, small,
                new RectangleF(cx - width / 2f, y + 172f * sc, width, 24f * sc), Gfx.CenterFmt);
        }
    }
}
