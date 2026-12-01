using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using LibVLCSharp.Shared;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Screenbox.Core.Services;

/// <summary>Decodes the first video frame with an isolated, silent LibVLC instance.</summary>
internal static partial class VlcFirstFrameDecoder
{
    // Large libraries must not start a native decoder for every visible card at once.
    private static readonly SemaphoreSlim Gate = new(1, 1);

    internal static async Task<IRandomAccessStream?> OpenAsync(StorageFile file, uint size, CancellationToken token)
    {
        await Gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            return await Task.Run(async () =>
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                var properties = await file.Properties.GetVideoPropertiesAsync().AsTask(timeout.Token);
                if (properties.Width == 0 || properties.Height == 0) return null;
                using var input = await file.OpenStreamForReadAsync();
                using var mediaInput = new StreamMediaInput(input);
                using var lib = new LibVLC(false, false, "--no-audio", "--no-spu", "--no-osd",
                    "--no-drop-late-frames", "--no-skip-frames", "--avcodec-hw=none");
                using var media = new Media(lib, mediaInput);
                using var buffers = new FrameBuffers(size, properties.Width, properties.Height);
                using var player = new MediaPlayer(lib);
                player.SetVideoFormat("RV32", buffers.Width, buffers.Height, buffers.Pitch);
                player.SetVideoCallbacks(buffers.Lock, buffers.Unlock, null);
                player.EncounteredError += (_, _) => buffers.Result.TrySetResult(null);
                player.EndReached += (_, _) => buffers.Result.TrySetResult(null);
                try
                {
                    timeout.Token.ThrowIfCancellationRequested();
                    if (!player.Play(media)) return null;
                    Frame? frame = await buffers.Result.Task.WaitAsync(timeout.Token).ConfigureAwait(false);
                    if (frame is null) return null;
                    var output = new InMemoryRandomAccessStream();
                    try
                    {
                        BitmapEncoder encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, output);
                        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore,
                            frame.Width, frame.Height, 96, 96, frame.Pixels);
                        await encoder.FlushAsync().AsTask(timeout.Token);
                        output.Seek(0);
                        return (IRandomAccessStream)output;
                    }
                    catch
                    {
                        output.Dispose();
                        throw;
                    }
                }
                finally
                {
                    // Never stop/dispose the player on its native callback thread. Stop joins
                    // decoding before buffers, media input and the dedicated engine are released.
                    player.Stop();
                }
            }, token).ConfigureAwait(false);
        }
        finally
        {
            Gate.Release();
        }
    }

    private sealed record Frame(byte[] Pixels, uint Width, uint Height);

    private sealed partial class FrameBuffers : IDisposable
    {
        internal readonly TaskCompletionSource<Frame?> Result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly IntPtr _allocation;
        private readonly IntPtr _buffer;
        internal uint Width { get; }
        internal uint Height { get; }
        internal uint Pitch { get; }

        internal FrameBuffers(uint requestedSize, uint width, uint height)
        {
            // Container dimensions exclude codec padding (e.g. HEVC 240 -> 256).
            double scale = Math.Min(1, Math.Clamp(requestedSize, 1, 1280) / (double)Math.Max(width, height));
            Width = Math.Max(1, (uint)(width * scale));
            Height = Math.Max(1, (uint)(height * scale));
            Pitch = (Width * 4 + 31) & ~31u;
            _allocation = Marshal.AllocHGlobal(checked((int)(Pitch * Height + 31)));
            _buffer = new IntPtr((_allocation.ToInt64() + 31) & ~31L);
        }

        internal IntPtr Lock(IntPtr opaque, IntPtr planes)
        {
            Marshal.WriteIntPtr(planes, _buffer);
            return IntPtr.Zero;
        }

        internal void Unlock(IntPtr opaque, IntPtr picture, IntPtr planes)
        {
            if (Result.Task.IsCompleted) return;
            try
            {
                // Copy before returning to VLC: it may reuse this buffer for the next frame.
                int rowLength = checked((int)Width * 4);
                byte[] pixels = new byte[checked(rowLength * (int)Height)];
                for (int y = 0; y < Height; y++)
                    Marshal.Copy(IntPtr.Add(_buffer, checked(y * (int)Pitch)), pixels, y * rowLength, rowLength);
                Result.TrySetResult(new Frame(pixels, Width, Height));
            }
            catch (Exception ex)
            {
                Result.TrySetException(ex);
            }
        }

        public void Dispose()
        {
            Marshal.FreeHGlobal(_allocation);
        }
    }
}