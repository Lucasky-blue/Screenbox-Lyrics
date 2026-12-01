using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.MediaSources;

namespace Screenbox.Core.Services;

/// <summary>Rechecks library candidates independently of the Windows search index.</summary>
public sealed class LibraryAvailabilityService(ILocalMediaSyncService localSync)
{
    /// <summary>
    /// Returns availability by location. Unavailable entries can be hidden without
    /// removing their cache records; only Missing confirms a deletion.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, LocalMediaAvailability>> InspectAsync(
        IEnumerable<IMediaSource> sources, CancellationToken cancellationToken = default)
    {
        var result = new ConcurrentDictionary<string, LocalMediaAvailability>(StringComparer.OrdinalIgnoreCase);
        await Parallel.ForEachAsync(sources.DistinctBy(source => source.Location, StringComparer.OrdinalIgnoreCase),
            new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = cancellationToken },
            async (source, token) =>
            {
                if (source is not IFileMediaSource file)
                {
                    result[source.Location] = LocalMediaAvailability.NotLocal;
                    return;
                }

                try
                {
                    var snapshot = await localSync.InspectAsync(file.Location, file.Token)
                        .WaitAsync(TimeSpan.FromSeconds(3), token);
                    result[source.Location] = snapshot.Availability;
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception)
                {
                    // Timeout, revoked permission, and device errors do not prove deletion.
                    result[source.Location] = LocalMediaAvailability.Unavailable;
                }
            });
        return result;
    }
}