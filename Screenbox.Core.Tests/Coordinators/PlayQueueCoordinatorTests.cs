using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
using Screenbox.Core.Coordinators;
using Screenbox.Core.Enums;
using Screenbox.Core.Factories;
using Screenbox.Core.Helpers;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Playback;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Media;
using Windows.Media.Playback;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Storage.Search;

namespace Screenbox.Core.Tests.Coordinators;

public sealed partial class PlayQueueCoordinatorTests
{
    private sealed class StubFilesService : IFilesService
    {
        public Task<StorageFileQueryResult?> GetNeighboringFilesQueryAsync(StorageFile file, QueryOptions? options = null) => Task.FromResult<StorageFileQueryResult?>(null);
        public Task<StorageFile?> GetNextFileAsync(IStorageFile currentFile, StorageFileQueryResult neighboringFilesQuery) => Task.FromResult<StorageFile?>(null);
        public Task<StorageFile?> GetPreviousFileAsync(IStorageFile currentFile, StorageFileQueryResult neighboringFilesQuery) => Task.FromResult<StorageFile?>(null);
        public StorageItemQueryResult GetSupportedItems(StorageFolder folder) => throw new NotSupportedException();
        public Windows.Foundation.IAsyncOperation<uint> GetSupportedItemCountAsync(StorageFolder folder) => throw new NotSupportedException();
        public Windows.Foundation.IAsyncOperation<StorageFile> PickFileAsync(params string[] formats) => throw new NotSupportedException();
        public Windows.Foundation.IAsyncOperation<IReadOnlyList<StorageFile>> PickMultipleFilesAsync(params string[] formats) => throw new NotSupportedException();
        public Windows.Foundation.IAsyncOperation<StorageFile> PickSaveFileAsync(string suggestedFileName, IDictionary<string, IList<string>> fileTypes, PickerLocationId startLocation = PickerLocationId.ComputerFolder) => throw new NotSupportedException();
        public Windows.Foundation.IAsyncOperation<StorageFolder> PickFolderAsync() => throw new NotSupportedException();
        public Task OpenFileLocationAsync(string path) => Task.CompletedTask;
        public Task OpenFileLocationAsync(StorageFile file) => Task.CompletedTask;
        public Task OpenFolderAsync(StorageFolder folder) => Task.CompletedTask;
        public string? AddToRecent(IStorageItem item) => null;
        public Windows.Foundation.IAsyncOperation<StorageFolder> GetFrameCaptureFolderAsync(string token) => throw new NotSupportedException();
        public string SetFrameCaptureFolder(StorageFolder folder, string? previousToken = null) => throw new NotSupportedException();
        public Task<StorageFile> SaveSnapshotAsync(IMediaPlayer mediaPlayer, string frameCaptureFolderToken) => throw new NotSupportedException();
        public Task<StorageFile?> TryGetFileFromPathAsync(string path) => Task.FromResult<StorageFile?>(null);
        public Task<StorageFolder?> TryGetFolderFromPathAsync(string path) => Task.FromResult<StorageFolder?>(null);
        public Task<StorageFile?> TryGetFileFromTokenAsync(string? token) => Task.FromResult<StorageFile?>(null);
        public Task<StorageFolder?> TryGetFolderFromTokenAsync(string? token) => Task.FromResult<StorageFolder?>(null);
        public Task<StorageFile?> ResolveFileAsync(IFileMediaSource fileSource) => Task.FromResult<StorageFile?>(fileSource.StorageFile);
    }

    private sealed partial class StubSmtcService : ISystemMediaTransportControlsService, IDisposable
    {
        private readonly MediaPlayer _winRtPlayer = new();
        public SystemMediaTransportControls TransportControls => _winRtPlayer.SystemMediaTransportControls;
        public Task UpdateTransportControlsDisplayAsync(MediaViewModel? item) => Task.CompletedTask;
        public void UpdatePlaybackPosition(TimeSpan position, TimeSpan startTime, TimeSpan endTime) { }
        public void UpdatePlaybackStatus(MediaPlaybackState state) { }
        public void ClosePlayback() { }
        public void Dispose() => _winRtPlayer.Dispose();
    }

    private sealed partial class StubBufferManager : IPlayQueueBufferManager
    {
        public bool FailCreation { get; set; }
        public Action? OnClear { get; set; }
        public IReadOnlyList<QueueItemViewModel> BufferedItems => Array.Empty<QueueItemViewModel>();
        public bool TryGetPlaybackItem(QueueItemViewModel item, [NotNullWhen(true)] out IPlaybackItem? playbackItem)
        {
            playbackItem = null;
            return false;
        }
        public bool TryGetPlaybackItem(MediaViewModel vm, [NotNullWhen(true)] out IPlaybackItem? item)
        {
            item = null;
            return false;
        }
        public IPlaybackItem? GetOrCreatePlaybackItem(IMediaPlayer? player, QueueItemViewModel item) =>
            FailCreation ? null : new StubPlaybackItem(item.Media.Source);
        public void CleanPlaybackItem(QueueItemViewModel item) { }
        public void CleanPlaybackItems(MediaViewModel media, QueueItemViewModel? exclude = null) { }
        public void Clear() => OnClear?.Invoke();
        public void UpdateBuffer(IMediaPlayer? player, QueueSession session, MediaPlaybackAutoRepeatMode repeatMode) { }
        public void Dispose() { }
    }

    private sealed partial class StubPlaybackItem(IMediaSource source) : IPlaybackItem
    {
        public IMediaSource Source => source;
        public TimeSpan? Duration => null;
        public ISingleSelectMediaTrackList<AudioTrack> AudioTracks => throw new NotSupportedException();
        public ISingleSelectMediaTrackList<VideoTrack> VideoTracks => throw new NotSupportedException();
        public ISubtitleTrackList SubtitleTracks => throw new NotSupportedException();
        public IReadOnlyList<Windows.Media.Core.ChapterCue> Chapters => Array.Empty<Windows.Media.Core.ChapterCue>();
        public Task WaitForParsedAsync(TimeSpan timeout, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<IReadOnlyList<ExpandedMediaItem>> ExpandSubItemsAsync(TimeSpan timeout, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ExpandedMediaItem>>(Array.Empty<ExpandedMediaItem>());
        public void Dispose() { }
    }

    private static MediaViewModel CreateDummyMedia(string name) =>
        new(new UriMediaSource(new Uri($"https://example.com/{name}.mp3"))) { Name = name };

    private static (
        PlayQueueCoordinator Coordinator,
        PlayQueueContext Context,
        TestMediaPlayer Player,
        StubSmtcService Smtc,
        StrongReferenceMessenger Messenger) CreatePlayQueueCoordinator(ILocalMediaSyncService? localSync = null,
            StubBufferManager? buffer = null)
    {
        var messenger = new StrongReferenceMessenger();
        var context = new PlayQueueContext();
        var libraryContext = new LibraryContext();
        var filesService = new StubFilesService();
        var mediaFactory = new MediaViewModelFactory(new MediaSourceFactory(filesService), libraryContext);
        var settingsStorage = new MemorySettingsStorage();
        var generalSettings = new GeneralSettingsContext(settingsStorage) { ShowRecent = true };
        var playbackSettings = new PlaybackSettingsContext(settingsStorage);
        var queueService = new QueueService(mediaFactory, filesService, generalSettings);
        var playbackControl = new PlaybackControlService(filesService, queueService);
        var smtc = new StubSmtcService();
        var testPlayer = new TestMediaPlayer();
        var playerContext = new PlayerContext { MediaPlayer = testPlayer };
        var bufferManager = buffer ?? new StubBufferManager();

        var coordinator = new PlayQueueCoordinator(
            context,
            queueService,
            playbackControl,
            playbackSettings,
            smtc,
            mediaFactory,
            playerContext,
            bufferManager,
            localSync ?? new LocalMediaSyncService(),
            NullLogger<PlayQueueCoordinator>.Instance,
            messenger);

        return (coordinator, context, testPlayer, smtc, messenger);
    }

    [Test]
    public async Task Clear_DetachesPlayerBeforeDisposingBuffer()
    {
        var buffer = new StubBufferManager();
        var (coordinator, _, player, smtc, _) = CreatePlayQueueCoordinator(buffer: buffer);
        using var controls = smtc;
        var item = new QueueItemViewModel(CreateDummyMedia("playing"));
        coordinator.Enqueue(new[] { item });
        await coordinator.PlayAsync(item);
        await Assert.That(player.PlaybackItem).IsNotNull();
        bool detached = false;
        buffer.OnClear = () => detached = player.PlaybackItem is null;

        coordinator.Clear();

        await Assert.That(detached).IsTrue();
    }

    [Test]
    public async Task PlayAsync_FailedNativeItemCreation_DoesNotCallPlay()
    {
        var buffer = new StubBufferManager { FailCreation = true };
        var (coordinator, context, player, smtc, _) = CreatePlayQueueCoordinator(buffer: buffer);
        using var controls = smtc;
        var item = new QueueItemViewModel(CreateDummyMedia("failed"));
        coordinator.Enqueue(new[] { item });

        await coordinator.PlayAsync(item);

        await Assert.That(player.PlayCallCount).IsEqualTo(0);
        await Assert.That(context.CurrentItem).IsNull();
        await Assert.That(context.Items.Count).IsEqualTo(1);
        await Assert.That(item.Media.IsAvailable).IsFalse();
    }

    [Test]
    public async Task SetQueue_MissingFile_ReportsFailureWithoutPlaying()
    {
        var sync = new PendingLocalSync();
        sync.Result.SetResult(new LocalMediaSnapshot(LocalMediaAvailability.Missing));
        var (_, context, player, smtc, messenger) = CreatePlayQueueCoordinator(sync);
        using var controls = smtc;
        var media = new MediaViewModel(new FileMediaSource(@"C:\deleted.mp3"));
        var reported = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        messenger.Register<NotificationMessage>(this, (_, _) => reported.TrySetResult());

        messenger.Send(new SetQueueMessage(new QueueSession(0, new[] { media }), shouldPlay: true));
        await reported.Task.WaitAsync(TimeSpan.FromSeconds(3));

        await Assert.That(player.PlayCallCount).IsEqualTo(0);
        await Assert.That(context.CurrentItem).IsNull();
        await Assert.That(context.Items.Count).IsEqualTo(1);
    }

    [Test]
    public Task PlayAsync_DeletedFolder_DoesNotPlayOrRemoveQueueEntries() => DispatcherQueueTestHelper.RunAsync(async () =>
    {
        using var fixture = new TestDirectoryFixture();
        string folder = System.IO.Path.Combine(fixture.DirectoryPath, "backup");
        System.IO.Directory.CreateDirectory(folder);
        string path = System.IO.Path.Combine(folder, "track.mp3");
        await System.IO.File.WriteAllTextAsync(path, "test");
        var item = new QueueItemViewModel(new MediaViewModel(new FileMediaSource(path)));
        System.IO.File.Delete(path);
        System.IO.Directory.Delete(folder);
        var (coordinator, context, player, smtc, messenger) = CreatePlayQueueCoordinator();
        using var controls = smtc;
        var notifications = new List<NotificationMessage>();
        messenger.Register<NotificationMessage>(this, (_, message) => notifications.Add(message));
        coordinator.Enqueue(new[] { item });

        await coordinator.PlayAsync(item);

        await Assert.That(player.PlayCallCount).IsEqualTo(0);
        await Assert.That(player.PlaybackItem).IsNull();
        await Assert.That(context.CurrentItem).IsNull();
        await Assert.That(context.Items.Count).IsEqualTo(1);
        await Assert.That(item.Media.IsAvailable).IsFalse();
        await Assert.That(notifications.Count).IsEqualTo(1);
    });

    [Test]
    public Task PlayAsync_MissingSelection_PreservesCurrentlyPlayingItem() => DispatcherQueueTestHelper.RunAsync(async () =>
    {
        using var fixture = new TestDirectoryFixture();
        var (coordinator, context, player, smtc, _) = CreatePlayQueueCoordinator();
        using var controls = smtc;
        var valid = new QueueItemViewModel(CreateDummyMedia("valid"));
        var missing = new QueueItemViewModel(new MediaViewModel(new FileMediaSource(
            System.IO.Path.Combine(fixture.DirectoryPath, "deleted.mp3"))));
        coordinator.Enqueue(new[] { valid, missing });
        await coordinator.PlayAsync(valid);
        await coordinator.PlayAsync(missing);

        await Assert.That(player.PlayCallCount).IsEqualTo(1);
        await Assert.That(context.CurrentItem).IsSameReferenceAs(valid);
        await Assert.That(player.PlaybackState).IsEqualTo(MediaPlaybackState.Playing);
        await Assert.That(context.Items.Count).IsEqualTo(2);
        await Assert.That(missing.Media.IsAvailable).IsFalse();
    });

    [Test]
    public async Task PlayAsync_BrokeredFile_DoesNotRequirePathAccess()
    {
        await RunBrokeredFileTestAsync(deleteBeforePlay: false);
    }

    [Test]
    public async Task PlayAsync_DeletedBrokeredFile_DoesNotStartPlayer()
    {
        await RunBrokeredFileTestAsync(deleteBeforePlay: true);
    }

    private Task RunBrokeredFileTestAsync(bool deleteBeforePlay) => DispatcherQueueTestHelper.RunAsync(async () =>
    {
        using var fixture = new TestDirectoryFixture();
        string path = System.IO.Path.Combine(fixture.DirectoryPath, "音频.mp3");
        await System.IO.File.WriteAllTextAsync(path, "test");
        StorageFile file = await StorageFile.GetFileFromPathAsync(path);
        var item = new QueueItemViewModel(new MediaViewModel(new FileMediaSource(file)));
        if (deleteBeforePlay) System.IO.File.Delete(path);
        var sync = new PendingLocalSync();
        sync.Result.SetResult(new LocalMediaSnapshot(LocalMediaAvailability.Unavailable));
        var (coordinator, context, player, smtc, _) = CreatePlayQueueCoordinator(sync);
        using var controls = smtc;
        coordinator.Enqueue(new[] { item });

        await coordinator.PlayAsync(item);

        await Assert.That(sync.InspectCallCount).IsEqualTo(0);
        await Assert.That(player.PlayCallCount).IsEqualTo(deleteBeforePlay ? 0 : 1);
        await Assert.That(context.Items.Count).IsEqualTo(1);
        if (deleteBeforePlay)
            await Assert.That(context.CurrentItem).IsNull();
        else
            await Assert.That(context.CurrentItem).IsSameReferenceAs(item);
    });

    private sealed partial class PendingLocalSync : ILocalMediaSyncService
    {
        public TaskCompletionSource<LocalMediaSnapshot> Result { get; } = new();
        public int InspectCallCount { get; private set; }
        public Task<LocalMediaSnapshot> InspectAsync(string location, string? token = null)
        {
            InspectCallCount++;
            return Result.Task;
        }
        public IDisposable Watch(IEnumerable<string> locations, Action changed) => throw new NotSupportedException();
    }

    [Test]
    public async Task PlayAsync_LateProbe_DoesNotReplaceNewerSelection()
    {
        var sync = new PendingLocalSync();
        var (coordinator, context, player, smtc, _) = CreatePlayQueueCoordinator(sync);
        using var controls = smtc;
        var slow = new QueueItemViewModel(new MediaViewModel(new FileMediaSource(@"C:\slow.mp3")));
        var newer = new QueueItemViewModel(CreateDummyMedia("newer"));
        coordinator.Enqueue(new[] { slow, newer });
        Task pending = coordinator.PlayAsync(slow);
        await coordinator.PlayAsync(newer);
        sync.Result.SetResult(new LocalMediaSnapshot(LocalMediaAvailability.Available));
        await pending;

        await Assert.That(context.CurrentItem).IsSameReferenceAs(newer);
        await Assert.That(player.PlayCallCount).IsEqualTo(1);
    }

    [Test]
    public async Task PlayAsync_UnresponsiveProbe_TimesOutWithoutStartingPlayer()
    {
        // A real dispatcher pump is required when a timeout resumes on a worker thread.
        var controller = Windows.System.DispatcherQueueController.CreateOnDedicatedThread();
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task RunAsync()
        {
            try
            {
                SynchronizationContext.SetSynchronizationContext(
                    new Windows.System.DispatcherQueueSynchronizationContext(controller.DispatcherQueue));
                await VerifyUnresponsiveProbeAsync();
                completed.SetResult();
            }
            catch (Exception ex)
            {
                completed.SetException(ex);
            }
        }
        controller.DispatcherQueue.TryEnqueue(() => { _ = RunAsync(); });
        try
        {
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(15));
        }
        finally
        {
            await controller.ShutdownQueueAsync();
        }
    }

    private async Task VerifyUnresponsiveProbeAsync()
    {
        var sync = new PendingLocalSync();
        var (coordinator, context, player, smtc, messenger) = CreatePlayQueueCoordinator(sync);
        using var controls = smtc;
        var item = new QueueItemViewModel(new MediaViewModel(new FileMediaSource(@"C:\offline.mp3")));
        var notifications = new List<NotificationMessage>();
        messenger.Register<NotificationMessage>(this, (_, message) => notifications.Add(message));
        coordinator.Enqueue(new[] { item });

        await coordinator.PlayAsync(item).WaitAsync(TimeSpan.FromSeconds(10));
        sync.Result.SetResult(new LocalMediaSnapshot(LocalMediaAvailability.Available));

        await Assert.That(player.PlayCallCount).IsEqualTo(0);
        await Assert.That(context.Items.Count).IsEqualTo(1);
        await Assert.That(item.Media.IsAvailable).IsFalse();
        await Assert.That(notifications.Count).IsEqualTo(1);
    }

    [Test]
    public async Task QueueMutations_PreservePerItemOrigins_AndTrackMixedOriginTransitions()
    {
        var (coordinator, context, player, smtc, messenger) = CreatePlayQueueCoordinator();
        using var _ = smtc;

        var received = new List<QueueSessionStartedMessage>();
        messenger.Register<QueueSessionStartedMessage>(this, (_, msg) => received.Add(msg));

        var track1 = CreateDummyMedia("track1");
        var track2 = CreateDummyMedia("track2");
        var extra = CreateDummyMedia("extra");
        var playlistTrack = CreateDummyMedia("playlistTrack");
        var album = new AlbumViewModel("AlbumA", "ArtistA", messenger);
        var albumOrigin = QueueOrigin.ForAlbum(album);
        var playlist = new PlaylistViewModel(null!, null!, null!, NullLogger<PlaylistViewModel>.Instance, messenger) { Name = "Roadtrip" };
        var playlistOrigin = QueueOrigin.ForPlaylist(playlist);

        var session = new QueueSession(0, new[] { track1, track2 }, origin: albumOrigin);
        messenger.Send(new SetQueueMessage(session, shouldPlay: true));

        await Assert.That(context.ActiveOrigin).IsEqualTo(albumOrigin);
        await Assert.That(received.Count).IsEqualTo(1);
        await Assert.That(received[0].Origin).IsEqualTo(albumOrigin);

        // Shuffle preserves per-item origin
        context.ShuffleMode = true;
        await Assert.That(context.ActiveOrigin).IsEqualTo(albumOrigin);

        context.ShuffleMode = false;
        await Assert.That(context.ActiveOrigin).IsEqualTo(albumOrigin);

        // InsertNext single item and Enqueue playlist item without unlinking active album item
        coordinator.InsertNext(extra);
        coordinator.Enqueue(new[] { new QueueItemViewModel(playlistTrack, playlistOrigin) });
        await Assert.That(context.ActiveOrigin).IsEqualTo(albumOrigin);
        await Assert.That(received.Count).IsEqualTo(1);

        // Advance to inserted single item -> ActiveOrigin becomes null, records SingleMedia
        await coordinator.NextAsync();
        await Assert.That(context.CurrentItem?.Media).IsSameReferenceAs(extra);
        await Assert.That(context.ActiveOrigin).IsNull();
        await Assert.That(received.Count).IsEqualTo(2);
        await Assert.That(received[1].Origin).IsEqualTo(QueueOrigin.ForSingleMedia(extra));
        await Assert.That(received[1].Media).IsSameReferenceAs(extra);

        // Advance to track2 (still from AlbumA) -> ActiveOrigin returns to AlbumA, promotes AlbumA
        await coordinator.NextAsync();
        await Assert.That(context.CurrentItem?.Media).IsSameReferenceAs(track2);
        await Assert.That(context.ActiveOrigin).IsEqualTo(albumOrigin);
        await Assert.That(received.Count).IsEqualTo(3);
        await Assert.That(received[2].Origin).IsEqualTo(albumOrigin);

        // Advance to enqueued playlistTrack -> ActiveOrigin switches to Playlist, records Playlist
        await coordinator.NextAsync();
        await Assert.That(context.CurrentItem?.Media).IsSameReferenceAs(playlistTrack);
        await Assert.That(context.ActiveOrigin).IsEqualTo(playlistOrigin);
        await Assert.That(received.Count).IsEqualTo(4);
        await Assert.That(received[3].Origin).IsEqualTo(playlistOrigin);

        // Removing another item keeps active item's origin intact
        coordinator.Remove(context.Items[0]);
        await Assert.That(context.ActiveOrigin).IsEqualTo(playlistOrigin);
    }

    [Test]
    public async Task RecentMediaItemViewModel_IsPlaying_FalseForContainerItem_TrueForIndividualItem()
    {
        var (coordinator, context, player, smtc, messenger) = CreatePlayQueueCoordinator();
        using var _ = smtc;

        var track1 = CreateDummyMedia("track1");
        var track2 = CreateDummyMedia("track2");
        var recentTrack1 = new RecentMediaItemViewModel(track1, messenger);
        var recentTrack2 = new RecentMediaItemViewModel(track2, messenger);
        var album = new AlbumViewModel("AlbumA", "ArtistA", messenger);

        player.PlaybackState = MediaPlaybackState.Playing;

        // Container item -> Media.IsPlaying is true, RecentMediaItemViewModel.IsPlaying is false
        var albumSession = new QueueSession(0, new[] { track1, track2 }, origin: QueueOrigin.ForAlbum(album));
        messenger.Send(new SetQueueMessage(albumSession, shouldPlay: true));

        await Assert.That(track1.IsPlaying).IsTrue();
        await Assert.That(recentTrack1.IsMediaActive).IsFalse();
        await Assert.That(recentTrack1.IsPlaying).IsFalse();

        // Individual item -> both Media.IsPlaying and RecentMediaItemViewModel.IsPlaying are true
        var singleSession = new QueueSession(track2);
        messenger.Send(new SetQueueMessage(singleSession, shouldPlay: true));

        await Assert.That(recentTrack1.IsPlaying).IsFalse();
        await Assert.That(track2.IsPlaying).IsTrue();
        await Assert.That(recentTrack2.IsMediaActive).IsTrue();
        await Assert.That(recentTrack2.IsPlaying).IsTrue();
    }

    [Test]
    public async Task SetQueue_WhenNeighboringFilesAddedToSingleSession_TracksItemsIndividually()
    {
        var (coordinator, context, _, smtc, messenger) = CreatePlayQueueCoordinator();
        using var _ = smtc;

        var received = new List<QueueSessionStartedMessage>();
        messenger.Register<QueueSessionStartedMessage>(this, (_, msg) => received.Add(msg));

        var track1 = CreateDummyMedia("track1");
        var track2 = CreateDummyMedia("track2");

        var singleSession = new QueueSession(track1);
        messenger.Send(new SetQueueMessage(singleSession, shouldPlay: false));

        var existingSlot = singleSession.CurrentItem!;
        var neighboringSession = new QueueSession(
            existingSlot,
            new[] { existingSlot, new QueueItemViewModel(track2) },
            singleSession);
        messenger.Send(new SetQueueMessage(neighboringSession, shouldPlay: false));

        await Assert.That(context.ActiveOrigin).IsNull();
        await Assert.That(received.Count).IsEqualTo(1);
        await Assert.That(received[0].Origin).IsEqualTo(QueueOrigin.ForSingleMedia(track1));

        // Advancing to the neighboring file records it individually as SingleMedia
        await coordinator.NextAsync();
        await Assert.That(context.ActiveOrigin).IsNull();
        await Assert.That(received.Count).IsEqualTo(2);
        await Assert.That(received[1].Origin).IsEqualTo(QueueOrigin.ForSingleMedia(track2));
    }

    private sealed class StubExpandableMediaSource : IExpandableMediaSource
    {
        private readonly IReadOnlyList<ExpandedMediaItem> _children;

        public StubExpandableMediaSource(string name, string location, IReadOnlyList<ExpandedMediaItem> children)
        {
            Name = name;
            Location = location;
            _children = children;
        }

        public string Location { get; }
        public string Name { get; }
        public Enums.MediaPlaybackType MediaType => Enums.MediaPlaybackType.Playlist;

        public Task<IReadOnlyList<ExpandedMediaItem>> ExpandAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(_children);
    }

    [Test]
    public async Task ExpandAndPlayAsync_PreservesContainerOrigin_AndUpgradesStandaloneItem()
    {
        var (coordinator, context, _, smtc, messenger) = CreatePlayQueueCoordinator();
        using var _ = smtc;

        var received = new List<QueueSessionStartedMessage>();
        messenger.Register<QueueSessionStartedMessage>(this, (_, msg) => received.Add(msg));

        var children = new[]
        {
            new ExpandedMediaItem(new UriMediaSource(new Uri("https://example.com/ch1.mp3")), "Channel 1"),
            new ExpandedMediaItem(new UriMediaSource(new Uri("https://example.com/ch2.mp3")), "Channel 2")
        };

        // 1. Expandable track inside a saved Playlist preserves the Playlist origin
        var playlist = new PlaylistViewModel(null!, null!, null!, NullLogger<PlaylistViewModel>.Instance, messenger)
        {
            Name = "Radio Mix"
        };
        var playlistOrigin = QueueOrigin.ForPlaylist(playlist);
        var streamMedia = new MediaViewModel(new StubExpandableMediaSource("Radio", "https://example.com/radio.m3u8", children));
        var regularTrack = CreateDummyMedia("regular");

        var playlistSession = new QueueSession(0, new[] { regularTrack, streamMedia }, origin: playlistOrigin);
        messenger.Send(new SetQueueMessage(playlistSession, shouldPlay: false));
        await Assert.That(received.Count).IsEqualTo(1);
        await Assert.That(received[0].Origin).IsEqualTo(playlistOrigin);

        await coordinator.PlayAsync(context.Items[1]);

        await Assert.That(context.Items.Count).IsEqualTo(3);
        await Assert.That(context.CurrentItem?.Origin).IsEqualTo(playlistOrigin);
        await Assert.That(context.Items[2].Origin).IsEqualTo(playlistOrigin);
        await Assert.That(context.ActiveOrigin).IsEqualTo(playlistOrigin);
        await Assert.That(received.Count).IsEqualTo(1);

        // 2. Standalone expandable item (Origin == null) upgrades its expanded slots to MediaCollection
        var standaloneStream = new MediaViewModel(new StubExpandableMediaSource("Standalone", "https://example.com/standalone.m3u8", children));
        var standaloneSession = new QueueSession(new[] { standaloneStream });
        messenger.Send(new SetQueueMessage(standaloneSession, shouldPlay: false));

        await coordinator.PlayAsync(context.Items[0]);

        var expectedCollectionOrigin = QueueOrigin.ForMediaCollection("Standalone", "https://example.com/standalone.m3u8");
        await Assert.That(context.Items.Count).IsEqualTo(2);
        await Assert.That(context.CurrentItem?.Origin).IsEqualTo(expectedCollectionOrigin);
        await Assert.That(context.Items[1].Origin).IsEqualTo(expectedCollectionOrigin);
        await Assert.That(context.ActiveOrigin).IsEqualTo(expectedCollectionOrigin);
        await Assert.That(received.Count).IsEqualTo(2);
        await Assert.That(received[1].Origin).IsEqualTo(expectedCollectionOrigin);
    }

    [Test]
    public async Task CanNavigateChanged_RaisedWhenAddingViaMessenger_AndRemovingToSingleItem()
    {
        var (coordinator, context, _, smtc, messenger) = CreatePlayQueueCoordinator();
        using var _ = smtc;

        int canNavigateChangedCount = 0;
        messenger.Register<QueueCanNavigateChangedMessage>(this, (_, _) => canNavigateChangedCount++);

        var track1 = CreateDummyMedia("track1");
        var track2 = CreateDummyMedia("track2");

        messenger.Send(new SetQueueMessage(new QueueSession(track1), shouldPlay: false));
        await Assert.That(coordinator.CanNext()).IsFalse();
        await Assert.That(coordinator.CanPrevious()).IsTrue();
        await Assert.That(smtc.TransportControls.IsNextEnabled).IsFalse();
        await Assert.That(smtc.TransportControls.IsPreviousEnabled).IsTrue();

        canNavigateChangedCount = 0;
        messenger.SendAddToQueue(track2);
        await Assert.That(canNavigateChangedCount).IsGreaterThan(0);
        await Assert.That(coordinator.CanNext()).IsTrue();
        await Assert.That(smtc.TransportControls.IsNextEnabled).IsTrue();

        canNavigateChangedCount = 0;
        coordinator.Remove(context.Items[1]);
        await Assert.That(canNavigateChangedCount).IsGreaterThan(0);
        await Assert.That(coordinator.CanNext()).IsFalse();
        await Assert.That(smtc.TransportControls.IsNextEnabled).IsFalse();

        canNavigateChangedCount = 0;
        messenger.SendPlayNext(track2);
        await Assert.That(canNavigateChangedCount).IsGreaterThan(0);
        await Assert.That(coordinator.CanNext()).IsTrue();
        await Assert.That(smtc.TransportControls.IsNextEnabled).IsTrue();

        canNavigateChangedCount = 0;
        coordinator.Remove(context.Items[0]);
        await Assert.That(canNavigateChangedCount).IsGreaterThan(0);
        await Assert.That(coordinator.CanNext()).IsFalse();
        await Assert.That(coordinator.CanPrevious()).IsFalse();
        await Assert.That(smtc.TransportControls.IsNextEnabled).IsFalse();
        await Assert.That(smtc.TransportControls.IsPreviousEnabled).IsFalse();
    }

    [Test]
    public async Task Remove_FromTwoItemsToOne_ClearsNeighboringFilesQuery_AndDisablesCanNext()
    {
        var (coordinator, context, _, smtc, messenger) = CreatePlayQueueCoordinator();
        using var _ = smtc;

        var track1 = CreateDummyMedia("track1");
        var track2 = CreateDummyMedia("track2");
        var session = new QueueSession(0, new[] { track1, track2 })
        {
            NeighboringFilesQuery = Unsafe.As<StorageFileQueryResult>(
                RuntimeHelpers.GetUninitializedObject(typeof(StorageFileQueryResult)))
        };

        messenger.Send(new SetQueueMessage(session, shouldPlay: false));
        await Assert.That(coordinator.CanNext()).IsTrue();

        int canNavigateChangedCount = 0;
        messenger.Register<QueueCanNavigateChangedMessage>(this, (_, _) => canNavigateChangedCount++);

        coordinator.Remove(context.Items[1]);

        await Assert.That(canNavigateChangedCount).IsGreaterThan(0);
        await Assert.That(context.Items.Count).IsEqualTo(1);
        await Assert.That(coordinator.CanNext()).IsFalse();
        await Assert.That(smtc.TransportControls.IsNextEnabled).IsFalse();
    }

    [Test]
    public async Task ShuffleModeChanged_RaisesCanNavigateChanged()
    {
        var (coordinator, context, _, smtc, messenger) = CreatePlayQueueCoordinator();
        using var _ = smtc;

        var track1 = CreateDummyMedia("track1");
        var track2 = CreateDummyMedia("track2");

        messenger.Send(new SetQueueMessage(new QueueSession(1, new[] { track1, track2 }), shouldPlay: false));
        await Assert.That(coordinator.CanNext()).IsFalse();

        int canNavigateChangedCount = 0;
        messenger.Register<QueueCanNavigateChangedMessage>(this, (_, _) => canNavigateChangedCount++);

        context.ShuffleMode = true;
        await Assert.That(canNavigateChangedCount).IsGreaterThan(0);
        await Assert.That(coordinator.CanNext()).IsTrue();

        canNavigateChangedCount = 0;
        context.ShuffleMode = false;
        await Assert.That(canNavigateChangedCount).IsGreaterThan(0);
        await Assert.That(coordinator.CanNext()).IsFalse();
    }
}
