using System;

namespace Screenbox.Core.Helpers;

/// <summary>Bounded, platform-independent artwork sampling for the music presentation.</summary>
public static class AlbumPalette
{
    /// <summary>Chooses a populated chromatic bucket, then ensures readable text on a dark backdrop.</summary>
    public static (byte R, byte G, byte B) ExtractAccent(byte[] bgra)
        => ExtractAccent(bgra, false);

    /// <summary>Extracts a cover-derived accent with a light-background alternative for mirror controls.</summary>
    public static (byte R, byte G, byte B) ExtractAccent(byte[] bgra, bool lightBackground)
    {
        ArgumentNullException.ThrowIfNull(bgra);
        var counts = new int[512];
        var red = new long[512];
        var green = new long[512];
        var blue = new long[512];
        for (int i = 0; i + 3 < bgra.Length; i += 4)
        {
            if (bgra[i + 3] < 128) continue;
            int r = bgra[i + 2], g = bgra[i + 1], b = bgra[i];
            int bucket = (r >> 5) * 64 + (g >> 5) * 8 + (b >> 5);
            counts[bucket]++;
            red[bucket] += r;
            green[bucket] += g;
            blue[bucket] += b;
        }

        double best = 0;
        int selected = -1;
        for (int i = 0; i < counts.Length; i++)
        {
            if (counts[i] == 0) continue;
            double r = (double)red[i] / counts[i], g = (double)green[i] / counts[i], b = (double)blue[i] / counts[i];
            double saturation = (Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b))) / 255;
            double score = Math.Log2(1 + counts[i]) * (0.005 + saturation * saturation * saturation);
            if (score > best) { best = score; selected = i; }
        }

        if (selected < 0) return lightBackground ? ((byte)75, (byte)60, (byte)100) : ((byte)209, (byte)197, (byte)233);
        double rr = (double)red[selected] / counts[selected];
        double gg = (double)green[selected] / counts[selected];
        double bb = (double)blue[selected] / counts[selected];
        if (lightBackground)
        {
            // Preserve hue while providing contrast against a conservative light gray reference.
            while ((Luminance(200, 200, 200) + 0.05) / (Luminance(rr, gg, bb) + 0.05) < 4.5)
            {
                rr *= 0.92;
                gg *= 0.92;
                bb *= 0.92;
            }
            return ((byte)Math.Floor(rr), (byte)Math.Floor(gg), (byte)Math.Floor(bb));
        }
        // Conservative upper bound for the heavily dimmed artwork background (#505050).
        while ((Luminance(rr, gg, bb) + 0.05) / (Luminance(80, 80, 80) + 0.05) < 4.5)
        {
            rr += (255 - rr) * 0.08;
            gg += (255 - gg) * 0.08;
            bb += (255 - bb) * 0.08;
        }
        return ((byte)Math.Ceiling(rr), (byte)Math.Ceiling(gg), (byte)Math.Ceiling(bb));
    }

    private static double Luminance(double r, double g, double b)
    {
        static double Linear(double value) => value / 255 <= 0.04045 ? value / 3294.6 : Math.Pow((value / 255 + 0.055) / 1.055, 2.4);
        return 0.2126 * Linear(r) + 0.7152 * Linear(g) + 0.0722 * Linear(b);
    }

    /// <summary>Blurs a small decoded BGRA image; never processes full-resolution cover pixels.</summary>
    public static byte[] Blur(byte[] pixels, int width, int height, int radius = 6)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        if (width < 1 || height < 1 || width > 128 || height > 128 || pixels.Length != width * height * 4 || radius < 0 || radius > 16)
            throw new ArgumentOutOfRangeException(nameof(width));
        byte[] source = (byte[])pixels.Clone();
        for (int pass = 0; pass < 3; pass++)
        {
            byte[] target = new byte[source.Length];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int r = 0, g = 0, b = 0, count = 0;
                for (int yy = Math.Max(0, y - radius); yy <= Math.Min(height - 1, y + radius); yy++)
                for (int xx = Math.Max(0, x - radius); xx <= Math.Min(width - 1, x + radius); xx++)
                {
                    int index = (yy * width + xx) * 4;
                    b += source[index]; g += source[index + 1]; r += source[index + 2]; count++;
                }
                int output = (y * width + x) * 4;
                target[output] = (byte)(b / count); target[output + 1] = (byte)(g / count);
                target[output + 2] = (byte)(r / count); target[output + 3] = 255;
            }
            source = target;
        }
        return source;
    }
}