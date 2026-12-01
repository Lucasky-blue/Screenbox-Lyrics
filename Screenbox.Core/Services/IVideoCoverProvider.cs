using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.MediaSources;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Screenbox.Core.Services;

/// <summary>Injectable storage/decoder boundary for video artwork.</summary>
public interface IVideoCoverProvider
{
    /// <summary>Reads explicit embedded artwork only, never a shell thumbnail.</summary>
    Task<IRandomAccessStream?> OpenEmbeddedAsync(IFileMediaSource source, CancellationToken token);
    /// <summary>Reads an application-owned user-selected image.</summary>
    Task<IRandomAccessStream?> OpenCustomAsync(IFileMediaSource source, CancellationToken token);
    /// <summary>Decodes the video at time zero independently of active playback.</summary>
    Task<IRandomAccessStream?> OpenFirstFrameAsync(IFileMediaSource source, uint size, CancellationToken token);
    /// <summary>Validates and copies a selected image to durable application storage.</summary>
    Task SaveCustomAsync(IFileMediaSource source, StorageFile image, CancellationToken token);
    /// <summary>Removes the application-owned custom image.</summary>
    void RemoveCustom(IFileMediaSource source);
}