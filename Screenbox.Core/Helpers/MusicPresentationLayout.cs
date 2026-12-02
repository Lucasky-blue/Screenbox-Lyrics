using System;

namespace Screenbox.Core.Helpers;

/// <summary>Shared geometry for the mirrored artwork and text, in device-independent pixels.</summary>
public readonly record struct MusicPresentationLayout(
    bool Compact, double Scale, double Top, double Bottom, double Side,
    double CoverSize, double CoverLeft, double CoverTop)
{
    /// <summary>Responsive playback gutter, bounded to preserve room in narrow windows.</summary>
    public static double ControlsInset(double width)
    {
        width = double.IsFinite(width) ? Math.Max(0, width) : 0;
        return Math.Min(width * 0.08, Math.Clamp(width * 0.04, 16, 64));
    }

    /// <summary>Fits the presentation between player chrome, using both width and height.</summary>
    public static MusicPresentationLayout Calculate(double width, double height)
    {
        width = double.IsFinite(width) ? Math.Max(0, width) : 0;
        height = double.IsFinite(height) ? Math.Max(0, height) : 0;
        bool compact = width < 720 || height > width * 1.25;
        double topSafe = Math.Min(84, height * 0.20);
        double bottom = Math.Min(104, height * 0.24);
        double available = Math.Max(0, height - topSafe - bottom);
        double scale = Math.Clamp(Math.Min(width / 1280, available / 540), 0.55, 1.35);
        double top = topSafe + Math.Min(available * 0.12, 64 * scale);
        double side = 32 * scale;
        double size = Math.Max(0, Math.Min(width * 0.48, height - top - bottom));
        double left = Math.Max(0, (width * 0.50 - size) / 2);
        double coverTop = top + Math.Max(0, (height - top - bottom - size) / 2);
        return new(compact, scale, top, bottom, side, size, left, coverTop);
    }
}