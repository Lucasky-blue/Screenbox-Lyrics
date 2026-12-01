using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;

namespace Screenbox.Core.Tests.Services;

public sealed class LibraryAvailabilityServiceTests
{
    private sealed class Probe(Func<string, string?, Task<LocalMediaSnapshot>> inspect) : ILocalMediaSyncService
    {
        public Task<LocalMediaSnapshot> InspectAsync(string location, string? token = null) => inspect(location, token);
        public IDisposable Watch(IEnumerable<string> locations, Action changed) => throw new NotSupportedException();
    }

    [Test]
    public async Task InspectAsync_DetectsDeletedFileAndRecoveryWithoutChangingSource()
    {
        using var fixture = new TestDirectoryFixture();
        string path = Path.Combine(fixture.DirectoryPath, "song.mp3");
        await File.WriteAllTextAsync(path, "test");
        var source = new FileMediaSource(path);
        var service = new LibraryAvailabilityService(new LocalMediaSyncService());
        await Assert.That((await service.InspectAsync(new[] { source }))[path]).IsEqualTo(LocalMediaAvailability.Available);
        File.Delete(path);
        await Assert.That((await service.InspectAsync(new[] { source }))[path]).IsEqualTo(LocalMediaAvailability.Missing);
        await File.WriteAllTextAsync(path, "restored");
        await Assert.That((await service.InspectAsync(new[] { source }))[path]).IsEqualTo(LocalMediaAvailability.Available);
        await Assert.That(source.Location).IsEqualTo(path);
    }

    [Test]
    public async Task InspectAsync_DeletedParentIsUnavailable_NotConfirmedDeletion()
    {
        using var fixture = new TestDirectoryFixture();
        string folder = Path.Combine(fixture.DirectoryPath, "backup");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "song.mp3");
        await File.WriteAllTextAsync(path, "test");
        Directory.Delete(folder, true);
        var service = new LibraryAvailabilityService(new LocalMediaSyncService());
        await Assert.That((await service.InspectAsync(new[] { new FileMediaSource(path) }))[path])
            .IsEqualTo(LocalMediaAvailability.Unavailable);
    }

    [Test]
    public async Task InspectAsync_DeduplicatesPathsAndPassesBrokerToken()
    {
        int calls = 0;
        string? receivedToken = null;
        var service = new LibraryAvailabilityService(new Probe((_, token) =>
        {
            Interlocked.Increment(ref calls);
            receivedToken = token;
            return Task.FromResult(new LocalMediaSnapshot(LocalMediaAvailability.Available));
        }));
        var result = await service.InspectAsync(new IMediaSource[] {
            new FileMediaSource(@"C:\Music\Song.mp3", "broker-token"),
            new FileMediaSource(@"c:\music\song.mp3", "broker-token") });
        await Assert.That(result.Count).IsEqualTo(1);
        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(receivedToken).IsEqualTo("broker-token");
    }

    [Test]
    public async Task InspectAsync_ProbeFailureDoesNotProveDeletion_AndSkipsRemoteStreams()
    {
        var service = new LibraryAvailabilityService(new Probe((_, _) => throw new UnauthorizedAccessException()));
        var file = new FileMediaSource(@"C:\Music\Song.mp3");
        var stream = new UriMediaSource(new Uri("https://example.com/song.mp3"));
        var result = await service.InspectAsync(new IMediaSource[] { file, stream });
        await Assert.That(result[file.Location]).IsEqualTo(LocalMediaAvailability.Unavailable);
        await Assert.That(result[stream.Location]).IsEqualTo(LocalMediaAvailability.NotLocal);
    }

    [Test]
    public async Task InspectAsync_CancellationDoesNotReturnPartialSnapshot()
    {
        using var cancellation = new CancellationTokenSource();
        var pending = new TaskCompletionSource<LocalMediaSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        var service = new LibraryAvailabilityService(new Probe((_, _) =>
        {
            cancellation.Cancel();
            return pending.Task;
        }));
        bool cancelled = false;
        try
        {
            await service.InspectAsync(new[] { new FileMediaSource(@"C:\Music\Song.mp3") }, cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }
        finally
        {
            pending.TrySetResult(new LocalMediaSnapshot(LocalMediaAvailability.Available));
        }
        await Assert.That(cancelled).IsTrue();
    }
}