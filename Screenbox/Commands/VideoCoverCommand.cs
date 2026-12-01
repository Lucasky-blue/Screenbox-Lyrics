using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Screenbox.Core.Enums;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Messages;
using Screenbox.Core.Services;
using Screenbox.Core.ViewModels;

namespace Screenbox.Commands;

/// <summary>Chooses or removes a local fallback cover without modifying the video.</summary>
internal sealed partial class VideoCoverCommand : ICommand
{
    private readonly AsyncRelayCommand<MediaViewModel> _command;
    private readonly bool _remove;

    public VideoCoverCommand(bool remove = false)
    {
        _remove = remove;
        _command = new AsyncRelayCommand<MediaViewModel>(ExecuteAsync);
        _command.CanExecuteChanged += (_, _) => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter) => parameter is MediaViewModel
        { MediaType: MediaPlaybackType.Video, Source: IFileMediaSource } && !_command.IsRunning;
    public void Execute(object? parameter)
    {
        if (CanExecute(parameter)) _command.Execute((MediaViewModel)parameter!);
    }

    private async Task ExecuteAsync(MediaViewModel? media)
    {
        if (media?.Source is not IFileMediaSource source) return;
        try
        {
            var provider = Ioc.Default.GetRequiredService<IVideoCoverProvider>();
            if (_remove)
            {
                provider.RemoveCustom(source);
            }
            else
            {
                using var embedded = await provider.OpenEmbeddedAsync(source, CancellationToken.None);
                if (embedded is not null)
                {
                    WeakReferenceMessenger.Default.Send(new NotificationMessage(NotificationLevel.Info,
                        message: Strings.Resources.VideoEmbeddedCoverPreferred));
                    return;
                }
                var image = await Ioc.Default.GetRequiredService<IFilesService>().PickFileAsync(".png", ".jpg", ".jpeg", ".bmp");
                if (image is null) return;
                await provider.SaveCustomAsync(source, image, CancellationToken.None);
            }
            await media.RefreshThumbnailAsync(Ioc.Default.GetRequiredService<IMediaThumbnailService>());
        }
        catch (Exception)
        {
            WeakReferenceMessenger.Default.Send(new NotificationMessage(NotificationLevel.Error,
                message: Strings.Resources.VideoCoverFailed));
        }
    }
}