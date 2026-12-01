using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.MediaSources;
using Windows.Storage.Streams;

namespace Screenbox.Core.Services;

/// <summary>Enforces embedded artwork, then custom cover, then first-frame priority.</summary>
public sealed class VideoCoverService(IVideoCoverProvider provider)
{
    /// <summary>Returns the first usable image. The caller owns the returned stream.</summary>
    public async Task<IRandomAccessStream?> OpenAsync(IFileMediaSource source, uint size,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var image = await provider.OpenEmbeddedAsync(source, token);
        if (image is not null) return image;
        token.ThrowIfCancellationRequested();
        image = await provider.OpenCustomAsync(source, token);
        if (image is not null) return image;
        token.ThrowIfCancellationRequested();
        return await provider.OpenFirstFrameAsync(source, size, token);
    }
}