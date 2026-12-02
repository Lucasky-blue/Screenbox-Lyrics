using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Screenbox.Core.Contexts;
using Screenbox.Core.Coordinators;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Enums;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Windows.System;

namespace Screenbox.Core.ViewModels;

public sealed partial class MusicPageViewModel : ObservableRecipient,
    IRecipient<PropertyChangedMessage<MusicLibrary>>
{
    [ObservableProperty] public partial bool HasContent { get; set; }

    /// <summary>Gets a value indicating whether the Music library is available, used to enable the add-folder command.</summary>
    public bool LibraryLoaded => _libraryContext.MusicStorageLibrary != null;

    private readonly LibraryContext _libraryContext;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly ILibraryCoordinator _libraryCoordinator;
    private readonly ILogger<MusicPageViewModel> _logger;
    private bool _refreshing;

    public MusicPageViewModel(LibraryContext libraryContext, ILibraryCoordinator libraryCoordinator,
        ILogger<MusicPageViewModel> logger)
    {
        _libraryContext = libraryContext;
        _libraryCoordinator = libraryCoordinator;
        _logger = logger;
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        HasContent = true;

        Messenger.Register<PropertyChangedMessage<MusicLibrary>>(this);
    }

    public void Receive(PropertyChangedMessage<MusicLibrary> message)
    {
        _dispatcherQueue.TryEnqueue(UpdateSongs);
    }

    public void UpdateSongs()
    {
        HasContent = _libraryContext.Music.Songs.Count > 0 || _libraryContext.IsLoadingMusic;
        AddFolderCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Discovers files independently of the index and change journal on return.</summary>
    public async Task RefreshAsync()
    {
        if (_refreshing) return;
        _refreshing = true;
        try
        {
            await _libraryCoordinator.FetchMusicAsync(useCache: false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not refresh the music page.");
        }
        finally
        {
            _refreshing = false;
            UpdateSongs();
        }
    }

    /// <summary>
    /// Requests adding a new folder to the Music library.
    /// </summary>
    [RelayCommand(CanExecute = nameof(LibraryLoaded))]
    private async Task AddFolderAsync()
    {
        try
        {
            await _libraryContext.MusicStorageLibrary?.RequestAddFolderAsync();
        }
        catch (Exception e)
        {
            Messenger.Send(new NotificationMessage(NotificationLevel.Error, NotificationKind.FolderAddFailed, message: e.Message));
        }
    }

}

