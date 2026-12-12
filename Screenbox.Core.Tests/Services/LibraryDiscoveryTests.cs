using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
using Screenbox.Core.Factories;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Windows.Storage;
using Windows.Storage.Search;

namespace Screenbox.Core.Tests.Services;

public sealed class LibraryDiscoveryTests
{
    private sealed class ImmediateProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }

    private sealed class BlockedMetadata : ISourceMetadataService
    {
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Active { get; private set; }
        public int MaximumActive { get; private set; }
        public async Task<MediaInfo?> GetMediaInfoAsync(IMediaSource source, CancellationToken cancellationToken = default)
        {
            Active++;
            MaximumActive = Math.Max(MaximumActive, Active);
            Entered.TrySetResult();
            try
            {
                await Release.Task.WaitAsync(cancellationToken);
                return new MediaInfo(source.MediaType);
            }
            finally { Active--; }
        }
        public Task<(string? Artist, TimeSpan Duration)> GetSummaryPropertiesAsync(
            IMediaSource source, CancellationToken cancellationToken = default) => Task.FromResult<(string?, TimeSpan)>((null, TimeSpan.Zero));
    }

    private sealed class BlockedProbe : ILocalMediaSyncService
    {
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<LocalMediaSnapshot> InspectAsync(string location, string? token = null)
        {
            Entered.TrySetResult();
            await Release.Task;
            return new LocalMediaSnapshot(LocalMediaAvailability.Missing);
        }
        public IDisposable Watch(IEnumerable<string> locations, Action changed) => throw new NotSupportedException();
    }

    private static LibraryService Create(DatabaseService database, ISourceMetadataService metadata, ILocalMediaSyncService sync)
    {
        var files = new FilesService(NullLogger<FilesService>.Instance);
        return new LibraryService(new LibrarySettingsContext(new MemorySettingsStorage()), metadata, database,
            new MediaViewModelFactory(new MediaSourceFactory(files), new LibraryContext()),
            new LibraryAvailabilityService(sync), NullLogger<LibraryService>.Instance);
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public Task FullScan_ReportsFilesBeforeMetadataAndBoundsConcurrency(bool music) => DispatcherQueueTestHelper.RunAsync(async () =>
    {
        using var fixture = new TestDirectoryFixture();
        string mediaFolder = Path.Combine(fixture.DirectoryPath, "media");
        Directory.CreateDirectory(mediaFolder);
        string extension = music ? ".mp3" : ".mp4";
        for (int i = 0; i < 8; i++)
            await File.WriteAllTextAsync(Path.Combine(mediaFolder, $"item-{i}{extension}"), "fixture");
        var database = new DatabaseService(NullLogger<DatabaseService>.Instance) { DbFolderPath = fixture.DirectoryPath };
        await database.InitializeAsync();
        var metadata = new BlockedMetadata();
        var service = Create(database, metadata, new LocalMediaSyncService());
        StorageFolder folder = await StorageFolder.GetFolderFromPathAsync(mediaFolder);
        var query = folder.CreateFileQueryWithOptions(new QueryOptions(CommonFileQuery.DefaultQuery, [extension])
            { IndexerOption = IndexerOption.DoNotUseIndexer });
        var library = await StorageLibrary.GetLibraryAsync(music ? KnownLibraryId.Music : KnownLibraryId.Videos);
        int visible = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        long? firstReportMs = null;
        void Report(int count) { visible = count; firstReportMs ??= clock.ElapsedMilliseconds; }
        Task scan = music
            ? service.FetchMusicAsync(library, query, false, CancellationToken.None,
                new ImmediateProgress<MusicLibrary>(value => Report(value.Songs.Count)))
            : service.FetchVideosAsync(library, query, false, CancellationToken.None,
                new ImmediateProgress<VideosLibrary>(value => Report(value.Videos.Count)));
        try
        {
            await metadata.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Console.WriteLine($"{(music ? "Music" : "Video")} first report: {firstReportMs} ms; visible before metadata: {visible}/8");
            await Assert.That(visible).IsEqualTo(8);
            await Assert.That(scan.IsCompleted).IsFalse();
            await Assert.That(metadata.Active).IsEqualTo(4);
            metadata.Release.TrySetResult();
            await scan;
            await Assert.That(metadata.MaximumActive).IsEqualTo(4);
        }
        finally { metadata.Release.TrySetResult(); await scan; }
    });

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public Task Cache_ReportsBeforeValidationThenRemovesMissingFiles(bool music) => DispatcherQueueTestHelper.RunAsync(async () =>
    {
        using var fixture = new TestDirectoryFixture();
        var database = new DatabaseService(NullLogger<DatabaseService>.Instance) { DbFolderPath = fixture.DirectoryPath };
        await database.InitializeAsync();
        var library = await StorageLibrary.GetLibraryAsync(music ? KnownLibraryId.Music : KnownLibraryId.Videos);
        var roots = library.Folders.Select(folder => folder.Path).ToList();
        string path = Path.Combine(fixture.DirectoryPath, music ? "missing.mp3" : "missing.mp4");
        if (music) await database.SaveMusicCacheAsync(roots, [new MusicCacheRecordDto { Path = path, Title = "Cached song" }]);
        else await database.SaveVideoCacheAsync(roots, [new VideoCacheRecordDto { Path = path, Title = "Cached video" }]);
        var probe = new BlockedProbe();
        var service = Create(database, new TestMetadataService(), probe);
        StorageFolder folder = await StorageFolder.GetFolderFromPathAsync(fixture.DirectoryPath);
        var query = folder.CreateFileQueryWithOptions(new QueryOptions(CommonFileQuery.DefaultQuery, [".mp3", ".mp4"])
            { IndexerOption = IndexerOption.DoNotUseIndexer });
        int maximumVisible = 0;
        int finalCount;
        if (music)
        {
            var scan = service.FetchMusicAsync(library, query, true, CancellationToken.None,
                new ImmediateProgress<MusicLibrary>(value => maximumVisible = Math.Max(maximumVisible, value.Songs.Count)));
            try
            {
                await Task.WhenAny(scan, probe.Entered.Task).WaitAsync(TimeSpan.FromSeconds(5));
                await Assert.That(maximumVisible).IsEqualTo(1);
                probe.Release.TrySetResult();
                finalCount = (await scan).Songs.Count;
            }
            finally { probe.Release.TrySetResult(); await scan; }
        }
        else
        {
            var scan = service.FetchVideosAsync(library, query, true, CancellationToken.None,
                new ImmediateProgress<VideosLibrary>(value => maximumVisible = Math.Max(maximumVisible, value.Videos.Count)));
            try
            {
                await Task.WhenAny(scan, probe.Entered.Task).WaitAsync(TimeSpan.FromSeconds(5));
                await Assert.That(maximumVisible).IsEqualTo(1);
                probe.Release.TrySetResult();
                finalCount = (await scan).Videos.Count;
            }
            finally { probe.Release.TrySetResult(); await scan; }
        }
        await Assert.That(finalCount).IsEqualTo(0);
    });
}