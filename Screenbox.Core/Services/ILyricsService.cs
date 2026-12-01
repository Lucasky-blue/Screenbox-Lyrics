using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Models;
using Windows.Storage;

namespace Screenbox.Core.Services;

/// <summary>Stateless local lyric discovery and decoding, outside the view model.</summary>
public interface ILyricsService
{
    /// <summary>Finds a same-folder, same-basename LRC; returns null when absent or inaccessible.</summary>
    Task<LrcDocument?> FindAsync(IMediaSource source, CancellationToken cancellationToken);

    /// <summary>Reads a user-selected LRC file. Invalid data is reported to the caller.</summary>
    Task<LrcDocument> ReadAsync(StorageFile file, CancellationToken cancellationToken);
}