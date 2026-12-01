using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Helpers;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Screenbox.Core.Tests.Services;

public sealed class VideoCoverProviderTests
{
    private sealed class TestLogger : ILogger<VideoCoverProvider>
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Console.WriteLine($"{formatter(state, exception)} {exception}");
    }
    private static string Asset(string name) => Path.Combine(AppContext.BaseDirectory, "Assets", "VideoCovers", name);

    private static VideoCoverProvider CreateProvider(VideoCoverStore store) => new(
        new FilesService(NullLogger<FilesService>.Instance), store, new TestLogger());

    private static async Task<byte[]> PixelAsync(IRandomAccessStream stream)
    {
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var pixels = await decoder.GetPixelDataAsync(BitmapPixelFormat.Rgba8, BitmapAlphaMode.Ignore,
            new BitmapTransform { ScaledWidth = 1, ScaledHeight = 1 },
            ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
        return pixels.DetachPixelData();
    }

    [Test]
    [Arguments("embedded.mp4")]
    [Arguments("embedded.mkv")]
    public async Task OpenAsync_RealEmbeddedCoverWinsOverCustomAndVideo(string name)
    {
        using var fixture = new TestDirectoryFixture();
        var store = new VideoCoverStore { FolderPath = fixture.DirectoryPath };
        var source = new FileMediaSource(Asset(name));
        // Invalid custom bytes must not matter when embedded artwork is usable.
        await store.SaveAsync(source.Location, new byte[] { 1, 2, 3 });
        using var stream = await new VideoCoverService(CreateProvider(store)).OpenAsync(source, 64);
        await Assert.That(stream).IsNotNull();
        byte[] pixel = await PixelAsync(stream!);
        await Assert.That(pixel[0] > 200 && pixel[1] > 200 && pixel[2] < 40).IsTrue();
    }

    [Test]
    [Arguments("first-red.mp4")]
    [Arguments("first-red-hevc.mp4")]
    public async Task OpenAsync_NoCoverExtractsRedFirstFrameNotLaterBlueFrame(string name)
    {
        using var fixture = new TestDirectoryFixture();
        var store = new VideoCoverStore { FolderPath = fixture.DirectoryPath };
        using var stream = await new VideoCoverService(CreateProvider(store)).OpenAsync(new FileMediaSource(Asset(name)), 64);
        await Assert.That(stream).IsNotNull();
        byte[] pixel = await PixelAsync(stream!);
        await Assert.That(pixel[0] > 200 && pixel[1] < 40 && pixel[2] < 40).IsTrue();
    }

    [Test]
    public async Task SaveCustomAsync_CopiedImageSurvivesOriginalDeletionAndProviderRestart()
    {
        using var fixture = new TestDirectoryFixture();
        string selected = Path.Combine(fixture.DirectoryPath, "chosen.png");
        File.Copy(Asset("cover.png"), selected);
        var store = new VideoCoverStore { FolderPath = Path.Combine(fixture.DirectoryPath, "saved") };
        var source = new FileMediaSource(Asset("first-red.mp4"));
        await CreateProvider(store).SaveCustomAsync(source, await StorageFile.GetFileFromPathAsync(selected), default);
        File.Delete(selected);
        using var stream = await new VideoCoverService(CreateProvider(store)).OpenAsync(source, 64);
        await Assert.That(stream).IsNotNull();
        byte[] pixel = await PixelAsync(stream!);
        await Assert.That(pixel[0] > 200 && pixel[1] > 200 && pixel[2] < 40).IsTrue();
        CreateProvider(store).RemoveCustom(source);
        using var firstFrame = await new VideoCoverService(CreateProvider(store)).OpenAsync(source, 64);
        byte[] firstPixel = await PixelAsync(firstFrame!);
        await Assert.That(firstPixel[0] > 200 && firstPixel[1] < 40).IsTrue();
    }

    [Test]
    public async Task OpenAsync_ConcurrentHevcRequestsPreserveAspectRatioAndFirstFrame()
    {
        using var fixture = new TestDirectoryFixture();
        var store = new VideoCoverStore { FolderPath = fixture.DirectoryPath };
        var service = new VideoCoverService(CreateProvider(store));
        await Task.WhenAll(Enumerable.Range(0, 3).Select(async _ =>
        {
            using var stream = await service.OpenAsync(new FileMediaSource(Asset("first-red-hevc.mp4")), 64);
            await Assert.That(stream).IsNotNull();
            var decoder = await BitmapDecoder.CreateAsync(stream!);
            await Assert.That(decoder.PixelWidth).IsEqualTo(64u);
            await Assert.That(decoder.PixelHeight).IsEqualTo(48u);
            stream!.Seek(0);
            byte[] pixel = await PixelAsync(stream);
            await Assert.That(pixel[0] > 200 && pixel[1] < 40 && pixel[2] < 40).IsTrue();
        }));
    }

    [Test]
    public async Task OpenFirstFrameAsync_CancelledHevcRequestDoesNotPreventNextRequest()
    {
        using var fixture = new TestDirectoryFixture();
        var provider = CreateProvider(new VideoCoverStore { FolderPath = fixture.DirectoryPath });
        var source = new FileMediaSource(Asset("first-red-hevc.mp4"));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        bool cancelled = false;
        try { using var ignored = await provider.OpenFirstFrameAsync(source, 64, cancellation.Token); }
        catch (OperationCanceledException) { cancelled = true; }
        await Assert.That(cancelled).IsTrue();
        using var stream = await provider.OpenFirstFrameAsync(source, 64, default);
        await Assert.That(stream).IsNotNull();
    }

    [Test]
    public async Task OpenAsync_CorruptEmbeddedAndCustomImagesFallBackToFirstFrame()
    {
        using var fixture = new TestDirectoryFixture();
        byte[] video = await File.ReadAllBytesAsync(Asset("embedded.mp4"));
        using var input = new MemoryStream(video);
        byte[] cover = EmbeddedVideoCoverReader.Read(input, ".mp4")!;
        int offset = video.AsSpan().IndexOf(cover);
        Array.Clear(video, offset + 8, cover.Length - 8); // Keep PNG signature, corrupt decoder payload.
        string path = Path.Combine(fixture.DirectoryPath, "corrupt.mp4");
        await File.WriteAllBytesAsync(path, video);
        var store = new VideoCoverStore { FolderPath = Path.Combine(fixture.DirectoryPath, "saved") };
        await store.SaveAsync(path, new byte[] { 1, 2, 3 });
        using var stream = await new VideoCoverService(CreateProvider(store)).OpenAsync(new FileMediaSource(path), 64);
        await Assert.That(stream).IsNotNull();
        byte[] pixel = await PixelAsync(stream!);
        await Assert.That(pixel[0] > 200 && pixel[1] < 40 && pixel[2] < 40).IsTrue();
    }
}