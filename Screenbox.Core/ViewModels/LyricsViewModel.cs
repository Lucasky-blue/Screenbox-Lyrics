using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Events;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Playback;
using Screenbox.Core.Services;
using Windows.Storage;
using Windows.System;
using CommunityToolkit.WinUI;
using System.IO;

namespace Screenbox.Core.ViewModels;

/// <summary>Loads local lyrics and follows the player's actual clock, including seeks and repeats.</summary>
public sealed partial class LyricsViewModel : ObservableRecipient,
    IRecipient<QueueCurrentItemChangedMessage>, IRecipient<PropertyChangedMessage<IMediaPlayer?>>
{
    /// <summary>Lines displayed in the virtualized lyric list.</summary>
    [ObservableProperty] public partial IReadOnlyList<LyricLineViewModel> Lines { get; set; } = [];
    /// <summary>The active line, or null before the first timestamp.</summary>
    [ObservableProperty] public partial LyricLineViewModel? CurrentLine { get; set; }
    /// <summary>Whether a file is being loaded.</summary>
    [ObservableProperty] public partial bool IsLoading { get; set; }
    /// <summary>Whether a loaded file was invalid or could not be read.</summary>
    [ObservableProperty] public partial bool HasError { get; set; }
    /// <summary>Whether the loaded file contains synchronized lines.</summary>
    [ObservableProperty] public partial bool HasLyrics { get; set; }
    /// <summary>Whether a song is available for manual lyric selection.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenLyricsCommand))]
    public partial bool HasMedia { get; set; }

    private readonly ILyricsService _lyricsService;
    private readonly IFilesService _filesService;
    private readonly PlayerContext _playerContext;
    private readonly PlayQueueContext _queueContext;
    private readonly ILogger<LyricsViewModel> _logger;
    private readonly DispatcherQueue _dispatcher;
    private CancellationTokenSource? _loadCts;
    private IMediaPlayer? _subscribedPlayer;
    private IMediaSource? _source;
    private LrcDocument _document = LrcDocument.Empty;
    private bool _isStarted;
    private readonly ILocalMediaSyncService _localSync;
    private readonly DispatcherQueueTimer _refreshTimer;
    private readonly Dictionary<string, StorageFile> _selectedLyrics = new(StringComparer.OrdinalIgnoreCase);
    private IDisposable? _watcher;

    /// <summary>Creates a view model; activation is owned by the lyric control's load/unload lifecycle.</summary>
    public LyricsViewModel(ILyricsService lyricsService, IFilesService filesService,
        PlayerContext playerContext, PlayQueueContext queueContext, ILogger<LyricsViewModel> logger,
        ILocalMediaSyncService localSync)
    {
        _lyricsService = lyricsService;
        _filesService = filesService;
        _playerContext = playerContext;
        _queueContext = queueContext;
        _logger = logger;
        _dispatcher = DispatcherQueue.GetForCurrentThread();
        _localSync = localSync;
        _refreshTimer = _dispatcher.CreateTimer();
    }

    /// <summary>Subscribes once and initializes from the current queue, including late-created views.</summary>
    public async Task StartAsync()
    {
        if (_isStarted) return;
        _isStarted = true;
        Messenger.Register<QueueCurrentItemChangedMessage>(this);
        Messenger.Register<PropertyChangedMessage<IMediaPlayer?>>(this);
        AttachPlayer(_playerContext.MediaPlayer);
        await ChangeSourceAsync(_queueContext.CurrentItem?.Media.Source);
    }

    /// <summary>Cancels pending I/O and detaches native events when the control unloads.</summary>
    public void Stop()
    {
        _isStarted = false;
        _refreshTimer.Stop();
        _watcher?.Dispose();
        _watcher = null;
        Messenger.UnregisterAll(this);
        CancelLoad();
        AttachPlayer(null);
        _source = null;
        Clear();
    }

    /// <inheritdoc/>
    public async void Receive(QueueCurrentItemChangedMessage message)
    {
        // Queue notifications are dispatched on the UI thread by PlayQueueCoordinator.
        await ChangeSourceAsync(message.Value?.Source);
    }

    /// <inheritdoc/>
    public void Receive(PropertyChangedMessage<IMediaPlayer?> message)
    {
        if (message.Sender is PlayerContext) AttachPlayer(message.NewValue);
    }

    private async Task ChangeSourceAsync(IMediaSource? source)
    {
        _refreshTimer.Stop();
        _watcher?.Dispose();
        _watcher = null;
        CancelLoad();
        _source = source;
        HasMedia = source is not null;
        Clear();
        if (source is null) return;
        WatchSource(source);
        var cts = _loadCts = new CancellationTokenSource();
        _selectedLyrics.TryGetValue(source.Location, out StorageFile? selected);
        await LoadAsync(source, selected, cts);
    }

    [RelayCommand(CanExecute = nameof(HasMedia))]
    private async Task OpenLyricsAsync()
    {
        IMediaSource? source = _source;
        CancellationTokenSource? originalLoad = _loadCts;
        try
        {
            StorageFile? file = await _filesService.PickFileAsync(".lrc");
            // A file picker can outlive a track change or unloading the view.
            if (file is null || !_isStarted || source is null || source != _source || originalLoad != _loadCts) return;
            CancelLoad();
            _selectedLyrics[source.Location] = file;
            WatchSource(source);
            var cts = _loadCts = new CancellationTokenSource();
            Clear();
            await LoadAsync(source, file, cts);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Could not open the lyrics picker.");
            if (_isStarted && source == _source) HasError = true;
        }
    }

    private void WatchSource(IMediaSource source)
    {
        _watcher?.Dispose();
        var locations = new List<string>();
        if (source is IFileMediaSource)
        {
            locations.Add(source.Location);
            locations.Add(Path.ChangeExtension(source.Location, ".lrc"));
        }
        if (_selectedLyrics.TryGetValue(source.Location, out StorageFile? selected)) locations.Add(selected.Path);
        _watcher = _localSync.Watch(locations, () => _dispatcher.TryEnqueue(() =>
        {
            if (!_isStarted || _source != source) return;
            _refreshTimer.Debounce(RefreshLyrics, TimeSpan.FromMilliseconds(500));
        }));
    }

    private async void RefreshLyrics()
    {
        IMediaSource? source = _source;
        if (!_isStarted || source is null) return;
        CancelLoad();
        var cts = _loadCts = new CancellationTokenSource();
        try
        {
            // Resolve handles again after an atomic replacement at the same path.
            if (source is IFileMediaSource fileSource &&
                await _filesService.TryGetFileFromPathAsync(source.Location) is { } audio)
                fileSource.UpdateStorageFile(audio);
            _selectedLyrics.TryGetValue(source.Location, out StorageFile? selected);
            if (selected is not null)
            {
                selected = await _filesService.TryGetFileFromPathAsync(selected.Path);
                if (selected is null)
                {
                    if (cts == _loadCts && _isStarted) Clear();
                    return;
                }
            }
            if (cts != _loadCts || !_isStarted) return;
            await LoadAsync(source, selected, cts);
        }
        catch (Exception exception)
        {
            _logger.LogDebug(exception, "Could not refresh changed local lyrics.");
        }
    }

    private async Task LoadAsync(IMediaSource source, StorageFile? file, CancellationTokenSource cts)
    {
        IsLoading = true;
        try
        {
            LrcDocument? document = file is null
                ? await _lyricsService.FindAsync(source, cts.Token)
                : await _lyricsService.ReadAsync(file, cts.Token);
            if (cts != _loadCts || !_isStarted) return;
            _document = document ?? LrcDocument.Empty;
            Lines = _document.Lines.Select(line => new LyricLineViewModel(line)).ToArray();
            HasLyrics = Lines.Count > 0;
            HasError = document is not null && !HasLyrics;
            UpdatePosition();
        }
        catch (OperationCanceledException)
        {
            // A newer track/file owns the display now.
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Could not load local lyrics.");
            if (cts == _loadCts && _isStarted) HasError = true;
        }
        finally
        {
            if (cts == _loadCts) IsLoading = false;
        }
    }

    private void CancelLoad()
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = null;
    }

    private void Clear()
    {
        CurrentLine = null;
        Lines = [];
        _document = LrcDocument.Empty;
        HasLyrics = false;
        HasError = false;
        IsLoading = false;
    }

    private void AttachPlayer(IMediaPlayer? player)
    {
        if (_subscribedPlayer is not null) _subscribedPlayer.PositionChanged -= OnPositionChanged;
        _subscribedPlayer = player;
        if (player is not null) player.PositionChanged += OnPositionChanged;
        UpdatePosition();
    }

    private void OnPositionChanged(IMediaPlayer sender, ValueChangedEventArgs<TimeSpan> args)
    {
        _dispatcher.TryEnqueue(() =>
        {
            if (_isStarted && sender == _subscribedPlayer) UpdatePosition();
        });
    }

    private void UpdatePosition()
    {
        if (_subscribedPlayer?.PlaybackItem?.Source != _source) return;
        int index = _document.FindLineIndex(_subscribedPlayer?.Position ?? TimeSpan.Zero);
        LyricLineViewModel? line = index >= 0 ? Lines[index] : null;
        if (line == CurrentLine) return;
        if (CurrentLine is not null) CurrentLine.IsCurrent = false;
        if (line is not null) line.IsCurrent = true;
        CurrentLine = line;
    }
}