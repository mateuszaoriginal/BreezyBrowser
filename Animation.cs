using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WindBrowser;

/// <summary>Coś, co się animuje. Step zwraca true, dopóki animacja trwa.</summary>
internal interface IAnimated
{
    bool Step(float dt);
}

/// <summary>
/// Jeden wspólny zegar animacji interfejsu (karty, przyciski, menu).
/// Timer działa tylko wtedy, gdy coś się animuje (ok. 250–450 ms), a potem jest zatrzymany,
/// więc w bezruchu program nie zużywa procesora.
/// </summary>
internal static class AnimClock
{
    [DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")]
    private static extern uint TimeBeginPeriod(uint milliseconds);

    [DllImport("winmm.dll", EntryPoint = "timeEndPeriod")]
    private static extern uint TimeEndPeriod(uint milliseconds);

    private static readonly System.Windows.Forms.Timer Timer = new() { Interval = 10 };
    private static bool _precise;
    private static readonly List<IAnimated> Active = new();
    private static long _last;

    static AnimClock()
    {
        Timer.Tick += (_, _) => Tick();
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    private static extern bool SystemParametersInfo(uint action, uint param, ref int value, uint flags);

    private const uint SpiGetClientAreaAnimation = 0x1042;

    /// <summary>Ruch z Ustawień: auto (jak w Windows), full (zawsze) albo reduced (ograniczony).</summary>
    public static string Mode { get; set; } = "auto";

    /// <summary>
    /// True, gdy w Windows wyłączono „Efekty animacji” (Ustawienia → Ułatwienia dostępu → Efekty wizualne).
    /// Odczytywane przy starcie i po zmianie ustawień systemu, a nie przy każdej klatce.
    /// </summary>
    public static bool SystemReduced { get; private set; } = ReadSystemReduced();

    private static bool ReadSystemReduced()
    {
        try
        {
            var on = 1;
            return SystemParametersInfo(SpiGetClientAreaAnimation, 0, ref on, 0) && on == 0;
        }
        catch { return false; }
    }

    /// <summary>Ponownie czyta ustawienie Windows; true, gdy się zmieniło.</summary>
    public static bool RefreshSystem()
    {
        var reduced = ReadSystemReduced();
        if (reduced == SystemReduced) return false;
        SystemReduced = reduced;
        return true;
    }

    /// <summary>False = ograniczony ruch: wszystkie zmiany są natychmiastowe.</summary>
    public static bool Enabled => Mode == "full" || (Mode != "reduced" && !SystemReduced);

    public static void Request(IAnimated item)
    {
        if (!Active.Contains(item)) Active.Add(item);
        if (!Timer.Enabled)
        {
            _last = Stopwatch.GetTimestamp();
            Precision(true);
            Timer.Start();
        }
    }

    /// <summary>
    /// Na czas animacji prosimy Windows o dokładniejszy zegar (bez tego klatki wypadają co 15–31 ms i ruch szarpie).
    /// Po animacji wraca zwykła dokładność, więc w bezruchu nic nie kosztuje.
    /// </summary>
    private static void Precision(bool on)
    {
        if (_precise == on) return;
        try
        {
            if (on) TimeBeginPeriod(1);
            else TimeEndPeriod(1);
            _precise = on;
        }
        catch
        {
            // bez winmm.dll animacje działają jak dawniej
        }
    }

    public static void Cancel(IAnimated item) => Active.Remove(item);

    private static void Tick()
    {
        var now = Stopwatch.GetTimestamp();
        var dt = (float)((now - _last) / (double)Stopwatch.Frequency);
        _last = now;
        if (dt > 0.05f) dt = 0.05f;

        for (var i = Active.Count - 1; i >= 0; i--)
        {
            if (i >= Active.Count) continue;
            bool again;
            try { again = Active[i].Step(dt); }
            catch { again = false; }
            if (!again && i < Active.Count) Active.RemoveAt(i);
        }
        if (Active.Count == 0)
        {
            Timer.Stop();
            Precision(false);
        }
    }

    /// <summary>
    /// Przesuwa wartość w stronę celu (wygładzanie wykładnicze: ok. 95% drogi po ~260 ms).
    /// Zwraca true, jeśli wartość jeszcze nie doszła do celu.
    /// </summary>
    public static bool Move(ref float value, float target, float dt, float eps = 0.004f, float speed = 11.5f)
    {
        if (!Enabled)
        {
            value = target;
            return false;
        }
        var d = target - value;
        if (MathF.Abs(d) <= eps)
        {
            value = target;
            return false;
        }
        value += d * (1f - MathF.Exp(-speed * dt));
        return true;
    }

    /// <summary>
    /// Sprężyna bez odbicia (tłumienie krytyczne): ruch łagodnie się rozpędza i miękko wyhamowuje, ok. 420 ms.
    /// Używana do kart. velocity to bieżąca prędkość (trzymana obok wartości).
    /// Zwraca true, dopóki ruch trwa.
    /// </summary>
    public static bool Spring(ref float value, ref float velocity, float target, float dt, float omega = 13f)
    {
        var d = value - target;
        if (!Enabled || (MathF.Abs(d) < 0.4f && MathF.Abs(velocity) < 6f))
        {
            value = target;
            velocity = 0f;
            return false;
        }
        var decay = MathF.Exp(-omega * dt);
        var temp = (velocity + omega * d) * dt;
        velocity = (velocity - omega * temp) * decay;
        value = target + (d + temp) * decay;
        return true;
    }

    /// <summary>Łagodny początek i koniec (0–1 → 0–1), do ruchów o stałym czasie.</summary>
    public static float EaseInOut(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t < 0.5f ? 4f * t * t * t : 1f - MathF.Pow(-2f * t + 2f, 3f) / 2f;
    }

    /// <summary>Szybszy początek i długie, miękkie wyhamowanie.</summary>
    public static float EaseOut(float t)
    {
        t = 1f - Math.Clamp(t, 0f, 1f);
        return 1f - t * t * t;
    }

    /// <summary>Kolor z przezroczystością pomnożoną przez factor (0–1).</summary>
    public static Color Fade(Color c, float factor)
    {
        var a = (int)Math.Clamp(c.A * factor, 0f, 255f);
        return Color.FromArgb(a, c);
    }
}

/// <summary>Płynne pojawienie się menu (ok. 220 ms). Zawsze kończy w docelowej, lekko przezroczystej postaci.</summary>
internal sealed class MenuFader : IAnimated
{
    /// <summary>Docelowa widoczność menu: odrobinę przezroczyste, ale tekst zostaje czytelny.</summary>
    public const double Translucency = 0.965;

    private readonly ToolStripDropDown _menu;
    private float _t;

    public MenuFader(ToolStripDropDown menu)
    {
        _menu = menu;
    }

    public void Start()
    {
        if (!AnimClock.Enabled)
        {
            Finish();
            return;
        }
        _t = 0f;
        TrySet(0.0);
        AnimClock.Request(this);
    }

    /// <summary>Przed pokazaniem menu: ustawia pełną przezroczystość, żeby nie błysnęło zanim ruszy animacja.</summary>
    public void Prime() => TrySet(0.0);

    /// <summary>Menu nigdy nie może zostać niewidoczne (np. po przerwaniu animacji).</summary>
    public void Finish() => TrySet(Translucency);

    private void TrySet(double opacity)
    {
        try
        {
            if (!_menu.IsDisposed) _menu.Opacity = opacity;
        }
        catch
        {
            // menu właśnie się zamyka
        }
    }

    public bool Step(float dt)
    {
        if (_menu.IsDisposed || !_menu.Visible)
        {
            Finish();
            return false;
        }
        _t += dt / 0.22f;
        if (_t >= 1f)
        {
            Finish();
            return false;
        }
        TrySet(Translucency * (1f - (1f - _t) * (1f - _t))); // łagodne wyhamowanie
        return true;
    }
}
