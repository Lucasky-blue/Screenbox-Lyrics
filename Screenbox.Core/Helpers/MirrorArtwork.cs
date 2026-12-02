using System;

namespace Screenbox.Core.Helpers;

/// <summary>Bounded, one-shot pixel preparation for the static mirrored presentation.</summary>
public static class MirrorArtwork
{
    /// <summary>Reflects a small square downwards and then reflects both rows to the right.</summary>
    public static byte[] Extend(byte[] pixels, int size)
    {
        Validate(pixels, size, 64);
        int width = size * 2;
        byte[] result = new byte[width * width * 4];
        for (int y = 0; y < width; y++)
        for (int x = 0; x < width; x++)
        {
            int sx = x < size ? x : width - 1 - x;
            int sy = y < size ? y : width - 1 - y;
            Buffer.BlockCopy(pixels, (sy * size + sx) * 4, result, (y * width + x) * 4, 4);
        }
        return result;
    }

    /// <summary>Creates a premultiplied, feathered cover for a WriteableBitmap without modifying the source.</summary>
    public static byte[] Feather(byte[] pixels, int size)
    {
        Validate(pixels, size, 1024);
        byte[] result = new byte[pixels.Length];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            double u = (double)x / Math.Max(1, size - 1);
            double v = (double)y / Math.Max(1, size - 1);
            double mask = Smooth(u / 0.05) * Smooth((1 - u) / 0.30)
                * Smooth(v / 0.32) * Smooth((1 - v) / 0.36);
            int index = (y * size + x) * 4;
            double alpha = pixels[index + 3] / 255.0 * mask;
            for (int c = 0; c < 3; c++) result[index + c] = (byte)Math.Round(pixels[index + c] * alpha);
            result[index + 3] = (byte)Math.Round(255 * alpha);
        }
        return result;
    }

    /// <summary>Classifies artwork brightness for text and controls, ignoring transparent pixels.</summary>
    public static bool IsLight(byte[] pixels)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        double brightness = 0, weight = 0;
        for (int i = 0; i + 3 < pixels.Length; i += 4)
        {
            double alpha = pixels[i + 3] / 255.0;
            brightness += (0.2126 * pixels[i + 2] + 0.7152 * pixels[i + 1] + 0.0722 * pixels[i]) * alpha;
            weight += alpha;
        }
        return weight > 0 && brightness / weight >= 150;
    }

    private static double Smooth(double value)
    {
        double t = Math.Clamp(value, 0, 1);
        return t * t * (3 - 2 * t);
    }

    private static void Validate(byte[] pixels, int size, int maximum)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        if (size < 1 || size > maximum || pixels.Length != size * size * 4)
            throw new ArgumentOutOfRangeException(nameof(size));
    }
}