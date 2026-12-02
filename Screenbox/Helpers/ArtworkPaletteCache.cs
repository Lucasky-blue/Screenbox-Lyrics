using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.DependencyInjection;
using Screenbox.Core.Helpers;
using Screenbox.Core.Services;
using Screenbox.Core.ViewModels;
using Windows.Graphics.Imaging;
using Windows.UI;

namespace Screenbox.Helpers;

/// <summary>Shares bounded artwork sampling between expanded music and the library playback bar.</summary>
internal static class ArtworkPaletteCache
{
    internal sealed record Palette(Color DarkBackground, Color LightBackground, bool LightArtwork,
        byte[] Pixels, int Size);

    private sealed class Entry
    {
        internal object? Thumbnail;
        internal Task<Palette?>? Pending;
    }

    private static readonly ConditionalWeakTable<MediaViewModel, Entry> _entries = new();

    /// <summary>Called on the UI thread; thumbnail replacement invalidates the shared in-flight result.</summary>
    internal static Task<Palette?> GetAsync(MediaViewModel media, BitmapDecoder? decoder = null)
    {
        Entry entry = _entries.GetOrCreateValue(media);
        if (entry.Pending is null || !ReferenceEquals(entry.Thumbnail, media.Thumbnail))
        {
            entry.Thumbnail = media.Thumbnail;
            entry.Pending = LoadAsync(media, decoder);
        }
        return entry.Pending;
    }

    private static async Task<Palette?> LoadAsync(MediaViewModel media, BitmapDecoder? decoder)
    {
        try
        {
            if (decoder is not null) return await ExtractAsync(decoder);
            var thumbnails = Ioc.Default.GetRequiredService<IMediaThumbnailService>();
            using var stream = await thumbnails.GetThumbnailStreamAsync(media.Source, 1024u, default);
            if (stream is null) return null;
            return await ExtractAsync(await BitmapDecoder.CreateAsync(stream));
        }
        catch (Exception ex)
        {
            // Missing or corrupt artwork is a styling fallback, never a playback failure.
            System.Diagnostics.Debug.WriteLine($"Artwork palette: {ex.Message}");
            return null;
        }
    }

    private static async Task<Palette> ExtractAsync(BitmapDecoder decoder)
    {
        var sample = await DecodeSquareAsync(decoder, 64);
        return await Task.Run(() =>
        {
            var dark = AlbumPalette.ExtractAccent(sample.Pixels, false);
            var light = AlbumPalette.ExtractAccent(sample.Pixels, true);
            return new Palette(Color.FromArgb(255, dark.R, dark.G, dark.B),
                Color.FromArgb(255, light.R, light.G, light.B), MirrorArtwork.IsLight(sample.Pixels), sample.Pixels, sample.Size);
        });
    }

    /// <summary>Uses the same centered crop for palette sampling and mirror artwork.</summary>
    internal static async Task<(byte[] Pixels, int Size)> DecodeSquareAsync(BitmapDecoder decoder, int target)
    {
        double scale = Math.Min((double)target / Math.Min(decoder.OrientedPixelWidth, decoder.OrientedPixelHeight),
            2048.0 / Math.Max(decoder.OrientedPixelWidth, decoder.OrientedPixelHeight));
        uint width = (uint)Math.Max(1, Math.Round(decoder.OrientedPixelWidth * scale));
        uint height = (uint)Math.Max(1, Math.Round(decoder.OrientedPixelHeight * scale));
        uint size = Math.Min((uint)target, Math.Min(width, height));
        var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight,
            new BitmapTransform
            {
                ScaledWidth = width, ScaledHeight = height,
                Bounds = new BitmapBounds { X = (width - size) / 2, Y = (height - size) / 2, Width = size, Height = size },
                InterpolationMode = BitmapInterpolationMode.Fant
            }, ExifOrientationMode.RespectExifOrientation, ColorManagementMode.ColorManageToSRgb);
        return (data.DetachPixelData(), (int)size);
    }
}