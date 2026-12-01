using System;

namespace Screenbox.Core.Helpers;

/// <summary>Pure geometry and easing for centered lyric following.</summary>
public static class LyricsMotion
{
    /// <summary>Centers ordinary lines; keeps the beginning of exceptionally tall lines visible.</summary>
    public static double TargetOffset(double top, double height, double viewport, double maximum) =>
        Math.Clamp(top - Math.Max(0, (viewport - height) / 2), 0, Math.Max(0, maximum));

    /// <summary>Cubic ease-out with exact endpoints and bounded input.</summary>
    public static double Ease(double progress)
    {
        double remaining = 1 - Math.Clamp(progress, 0, 1);
        return 1 - remaining * remaining * remaining;
    }
}