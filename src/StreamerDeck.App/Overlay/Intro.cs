namespace StreamerDeck.App.Overlay;

/// <summary>The start up sequence as functions of timeline seconds, which run <see cref="Speed"/> times faster than the clock.</summary>
public static class Intro
{
    public const double SplashEnd = 5, RevealStart = 7, End = 10, MusicFade = 4;
    public const double Rise = 40;
    /// <summary>Real length of the whole sequence. The music fade after it is in real seconds.</summary>
    public const double Duration = 5.5;
    public const double Speed = End / Duration;

    /// <summary>0 before <paramref name="from"/>, 1 after <paramref name="to"/>, smooth between.</summary>
    public static double Ramp(double t, double from, double to)
    {
        var x = Math.Clamp((t - from) / (to - from), 0, 1);
        return x * x * (3 - 2 * x);
    }

    /// <summary>How far the wipe has uncovered the wordmark.</summary>
    public static double Wipe(double t) => Ramp(t, 0.1, 1.2);
    public static double Panel(double t) => Ramp(t, 0.8, 1.8);
    /// <summary>The wordmark and panel start a little large and settle, then drift outwards while they hold.</summary>
    public static double Scale(double t) => 1.07 - 0.07 * Ramp(t, 0, 1.8) + 0.025 * Ramp(t, 1.8, SplashEnd);
    /// <summary>How far the name has folded into the D.</summary>
    public static double Collapse(double t) => Ramp(t, 2.4, 3.3);
    /// <summary>The flight through the D, slow at first and fastest at the end.</summary>
    public static double Fly(double t) => Math.Pow(Math.Clamp((t - 3.35) / 1.45, 0, 1), 1.7);
    /// <summary>The black cover over the UI background.</summary>
    public static double Cover(double t) => 1 - Ramp(t, SplashEnd, RevealStart);
    public static double Content(double t) => Ramp(t, RevealStart, End);

    /// <summary>One ring of light: it grows from <paramref name="start"/> and is gone 2.2 s later.</summary>
    public static (double Scale, double Opacity, double Angle) Ring(double t, double start)
    {
        var x = Math.Clamp((t - start) / 2.2, 0, 1);
        var opacity = Ramp(x, 0, 0.2) * (1 - Ramp(x, 0.45, 1));
        return (0.94 + 0.26 * (1 - (1 - x) * (1 - x)), opacity, -60 + 150 * x);
    }
}
