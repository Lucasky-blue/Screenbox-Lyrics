using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.WinUI;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Helpers;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Windows.Devices.Enumeration;
using Windows.Storage;
using Windows.Storage.Search;
using Windows.System;

namespace Screenbox.Core.Coordinators;

/// <summary>
/// Stateful coordinator that owns library watchers/timers and invokes <see cref="ILibraryService"/> operations.
/// </summary>
public sealed partial class LibraryCoordinator : ILibraryCoordinator,
    IRecipient<SettingChangedMessage<LibrarySettingsContext, bool>>,
    IRecipient<LocalMediaUnavailableMessage>
{
    private readonly LibraryContext _context;
    private readonly ILibraryService _libraryService;
    private readonly LibrarySettingsContext _librarySettings;
    private readonly ILogger<LibraryCoordinator> _logger;
    private readonly ILocalMediaSyncService _localSync;
    private readonly DispatcherQueue _dispatcherQueue;
    private IDisposable? _musicFilesWatcher;
    private IDisposable? _videoFilesWatcher;
    private bool _disposed;

    private readonly DispatcherQueueTimer _musicRefreshTimer;
    private readonly DispatcherQueueTimer _videosRefreshTimer;
    private readonly DispatcherQueueTimer _storageDeviceRefreshTimer;

    private readonly DeviceWatcher? _portableStorageDeviceWatcher;

    private StorageFileQueryResult? _musicQuery;
    private StorageFileQueryResult? _videosQuery;
    private CancellationTokenSource? _musicFetchCts;
    private CancellationTokenSource? _videosFetchCts;

    private bool UseIndexer => _librarySettings.UseIndexer;
    private bool SearchRemovableStorage => _librarySettings.SearchRemovableStorage && SystemInformation.IsXbox;

    public LibraryCoordinator(
        LibraryContext context,
        ILibraryService libraryService,
        LibrarySettingsContext librarySettings,
        ILocalMediaSyncService localSync,
        ILogger<LibraryCoordinator> logger)
    {
        _context = context;
        _libraryService = libraryService;
        _librarySettings = librarySettings;
        _logger = logger;
        _localSync = localSync;

        DispatcherQueue dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        _dispatcherQueue = dispatcherQueue;
        _musicRefreshTimer = dispatcherQueue.CreateTimer();
        _videosRefreshTimer = dispatcherQueue.CreateTimer();
        _storageDeviceRefreshTimer = dispatcherQueue.CreateTimer();

        WeakReferenceMessenger.Default.Register<SettingChangedMessage<LibrarySettingsContext, bool>>(this);
        WeakReferenceMessenger.Default.Register<LocalMediaUnavailableMessage>(this);

        if (SystemInformation.IsXbox)
        {
            _portableStorageDeviceWatcher = DeviceInformation.CreateWatcher(DeviceClass.PortableStorageDevice);
            _portableStorageDeviceWatcher.Removed += OnPortableStorageDeviceChanged;
            _portableStorageDeviceWatcher.Updated += OnPortableStorageDeviceChanged;
        }
    }

    /// <summary>Reconcile failed local selections without changing the active queue.</summary>
    public void Receive(LocalMediaUnavailableMessage message)
    {
        _dispatcherQueue.TryExecuteOrEnqueue(() =>
        {
            if (_disposed) return;
            if (_context.Music.Songs.Any(song => string.Equals(song.Location, message.Location, StringComparison.OrdinalIgnoreCase)))
                OnMusicQueryContentsChanged(this, EventArgs.Empty);
            if (_context.Videos.Videos.Any(video => string.Equals(video.Location, message.Location, StringComparison.OrdinalIgnoreCase)))
                OnVideosQueryContentsChanged(this, EventArgs.Empty);
        });
    }

    public async void Receive(SettingChangedMessage<LibrarySettingsContext, bool> message)
    {
        if (message.PropertyName is nameof(LibrarySettingsContext.UseIndexer) or nameof(LibrarySettingsContext.SearchRemovableStorage))
        {
            try
            {
                await RefreshWatchersAsync();
                await Task.WhenAll(FetchMusicAsync(useCache: false), FetchVideosAsync(useCache: false));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to refresh library watchers after setting change.");
            }
        }
    }

    /// <inheritdoc/>
    public async Task EnsureWatchingAsync()
    {
        await EnsureWatchingMusicAsync();
        await EnsureWatchingVideosAsync();

        if (SearchRemovableStorage)
        {
            StartPortableStorageDeviceWatcher();
        }
    }

    /// <inheritdoc/>
    public async Task RefreshWatchersAsync()
    {
        StopWatching();
        await EnsureWatchingAsync();
    }

    /// <inheritdoc/>
    public async Task FetchMusicAsync(bool useCache = true)
    {
        if (_disposed || _context.MusicStorageLibrary is null || _musicQuery is null) return;
        _musicFetchCts?.Cancel();
        using CancellationTokenSource cts = new();
        _musicFetchCts = cts;
        _context.IsLoadingMusic = true;
        try
        {
            var progress = new Progress<MusicLibrary>(report =>
            {
                if (ReferenceEquals(_musicFetchCts, cts) && !cts.IsCancellationRequested) _context.Music = report;
            });
            var query = useCache ? _musicQuery : _libraryService.CreateMusicLibraryQuery(false);
            var result = await _libraryService.FetchMusicAsync(_context.MusicStorageLibrary, query, useCache, cts.Token, progress);
            cts.Token.ThrowIfCancellationRequested();
            _context.IsLoadingMusic = false;
            _context.Music = result;
        }
        catch (OperationCanceledException)
        {
            // ignored
        }
        finally
        {
            if (ReferenceEquals(_musicFetchCts, cts))
            {
                _context.IsLoadingMusic = false;
                _musicFetchCts = null;
            }
        }
    }

    /// <inheritdoc/>
    public async Task FetchVideosAsync(bool useCache = true)
    {
        if (_disposed || _context.VideosStorageLibrary is null || _videosQuery is null) return;
        _videosFetchCts?.Cancel();
        using CancellationTokenSource cts = new();
        _videosFetchCts = cts;
        _context.IsLoadingVideos = true;
        try
        {
            var progress = new Progress<VideosLibrary>(report =>
            {
                if (ReferenceEquals(_videosFetchCts, cts) && !cts.IsCancellationRequested) _context.Videos = report;
            });
            var query = useCache ? _videosQuery : _libraryService.CreateVideosLibraryQuery(false);
            var result = await _libraryService.FetchVideosAsync(_context.VideosStorageLibrary, query, useCache, cts.Token, progress);
            cts.Token.ThrowIfCancellationRequested();
            _context.IsLoadingVideos = false;
            _context.Videos = result;
        }
        catch (OperationCanceledException)
        {
            // ignored
        }
        finally
        {
            if (ReferenceEquals(_videosFetchCts, cts))
            {
                _context.IsLoadingVideos = false;
                _videosFetchCts = null;
            }
        }
    }

    public void Dispose()
    {
        _disposed = true;
        WeakReferenceMessenger.Default.UnregisterAll(this);
        StopWatching();

        if (_context.MusicStorageLibrary is { } musicLibrary)
            musicLibrary.DefinitionChanged -= OnMusicLibraryDefinitionChanged;
        if (_context.VideosStorageLibrary is { } videosLibrary)
            videosLibrary.DefinitionChanged -= OnVideosLibraryDefinitionChanged;

        if (_portableStorageDeviceWatcher is not null)
        {
            _portableStorageDeviceWatcher.Removed -= OnPortableStorageDeviceChanged;
            _portableStorageDeviceWatcher.Updated -= OnPortableStorageDeviceChanged;
        }
    }

    private void StopWatching()
    {
        _musicFetchCts?.Cancel();
        _videosFetchCts?.Cancel();
        _musicFilesWatcher?.Dispose();
        _musicFilesWatcher = null;
        _videoFilesWatcher?.Dispose();
        _videoFilesWatcher = null;
        if (_musicQuery is not null)
        {
            _musicQuery.ContentsChanged -= OnMusicQueryContentsChanged;
            _musicQuery = null;
        }

        if (_videosQuery is not null)
        {
            _videosQuery.ContentsChanged -= OnVideosQueryContentsChanged;
            _videosQuery = null;
        }

        if (_portableStorageDeviceWatcher?.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)
        {
            _portableStorageDeviceWatcher.Stop();
        }

        _musicRefreshTimer.Stop();
        _videosRefreshTimer.Stop();
        _storageDeviceRefreshTimer.Stop();
    }

    private async Task EnsureWatchingMusicAsync()
    {
        if (_context.MusicStorageLibrary is null)
        {
            _context.MusicStorageLibrary = await _libraryService.InitializeMusicLibraryAsync();
            _context.MusicStorageLibrary.DefinitionChanged += OnMusicLibraryDefinitionChanged;
        }

        if (_musicQuery is not null && ShouldUpdateQuery(_musicQuery, UseIndexer))
        {
            _musicQuery.ContentsChanged -= OnMusicQueryContentsChanged;
            _musicQuery = null;
        }

        var hasAccess = true;
        if (SystemInformation.IsKnownFolderRequestAccessSupported)
        {
            var result = await KnownFolders.RequestAccessAsync(KnownFolderId.MusicLibrary);
            hasAccess = result == KnownFoldersAccessStatus.Allowed ||
                        (SystemInformation.IsKnownFolderAllowedPerAppFolderSupported &&
                         result == KnownFoldersAccessStatus.AllowedPerAppFolder);
        }

        if (_musicQuery is null && hasAccess)
        {
            _musicQuery = _libraryService.CreateMusicLibraryQuery(UseIndexer);
            _musicQuery.ContentsChanged += OnMusicQueryContentsChanged;
            // A query must be evaluated to start receiving ContentsChanged events.
            await _musicQuery.GetItemCountAsync();
        }

        if (hasAccess && !_disposed)
        {
            // Subscribe before enumeration and keep the subscription across fetches.
            _musicFilesWatcher ??= _localSync.WatchLibrary(
                _context.MusicStorageLibrary.Folders.Select(folder => folder.Path),
                () => OnMusicQueryContentsChanged(_localSync, EventArgs.Empty));
        }
    }

    private async Task EnsureWatchingVideosAsync()
    {
        if (_context.VideosStorageLibrary is null)
        {
            _context.VideosStorageLibrary = await _libraryService.InitializeVideosLibraryAsync();
            _context.VideosStorageLibrary.DefinitionChanged += OnVideosLibraryDefinitionChanged;
        }

        if (_videosQuery is not null && ShouldUpdateQuery(_videosQuery, UseIndexer))
        {
            _videosQuery.ContentsChanged -= OnVideosQueryContentsChanged;
            _videosQuery = null;
        }

        var hasAccess = true;
        if (SystemInformation.IsKnownFolderRequestAccessSupported)
        {
            var result = await KnownFolders.RequestAccessAsync(KnownFolderId.VideosLibrary);
            hasAccess = result == KnownFoldersAccessStatus.Allowed ||
                        (SystemInformation.IsKnownFolderAllowedPerAppFolderSupported &&
                         result == KnownFoldersAccessStatus.AllowedPerAppFolder);
        }

        if (_videosQuery is null && hasAccess)
        {
            _videosQuery = _libraryService.CreateVideosLibraryQuery(UseIndexer);
            _videosQuery.ContentsChanged += OnVideosQueryContentsChanged;
            await _videosQuery.GetItemCountAsync();
        }

        if (hasAccess && !_disposed)
        {
            _videoFilesWatcher ??= _localSync.WatchLibrary(
                _context.VideosStorageLibrary.Folders.Select(folder => folder.Path),
                () => OnVideosQueryContentsChanged(_localSync, EventArgs.Empty));
        }
    }

    private void OnMusicLibraryDefinitionChanged(StorageLibrary sender, object args)
    {
        _dispatcherQueue.TryExecuteOrEnqueue(async () =>
        {
            if (_disposed) return;
            try
            {
                _musicFilesWatcher?.Dispose();
                _musicFilesWatcher = null;
                await EnsureWatchingMusicAsync();
                OnMusicQueryContentsChanged(sender, args);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to observe changed music library folders.");
            }
        });
    }

    private void OnVideosLibraryDefinitionChanged(StorageLibrary sender, object args)
    {
        _dispatcherQueue.TryExecuteOrEnqueue(async () =>
        {
            if (_disposed) return;
            try
            {
                _videoFilesWatcher?.Dispose();
                _videoFilesWatcher = null;
                await EnsureWatchingVideosAsync();
                OnVideosQueryContentsChanged(sender, args);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to observe changed video library folders.");
            }
        });
    }

    private void OnMusicQueryContentsChanged(object sender, object args)
    {
        async void FetchAction()
        {
            try
            {
                await FetchMusicAsync(useCache: false);
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Failed to refresh the music library after a contents change notification.");
            }
        }

        // All notifications invalidate discovery, regardless of which source arrives last.
        _dispatcherQueue.TryExecuteOrEnqueue(() =>
        {
            if (!_disposed) _musicRefreshTimer.Debounce(FetchAction, TimeSpan.FromMilliseconds(1000));
        });
    }

    private void OnVideosQueryContentsChanged(object sender, object args)
    {
        async void FetchAction()
        {
            try
            {
                await FetchVideosAsync(useCache: false);
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Failed to refresh the videos library after a contents change notification.");
            }
        }

        _dispatcherQueue.TryExecuteOrEnqueue(() =>
        {
            if (!_disposed) _videosRefreshTimer.Debounce(FetchAction, TimeSpan.FromMilliseconds(1000));
        });
    }

    private void OnPortableStorageDeviceChanged(DeviceWatcher sender, DeviceInformationUpdate args)
    {
        if (!SearchRemovableStorage) return;

        async void FetchAction()
        {
            try
            {
                await FetchVideosAsync();
                await FetchMusicAsync();
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Failed to refresh libraries after a portable storage device change.");
            }
        }

        _storageDeviceRefreshTimer.Debounce(FetchAction, TimeSpan.FromMilliseconds(1000));
    }

    private void StartPortableStorageDeviceWatcher()
    {
        if (_portableStorageDeviceWatcher?.Status is DeviceWatcherStatus.Created or DeviceWatcherStatus.Stopped)
        {
            _portableStorageDeviceWatcher.Start();
        }
    }

    private static bool ShouldUpdateQuery(IStorageQueryResultBase query, bool useIndexer)
    {
        QueryOptions options = query.GetCurrentQueryOptions();
        bool agree1 = !useIndexer && options.IndexerOption == IndexerOption.DoNotUseIndexer;
        bool agree2 = useIndexer && options.IndexerOption != IndexerOption.DoNotUseIndexer;
        return !agree1 && !agree2;
    }
}
