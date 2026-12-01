using Screenbox.Core.MediaSources;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Screenbox.Core.Tests.Services;

public sealed class VideoCoverTests
{
    private sealed class Provider(int availableStage) : IVideoCoverProvider
    {
        public List<int> Calls { get; } = new();
        private Task<IRandomAccessStream?> Open(int stage)
        {
            Calls.Add(stage);
            return Task.FromResult<IRandomAccessStream?>(stage == availableStage ? new InMemoryRandomAccessStream() : null);
        }
        public Task<IRandomAccessStream?> OpenEmbeddedAsync(IFileMediaSource source, CancellationToken token) => Open(1);
        public Task<IRandomAccessStream?> OpenCustomAsync(IFileMediaSource source, CancellationToken token) => Open(2);
        public Task<IRandomAccessStream?> OpenFirstFrameAsync(IFileMediaSource source, uint size, CancellationToken token) => Open(3);
        public Task SaveCustomAsync(IFileMediaSource source, StorageFile image, CancellationToken token) => throw new NotSupportedException();
        public void RemoveCustom(IFileMediaSource source) => throw new NotSupportedException();
    }

    [Test]
    [Arguments(1, 1)]
    [Arguments(2, 2)]
    [Arguments(3, 3)]
    [Arguments(0, 3)]
    public async Task OpenAsync_UsesEmbeddedThenCustomThenFirstFrame(int availableStage, int callCount)
    {
        var provider = new Provider(availableStage);
        using var result = await new VideoCoverService(provider).OpenAsync(new FileMediaSource(@"C:\video.mp4"), 300);
        await Assert.That(provider.Calls.SequenceEqual(Enumerable.Range(1, callCount))).IsTrue();
        await Assert.That(result is not null).IsEqualTo(availableStage != 0);
    }

    [Test]
    public async Task Store_PersistsAcrossInstancesAndRemovesOnlySelectedCover()
    {
        using var fixture = new TestDirectoryFixture();
        var store = new VideoCoverStore { FolderPath = fixture.DirectoryPath };
        await store.SaveAsync(@"C:\Video.mp4", new byte[] { 1, 2, 3 });
        await store.SaveAsync(@"D:\Video.mp4", new byte[] { 4, 5 });
        var reopened = new VideoCoverStore { FolderPath = fixture.DirectoryPath };
        await Assert.That((await reopened.ReadAsync(@"c:\video.mp4"))!.SequenceEqual(new byte[] { 1, 2, 3 })).IsTrue();
        reopened.Remove(@"C:\Video.mp4");
        await Assert.That(await reopened.ReadAsync(@"C:\Video.mp4")).IsNull();
        await Assert.That((await reopened.ReadAsync(@"D:\Video.mp4"))!.Length).IsEqualTo(2);
    }

    [Test]
    public async Task Store_CancelledReplacementPreservesPreviousCover()
    {
        using var fixture = new TestDirectoryFixture();
        var store = new VideoCoverStore { FolderPath = fixture.DirectoryPath };
        await store.SaveAsync("video", new byte[] { 1 });
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        try { await store.SaveAsync("video", new byte[] { 2 }, cancellation.Token); }
        catch (OperationCanceledException) { }
        await Assert.That((await store.ReadAsync("video"))![0]).IsEqualTo((byte)1);
        await Assert.That(Directory.GetFiles(fixture.DirectoryPath).Length).IsEqualTo(1);
    }
}