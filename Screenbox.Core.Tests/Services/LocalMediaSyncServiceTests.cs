using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;

namespace Screenbox.Core.Tests.Services;

public sealed class LocalMediaSyncServiceTests
{
    [Test]
    public async Task WatchLibrary_DiscoversSongsInPreviouslyEmptyNestedFolders()
    {
        using var fixture = new TestDirectoryFixture();
        string album = Path.Combine(fixture.DirectoryPath, "artist", "album");
        Directory.CreateDirectory(album);
        var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using IDisposable subscription = new LocalMediaSyncService().WatchLibrary(
            new[] { fixture.DirectoryPath }, () => changed.TrySetResult());
        await File.WriteAllTextAsync(Path.Combine(album, "new.flac"), "fixture");
        await changed.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Test]
    public async Task WatchLibrary_DoesNotObserveSiblingLibraryTrees()
    {
        using var fixture = new TestDirectoryFixture();
        string library = Directory.CreateDirectory(Path.Combine(fixture.DirectoryPath, "music")).FullName;
        string sibling = Directory.CreateDirectory(Path.Combine(fixture.DirectoryPath, "unrelated")).FullName;
        int notifications = 0;
        using IDisposable subscription = new LocalMediaSyncService().WatchLibrary(
            new[] { library }, () => Interlocked.Increment(ref notifications));
        await File.WriteAllTextAsync(Path.Combine(sibling, "new.flac"), "fixture");
        await Task.Delay(300);
        await Assert.That(notifications).IsEqualTo(0);
    }

    [Test]
    public async Task Watch_IndividualFileIgnoresSiblingChanges()
    {
        using var fixture = new TestDirectoryFixture();
        string tracked = Path.Combine(fixture.DirectoryPath, "tracked.mp3");
        await File.WriteAllTextAsync(tracked, "tracked");
        int notifications = 0;
        using IDisposable subscription = new LocalMediaSyncService().Watch(new[] { tracked }, () => Interlocked.Increment(ref notifications));
        await File.WriteAllTextAsync(Path.Combine(fixture.DirectoryPath, "sibling.mp3"), "not imported");
        await Task.Delay(250);
        await Assert.That(notifications).IsEqualTo(0);
    }

    [Test]
    public async Task InspectAsync_DetectsSamePathReplacementAndDeletion()
    {
        using var fixture = new TestDirectoryFixture();
        var service = new LocalMediaSyncService();
        string path = Path.Combine(fixture.DirectoryPath, "track.mp3");
        await File.WriteAllTextAsync(path, "original");
        LocalMediaSnapshot original = await service.InspectAsync(path);
        await Assert.That(original.Availability).IsEqualTo(LocalMediaAvailability.Available);
        File.Delete(path);
        await File.WriteAllTextAsync(path, "replacement with different size");
        LocalMediaSnapshot replacement = await service.InspectAsync(path);
        await Assert.That(replacement == original).IsFalse();
        File.Delete(path);
        await Assert.That((await service.InspectAsync(path)).Availability).IsEqualTo(LocalMediaAvailability.Missing);
    }

    [Test]
    public async Task InspectAsync_MissingAncestorIsUnavailable_NotConfirmedDeletion()
    {
        using var fixture = new TestDirectoryFixture();
        var service = new LocalMediaSyncService();
        string path = Path.Combine(fixture.DirectoryPath, "offline-mount", "track.mp3");
        await Assert.That((await service.InspectAsync(path)).Availability).IsEqualTo(LocalMediaAvailability.Unavailable);
        await Assert.That((await service.InspectAsync("https://example.com/track.mp3")).Availability).IsEqualTo(LocalMediaAvailability.NotLocal);
    }

    [Test]
    public async Task Watch_ReportsAdditionModificationRenameDeletion_AndDisposes()
    {
        using var fixture = new TestDirectoryFixture();
        var service = new LocalMediaSyncService();
        using var events = new SemaphoreSlim(0);
        using IDisposable subscription = service.Watch(new[] { fixture.DirectoryPath }, () => events.Release());
        string path = Path.Combine(fixture.DirectoryPath, "track.mp3");
        await File.WriteAllTextAsync(path, "first");
        await Assert.That(await events.WaitAsync(TimeSpan.FromSeconds(5))).IsTrue();
        await Task.Delay(150);
        while (events.Wait(0)) { }
        await File.AppendAllTextAsync(path, "changed");
        await Assert.That(await events.WaitAsync(TimeSpan.FromSeconds(5))).IsTrue();
        await Task.Delay(150);
        while (events.Wait(0)) { }
        string renamed = Path.Combine(fixture.DirectoryPath, "renamed.mp3");
        File.Move(path, renamed);
        await Assert.That(await events.WaitAsync(TimeSpan.FromSeconds(5))).IsTrue();
        await Task.Delay(150);
        while (events.Wait(0)) { }
        File.Delete(renamed);
        await Assert.That(await events.WaitAsync(TimeSpan.FromSeconds(5))).IsTrue();
        subscription.Dispose();
        await Task.Delay(150);
        while (events.Wait(0)) { }
        await File.WriteAllTextAsync(path, "after dispose");
        await Assert.That(await events.WaitAsync(TimeSpan.FromMilliseconds(250))).IsFalse();
    }
}