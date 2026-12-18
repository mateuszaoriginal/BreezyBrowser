using System.Diagnostics;

namespace WindBrowser;

/// <summary>Coś, co się animuje. Step zwraca true, dopóki animacja trwa.</summary>
internal interface IAnimated
{
    bool Step(float dt);
}

/// <summary>
/// Jeden wspólny zegar animacji interfejsu (karty, przyciski, menu).
/// Timer działa tylko wtedy, gdy coś się animuje (ok. 120–150 ms), a potem jest zatrzymany,
/// więc w bezruchu program nie zużywa procesora.
/// </summary>
internal static class AnimClock
{
    private static readonly System.Windows.Forms.Timer Timer = new() { Interval = 15 };
    private static readonly List<IAnimated> Active = new();
    private static long _last;

    static AnimClock()
    {
        Timer.Tick += (_, _) => Tick();
    }

    /// <summary>Przełącznik „Animacje” z Ustawień (wyłączony = wszystko zmienia się od razu).</summary>
    public static bool UserEnabled { get; set; } = true;

    /// <summary>False, gdy animacje wyłączono w Ustawieniach albo Windows ma wyłączone efekty animacji – wtedy zmiany są natychmiastowe.</summary>
    public static bool Enabled
    {
        get
        {
            if (!UserEnabled) return false;
            try { return SystemInformation.UIEffectsEnabled; }
            catch { return true; }
        }
    }

    public static void Request(IAnimated item)
    {
        if (!Active.Contains(item)) Active.Add(item);
        if (!Timer.Enabled)
        {
            _last = Stopwatch.GetTimestamp();
            Timer.Start();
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
        if (Active.Count == 0) Timer.Stop();
    }

    /// <summary>
    /// Przesuwa wartość w stronę celu (wygładzanie wykładnicze: ok. 95% drogi po ~120 ms).
    /// Zwraca true, jeśli wartość jeszcze nie doszła do celu.
    /// </summary>
    public static bool Move(ref float value, float target, float dt, float eps = 0.004f, float speed = 26f)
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

    /// <summary>Kolor z przezroczystością pomnożoną przez factor (0–1).</summary>
    public static Color Fade(Color c, float factor)
    {
        var a = (int)Math.Clamp(c.A * factor, 0f, 255f);
        return Color.FromArgb(a, c);
    }
}

/// <summary>Płynne pojawienie się menu (przezroczystość 0 → 1 w ok. 120 ms). Zawsze kończy z pełną widocznością.</summary>
internal sealed class MenuFader : IAnimated
{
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

    /// <summary>Menu nigdy nie może zostać półprzezroczyste ani niewidoczne (np. po przerwaniu animacji).</summary>
    public void Finish() => TrySet(1.0);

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
        _t += dt / 0.12f;
        if (_t >= 1f)
        {
            Finish();
            return false;
        }
        TrySet(1f - (1f - _t) * (1f - _t)); // łagodne wyhamowanie
        return true;
    }
}
