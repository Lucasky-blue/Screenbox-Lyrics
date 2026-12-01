using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Helpers;
using Screenbox.Core.MediaSources;
using Windows.Graphics.Imaging;
using Windows.Media.Editing;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Screenbox.Core.Services;

/// <summary>Container artwork and first-frame extraction; never touches the playback session.</summary>
public sealed class VideoCoverProvider(IFilesService files, VideoCoverStore store,
    ILogger<VideoCoverProvider> logger) : IVideoCoverProvider
{
    /// <inheritdoc/>
    public async Task<IRandomAccessStream?> OpenEmbeddedAsync(IFileMediaSource source, CancellationToken token)
    {
        try
        {
            StorageFile? file = await files.ResolveFileAsync(source);
            if (file is null) return null;
            using Stream input = await file.OpenStreamForReadAsync();
            byte[]? bytes = await Task.Run(() => EmbeddedVideoCoverReader.Read(input, file.FileType, token), token);
            return bytes is null ? null : await OpenImageAsync(bytes, token);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Could not read embedded video artwork.");
            return null;
        }
    }

    /// <inheritdoc/>
    public async Task<IRandomAccessStream?> OpenCustomAsync(IFileMediaSource source, CancellationToken token)
    {
        try
        {
            byte[]? bytes = await store.ReadAsync(source.Location, token);
            return bytes is null ? null : await OpenImageAsync(bytes, token);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not read custom video cover.");
            return null;
        }
    }

    /// <inheritdoc/>
    public async Task<IRandomAccessStream?> OpenFirstFrameAsync(IFileMediaSource source, uint size, CancellationToken token)
    {
        StorageFile? file = await files.ResolveFileAsync(source);
        if (file is null) return null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            MediaClip clip = await MediaClip.CreateFromFileAsync(file).AsTask(timeout.Token);
            var composition = new MediaComposition();
            composition.Clips.Add(clip);
            var properties = clip.GetVideoEncodingProperties();
            if (properties.Width == 0 || properties.Height == 0) return null;
            int width = (int)Math.Clamp(size, 1, 1280);
            int height = Math.Max(1, (int)(width * (double)properties.Height / properties.Width));
            return await composition.GetThumbnailAsync(TimeSpan.Zero, width, height,
                VideoFramePrecision.NearestFrame).AsTask(timeout.Token);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Windows could not decode the first video frame; trying isolated LibVLC decoding.");
        }

        try
        {
            return await VlcFirstFrameDecoder.OpenAsync(file, size, token);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return null; }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not decode the first video frame with LibVLC.");
            return null;
        }
    }

    /// <inheritdoc/>
    public async Task SaveCustomAsync(IFileMediaSource source, StorageFile image, CancellationToken token)
    {
        using IRandomAccessStream input = await image.OpenReadAsync().AsTask(token);
        BitmapDecoder decoder = await BitmapDecoder.CreateAsync(input).AsTask(token);
        if (decoder.PixelWidth == 0 || decoder.PixelHeight == 0 ||
            (ulong)decoder.PixelWidth * decoder.PixelHeight > 64_000_000)
            throw new InvalidDataException("Image dimensions exceed the supported limit.");
        double scale = Math.Min(1, 1280.0 / Math.Max(decoder.PixelWidth, decoder.PixelHeight));
        var transform = new BitmapTransform
        {
            ScaledWidth = Math.Max(1, (uint)(decoder.PixelWidth * scale)),
            ScaledHeight = Math.Max(1, (uint)(decoder.PixelHeight * scale))
        };
        using SoftwareBitmap bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Premultiplied, transform, ExifOrientationMode.RespectExifOrientation,
            ColorManagementMode.ColorManageToSRgb).AsTask(token);
        using var output = new InMemoryRandomAccessStream();
        BitmapEncoder encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, output).AsTask(token);
        encoder.SetSoftwareBitmap(bitmap);
        await encoder.FlushAsync().AsTask(token);
        output.Seek(0);
        byte[] bytes = new byte[checked((int)output.Size)];
        using Stream read = output.AsStreamForRead();
        await read.ReadExactlyAsync(bytes, token);
        await store.SaveAsync(source.Location, bytes, token);
    }

    /// <inheritdoc/>
    public void RemoveCustom(IFileMediaSource source) => store.Remove(source.Location);

    private static async Task<IRandomAccessStream> OpenImageAsync(byte[] bytes, CancellationToken token)
    {
        IRandomAccessStream stream = new MemoryStream(bytes, writable: false).AsRandomAccessStream();
        try
        {
            BitmapDecoder decoder = await BitmapDecoder.CreateAsync(stream).AsTask(token);
            if (decoder.PixelWidth == 0 || decoder.PixelHeight == 0 ||
                (ulong)decoder.PixelWidth * decoder.PixelHeight > 64_000_000)
                throw new InvalidDataException("Invalid cover image dimensions.");
            using SoftwareBitmap bitmap = await decoder.GetSoftwareBitmapAsync().AsTask(token);
            stream.Seek(0);
            return stream;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }
}