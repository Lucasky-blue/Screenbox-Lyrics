using Screenbox.Core.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.WinUI;
using Screenbox.Core.Factories;
using Screenbox.Core.Helpers;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Messages;
using Screenbox.Core.Services;
using Windows.Storage;
using Windows.Storage.Search;
using Windows.System;

namespace Screenbox.Core.ViewModels;

public partial class FolderViewPageViewModel : ObservableRecipient,
    IRecipient<RefreshFolderMessage>
{
    public string TitleText => BreadcrumbLocations.LastOrDefault()?.Name ?? string.Empty;

    public ObservableCollection<StorageItemViewModel> Items { get; } = [];

    // Due to some regression in BreadcrumbBar, each breadcrumb item must be a string,
    // so we need to maintain a separate list of StorageFolder for navigation.
    public string[] Breadcrumbs { get; private set; } = [];

    public StorageFolder[] BreadcrumbLocations { get; private set; } = [];

    internal NavigationMetadata? NavData { get; private set; }

    [ObservableProperty] public partial StorageItemViewModel? ContextItem { get; set; }
    [ObservableProperty] public partial bool IsEmpty { get; set; }
    [ObservableProperty] public partial bool IsLoading { get; set; }

    private readonly IFilesService _filesService;
    private readonly INavigationService _navigationService;
    private readonly StorageItemViewModelFactory _storageVmFactory;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly DispatcherQueueTimer _loadingTimer;
    private readonly List<MediaViewModel> _playableItems = [];
    private bool _isActive;
    private object? _source;
    private readonly ILocalMediaSyncService _localSync;
    private Task? _refreshTask;
    private bool _refreshPending;
    private readonly DispatcherQueueTimer _refreshTimer;
    private readonly Dictionary<string, (LocalMediaSnapshot Snapshot, StorageItemViewModel Item)> _fileItems = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, StorageItemViewModel> _folderItems = new(StringComparer.OrdinalIgnoreCase);
    private StorageItemQueryResult? _folderQuery;
    private IDisposable? _watcher;
    private IStorageQueryResultBase? _watchedQuery;
    private int _navigationVersion;

    public FolderViewPageViewModel(IFilesService filesService, INavigationService navigationService,
        StorageItemViewModelFactory storageVmFactory, ILocalMediaSyncService localSync)
    {
        _filesService = filesService;
        _storageVmFactory = storageVmFactory;
        _navigationService = navigationService;
        _localSync = localSync;
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        _loadingTimer = _dispatcherQueue.CreateTimer();
        _refreshTimer = _dispatcherQueue.CreateTimer();

        Messenger.Register<RefreshFolderMessage>(this);
    }

    public void Receive(RefreshFolderMessage message)
    {
        if (!_isActive) return;
        QueueRefresh();
    }

    public async Task OnNavigatedTo(object? parameter)
    {
        OnNavigatedFrom();
        _isActive = true;
        _navigationVersion++;
        _source = parameter;
        NavData = parameter as NavigationMetadata;
        Items.Clear();
        _playableItems.Clear();
        await RefreshAsync();
    }

    public void OnBreadcrumbBarItemClicked(int index)
    {
        IReadOnlyList<StorageFolder> crumbs = BreadcrumbLocations.Take(index + 1).ToArray();
        if (NavData != null)
        {
            if (index == 0)
            {
                _navigationService.Navigate(NavData.RootViewModelType);
            }
            else
            {
                _navigationService.Navigate(typeof(FolderViewPageViewModel),
                    new NavigationMetadata(NavData.RootViewModelType, crumbs));
            }
        }
        else
        {
            _navigationService.Navigate(typeof(FolderViewPageViewModel),
                new NavigationMetadata(typeof(FolderViewPageViewModel), crumbs));
        }
    }

    [DynamicWindowsRuntimeCast(typeof(StorageLibrary))]
    [DynamicWindowsRuntimeCast(typeof(StorageFileQueryResult))]
    private async Task FetchContentAsync(object? parameter)
    {
        switch (parameter)
        {
            case IReadOnlyList<StorageFolder> { Count: > 0 } breadcrumbs:
                BreadcrumbLocations = [.. breadcrumbs];
                Breadcrumbs = breadcrumbs.Select(f => f.DisplayName).ToArray();
                await FetchFolderContentAsync(breadcrumbs.Last());
                break;
            case StorageLibrary library:
                await FetchFolderContentAsync(library);
                break;
            case StorageFileQueryResult queryResult:
                await FetchQueryItemAsync(queryResult);
                break;
            case "VideosLibrary":   // Special case for VideosPage
                // VideosPage needs to serialize navigation state so it cannot set nav data
                try
                {
                    BreadcrumbLocations = [SystemInformation.IsXbox ? KnownFolders.RemovableDevices : KnownFolders.VideosLibrary];
                    Breadcrumbs = [BreadcrumbLocations[0].DisplayName];
                    NavData = new NavigationMetadata(typeof(VideosPageViewModel), BreadcrumbLocations);
                    await FetchFolderContentAsync(BreadcrumbLocations[0]);
                }
                catch (Exception)
                {
                    // pass
                }
                break;
        }
    }

    public void OnNavigatedFrom()
    {
        _isActive = false;
        _navigationVersion++;
        _refreshTimer.Stop();
        _loadingTimer.Stop();
        IsLoading = false;
        _watcher?.Dispose();
        _watcher = null;
        WatchQuery(null);
        _folderQuery = null;
        _fileItems.Clear();
        _folderItems.Clear();
        _refreshPending = false;
    }

    protected virtual void Navigate(object? parameter = null)
    {
        // _navigationService.NavigateExisting(typeof(FolderViewPageViewModel), parameter);
        _navigationService.Navigate(typeof(FolderViewPageViewModel),
            new NavigationMetadata(NavData?.RootViewModelType ?? typeof(FolderViewPageViewModel), parameter));
    }

    [RelayCommand]
    private void Play(StorageItemViewModel? item)
    {
        if (item?.Media == null) return;
        if (item.Media.Source is IExpandableMediaSource)
        {
            Messenger.Send(new PlayMediaMessage(item.Media, false));
        }
        else
        {
            Messenger.SendQueueAndPlay(item.Media, _playableItems, true);
        }
    }

    [RelayCommand]
    private void PlayNext(StorageItemViewModel? item)
    {
        if (item?.Media == null) return;
        Messenger.SendPlayNext(item.Media);
    }

    [RelayCommand]
    private void AddToQueue(StorageItemViewModel? item)
    {
        if (item?.Media == null) return;
        Messenger.SendAddToQueue(item.Media);
    }

    [RelayCommand]
    [DynamicWindowsRuntimeCast(typeof(StorageFolder))]
    private void Click(StorageItemViewModel? item)
    {
        if (item?.Media != null)
        {
            Play(item);
        }
        else if (item?.StorageItem is StorageFolder folder)
        {
            StorageFolder[] crumbs = BreadcrumbLocations.Append(folder).ToArray();
            Navigate(crumbs);
        }
    }

    private async Task FetchQueryItemAsync(StorageFileQueryResult query)
    {
        WatchQuery(query);
        int version = _navigationVersion;
        var result = new List<StorageItemViewModel>();
        bool showProgress = Items.Count == 0;

        uint fetchIndex = 0;
        while (_isActive)
        {
            IReadOnlyList<StorageFile> items = await query.GetFilesAsync(fetchIndex, 30);
            if (!_isActive || version != _navigationVersion) return;
            if (items.Count == 0) break;
            fetchIndex += (uint)items.Count;
            foreach (StorageFile storageFile in items)
            {
                result.Add(GetPreviewItem(storageFile));
            }
            if (showProgress) ApplyItems(result);
        }

        await RefreshItemsAsync(result, version, showProgress);
        if (!_isActive || version != _navigationVersion) return;
        ApplyItems(result);
    }

    [DynamicWindowsRuntimeCast(typeof(StorageFile))]
    private async Task FetchFolderContentAsync(StorageFolder folder)
    {
        int version = _navigationVersion;
        var result = new List<StorageItemViewModel>();
        bool showProgress = Items.Count == 0;
        // A query and its subscriptions belong to the navigation session, not a scan.
        // Recreating them on every notification can restart Windows query notifications.
        StorageItemQueryResult itemQuery;
        if (_folderQuery is null)
        {
            _folderQuery = _filesService.GetSupportedItems(folder);
            WatchQuery(_folderQuery);
            _watcher = _localSync.Watch(new[] { folder.Path }, () => QueueRefresh(version));
            // Enumerate the watched query once to arm its ContentsChanged notifications.
            itemQuery = _folderQuery;
        }
        else
        {
            // A long-lived query may return cached results until Windows delivers its
            // notification. Use a fresh, unsubscribed query for explicit/filesystem refreshes.
            itemQuery = _filesService.GetSupportedItems(folder);
        }
        uint fetchIndex = 0;
        while (_isActive)
        {
            IReadOnlyList<IStorageItem> items = await itemQuery.GetItemsAsync(fetchIndex, 30);
            if (!_isActive || version != _navigationVersion) return;
            if (items.Count == 0) break;
            fetchIndex += (uint)items.Count;
            foreach (IStorageItem storageItem in items)
            {
                result.Add(storageItem is StorageFile file ? GetPreviewItem(file) : GetFolderItem(storageItem));
            }
            if (showProgress) ApplyItems(result);
        }

        await RefreshItemsAsync(result, version, showProgress);
        if (!_isActive || version != _navigationVersion) return;
        ApplyItems(result);
    }

    private async Task FetchFolderContentAsync(StorageLibrary library)
    {
        if (library.Folders.Count <= 0)
        {
            ApplyItems([]);
            return;
        }

        if (library.Folders.Count == 1)
        {
            // StorageLibrary is always the root
            // Fetch content of the only folder if applicable
            StorageFolder folder = library.Folders[0];
            BreadcrumbLocations = [folder];
            Breadcrumbs = [folder.DisplayName];
            await FetchFolderContentAsync(folder);
        }
        else
        {
            int version = _navigationVersion;
            var result = new List<StorageItemViewModel>();
            foreach (StorageFolder folder in library.Folders)
            {
                StorageItemViewModel item = GetFolderItem(folder);
                result.Add(item);
            }

            ApplyItems(result);
            await RefreshItemsAsync(result, version, true);
        }
    }

    private StorageItemViewModel GetPreviewItem(StorageFile file) =>
        _storageVmFactory.GetInstance(file);

    /// <summary>Enriches visible rows without blocking enumeration or moving work off the UI dispatcher.</summary>
    private async Task RefreshItemsAsync(List<StorageItemViewModel> items, int version, bool showProgress)
    {
        for (int offset = 0; offset < items.Count; offset += 4)
        {
            if (!_isActive || version != _navigationVersion) return;
            int count = Math.Min(4, items.Count - offset);
            var tasks = new Task<StorageItemViewModel>[count];
            for (int i = 0; i < count; i++) tasks[i] = RefreshItemAsync(items[offset + i]);
            StorageItemViewModel[] refreshed = await Task.WhenAll(tasks);
            if (!_isActive || version != _navigationVersion) return;
            for (int i = 0; i < count; i++)
            {
                items[offset + i] = refreshed[i];
                if (showProgress && !ReferenceEquals(Items[offset + i], refreshed[i]))
                    Items[offset + i] = refreshed[i];
            }
        }
    }

    private async Task<StorageItemViewModel> RefreshItemAsync(StorageItemViewModel item)
    {
        if (item.StorageItem is StorageFile file) return await GetCurrentItemAsync(file, item.Media);
        await item.UpdateCaptionAsync();
        return item;
    }

    private StorageItemViewModel GetFolderItem(IStorageItem folder)
    {
        if (_folderItems.TryGetValue(folder.Path, out var item) &&
            item.Name == folder.Name && item.DateCreated == folder.DateCreated) return item;
        return _folderItems[folder.Path] = _storageVmFactory.GetInstance(folder);
    }

    private void ApplyItems(IReadOnlyList<StorageItemViewModel> result)
    {
        // Identical snapshots emit no collection events: retain selection, containers and covers.
        Items.SyncItems(result);
        _playableItems.Clear();
        _playableItems.AddRange(result.Select(item => item.Media)
            .OfType<MediaViewModel>().Where(media => media.Source is not IExpandableMediaSource));
        IsEmpty = Items.Count == 0;
    }

    private async void RefreshFolderContent()
    {
        await RefreshAsync();
    }

    /// <summary>Coalesces concurrent requests into one pending scan; navigation invalidates older results.</summary>
    public Task RefreshAsync()
    {
        if (!_isActive) return Task.CompletedTask;
        _refreshPending = true;
        if (_refreshTask is not { IsCompleted: false }) _refreshTask = RefreshPendingAsync();
        return _refreshTask;
    }

    private async Task RefreshPendingAsync()
    {
        while (_isActive && _refreshPending)
        {
            _refreshPending = false;
            await RefreshOnceAsync();
        }
    }

    private async Task RefreshOnceAsync()
    {
        int version = _navigationVersion;
        try
        {
            if (!_isActive || version != _navigationVersion) return;
            // Background scans keep the existing view visible, even when enumeration is slow.
            if (Items.Count == 0)
                _loadingTimer.Debounce(() => IsLoading = true, TimeSpan.FromMilliseconds(800));
            await FetchContentAsync(NavData?.Parameter ?? _source);
            if (!_isActive || version != _navigationVersion) return;
            var visiblePaths = Items.Select(item => item.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (string path in _fileItems.Keys.Where(path => !visiblePaths.Contains(path)).ToArray()) _fileItems.Remove(path);
            foreach (string path in _folderItems.Keys.Where(path => !visiblePaths.Contains(path)).ToArray()) _folderItems.Remove(path);
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            // Removed/offline folders must not leave a playable stale snapshot on screen.
            if (version == _navigationVersion)
            {
                ApplyItems([]);
            }
        }
        finally
        {
            _loadingTimer.Stop();
            IsLoading = false;
        }
    }

    private async Task<StorageItemViewModel> GetCurrentItemAsync(StorageFile file, MediaViewModel? preview = null)
    {
        int version = _navigationVersion;
        LocalMediaSnapshot snapshot = await _localSync.InspectAsync(file.Path);
        if (!_isActive || version != _navigationVersion) return _storageVmFactory.GetInstance(file);
        if (_fileItems.TryGetValue(file.Path, out var cached) && cached.Snapshot == snapshot) return cached.Item;
        StorageItemViewModel item = await _storageVmFactory.GetRefreshedInstanceAsync(file, cached.Item?.Media ?? preview);
        if (_isActive && version == _navigationVersion) _fileItems[file.Path] = (snapshot, item);
        return item;
    }

    private void WatchQuery(IStorageQueryResultBase? query)
    {
        if (_watchedQuery == query) return;
        if (_watchedQuery is not null) _watchedQuery.ContentsChanged -= OnQueryChanged;
        _watchedQuery = query;
        if (query is not null) query.ContentsChanged += OnQueryChanged;
    }

    private void OnQueryChanged(IStorageQueryResultBase sender, object args)
    {
        if (ReferenceEquals(sender, _watchedQuery)) QueueRefresh();
    }

    private void QueueRefresh() => QueueRefresh(_navigationVersion);

    private void QueueRefresh(int version)
    {
        _dispatcherQueue.TryEnqueue(() =>
        {
            if (_isActive && version == _navigationVersion)
                _refreshTimer.Debounce(RefreshFolderContent, TimeSpan.FromMilliseconds(500));
        });
    }
}
