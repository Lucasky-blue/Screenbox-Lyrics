using System;
using System.ComponentModel;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.DependencyInjection;
using Screenbox.Core.Helpers;
using Screenbox.Core.Services;
using Screenbox.Core.ViewModels;
using Windows.Graphics.Imaging;
using Windows.UI;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;

namespace Screenbox.Controls;

/// <summary>Artwork-driven, static audio presentation; playback remains in the existing player.</summary>
public sealed partial class MusicPresentation : UserControl
{
    private PlayerPageViewModel? _player;
    private readonly IMediaThumbnailService _thumbnails = Ioc.Default.GetRequiredService<IMediaThumbnailService>();
    private readonly AccessibilitySettings _accessibility = new();
    private MediaViewModel? _media;
    private CancellationTokenSource? _artworkRequest;
    private bool _loaded;
    private Color _accent = Color.FromArgb(255, 209, 197, 233);

    public MusicPresentation()
    {
        InitializeComponent();
    }

    /// <summary>Uses the active lyric control's command, never a separate transient view model.</summary>
    internal async Task OpenLyricsAsync()
    {
        if (!_loaded) return;
        await Lyrics.ViewModel.StartAsync();
        if (_loaded && Lyrics.ViewModel.OpenLyricsCommand.CanExecute(null))
            await Lyrics.ViewModel.OpenLyricsCommand.ExecuteAsync(null);
    }

    /// <summary>Shares the owning page's player instead of constructing another event subscriber.</summary>
    internal void SetPlayer(PlayerPageViewModel player)
    {
        if (_player == player) return;
        if (_loaded && _player is not null) _player.PropertyChanged -= OnPlayerChanged;
        _player = player;
        if (!_loaded) return;
        _player.PropertyChanged += OnPlayerChanged;
        SetMedia();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_loaded) return;
        _loaded = true;
        if (_player is not null) _player.PropertyChanged += OnPlayerChanged;
        _accessibility.HighContrastChanged += OnHighContrastChanged;
        SetMedia();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _loaded = false;
        if (_player is not null) _player.PropertyChanged -= OnPlayerChanged;
        _accessibility.HighContrastChanged -= OnHighContrastChanged;
        if (_media is not null) _media.PropertyChanged -= OnMediaChanged;
        _media = null;
        _artworkRequest?.Cancel();
        CoverImage.ImageSource = null;
        Backdrop.Source = null;
    }

    private void OnPlayerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PlayerPageViewModel.Media)) SetMedia();
    }

    private void SetMedia()
    {
        if (_media is not null) _media.PropertyChanged -= OnMediaChanged;
        _media = _player?.Media;
        if (_media is not null) _media.PropertyChanged += OnMediaChanged;
        UpdateText();
        _ = LoadArtworkAsync();
    }

    private void OnMediaChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MediaViewModel.Name) or nameof(MediaViewModel.MainArtist) or nameof(MediaViewModel.Artists) or nameof(MediaViewModel.MediaInfo)) UpdateText();
        if (e.PropertyName == nameof(MediaViewModel.Thumbnail)) _ = LoadArtworkAsync();
    }

    private void UpdateText()
    {
        SongTitle.Text = _media?.Name ?? string.Empty;
        Artist.Text = _media?.MainArtist?.Name ?? _media?.MediaInfo.MusicProperties.Artist ?? string.Empty;
    }

    private async Task LoadArtworkAsync()
    {
        _artworkRequest?.Cancel();
        using CancellationTokenSource request = new();
        _artworkRequest = request;
        var media = _media;
        CoverImage.ImageSource = media?.Thumbnail;
        MissingCover.Visibility = media?.Thumbnail is null ? Visibility.Visible : Visibility.Collapsed;
        Backdrop.Source = null;
        _accent = Color.FromArgb(255, 209, 197, 233);
        ApplyPalette();
        try
        {
            if (media is null) return;
            using var stream = await _thumbnails.GetThumbnailStreamAsync(media.Source, 512, request.Token);
            if (stream is null || request.IsCancellationRequested) return;
            BitmapImage cover = new() { DecodePixelWidth = 512 };
            await cover.SetSourceAsync(stream);
            request.Token.ThrowIfCancellationRequested();
            stream.Seek(0);
            var decoder = await BitmapDecoder.CreateAsync(stream);
            // Fixed-size thumbnail bounds both palette extraction and background blur work.
            const int size = 64;
            var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight,
                new BitmapTransform { ScaledWidth = size, ScaledHeight = size, InterpolationMode = BitmapInterpolationMode.Fant },
                ExifOrientationMode.RespectExifOrientation, ColorManagementMode.ColorManageToSRgb);
            byte[] pixels = data.DetachPixelData();
            var result = await Task.Run(() => (Accent: AlbumPalette.ExtractAccent(pixels), Blur: AlbumPalette.Blur(pixels, size, size)), request.Token);
            if (request.IsCancellationRequested || !_loaded || _media != media) return;
            WriteableBitmap background = new(size, size);
            using (var output = background.PixelBuffer.AsStream())
                await output.WriteAsync(result.Blur, 0, result.Blur.Length);
            if (request.IsCancellationRequested || !_loaded || _media != media) return;
            background.Invalidate();
            CoverImage.ImageSource = cover;
            MissingCover.Visibility = Visibility.Collapsed;
            Backdrop.Source = background;
            _accent = Color.FromArgb(255, result.Accent.R, result.Accent.G, result.Accent.B);
            ApplyPalette();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            // Bad/missing artwork must never interrupt playback or lyrics.
            System.Diagnostics.Debug.WriteLine($"Artwork presentation: {ex.Message}");
        }
        finally
        {
            if (_artworkRequest == request) _artworkRequest = null;
        }
    }

    private async void OnHighContrastChanged(AccessibilitySettings sender, object args)
    {
        await Dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Normal, () =>
        {
            if (_loaded) ApplyPalette();
        });
    }

    private void ApplyPalette()
    {
        bool highContrast = _accessibility.HighContrast;
        Atmosphere.Visibility = highContrast ? Visibility.Collapsed : Visibility.Visible;
        Root.Background = highContrast
            ? new SolidColorBrush(new UISettings().GetColorValue(UIColorType.Background))
            : new SolidColorBrush(Color.FromArgb(255, 16, 16, 24));
        Brush foreground = highContrast
            ? new SolidColorBrush(new UISettings().GetColorValue(UIColorType.Foreground))
            : new SolidColorBrush(_accent);
        SongTitle.Foreground = foreground;
        Artist.Foreground = foreground;
        Lyrics.SetAccent(foreground, highContrast);
        TintStart.Color = Color.FromArgb(65, (byte)(_accent.R / 3), (byte)(_accent.G / 3), (byte)(_accent.B / 3));
        TintEnd.Color = Color.FromArgb(208, (byte)(_accent.R / 14), (byte)(_accent.G / 14), (byte)(_accent.B / 14));
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool narrow = e.NewSize.Width < 720;
        double availableHeight = Math.Max(160, e.NewSize.Height - 212);
        double coverSize = narrow ? Math.Clamp(availableHeight * 0.24, 80, 150)
            : Math.Clamp(Math.Min((e.NewSize.Width - 160) * 0.40, availableHeight - 140), 100, 380);
        ContentLayout.Margin = narrow ? new Thickness(20, 84, 20, 100) : new Thickness(56, 100, 56, 112);
        CoverColumn.Width = new GridLength(narrow ? 1 : 0.9, GridUnitType.Star);
        WordsColumn.Width = new GridLength(narrow ? 0 : 1.1, GridUnitType.Star);
        CoverRow.Height = narrow ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
        WordsRow.Height = new GridLength(narrow ? 1 : 0, GridUnitType.Star);
        Grid.SetColumn(Lyrics, narrow ? 0 : 1);
        Grid.SetRow(Lyrics, narrow ? 1 : 0);
        Details.Margin = narrow ? new Thickness(0, 0, 0, 16) : new Thickness(0, 0, 48, 0);
        Lyrics.Margin = narrow ? new Thickness(0) : new Thickness(28, 0, 0, 0);
        Cover.Width = Cover.Height = coverSize;
        Cover.CornerRadius = CoverImageBorder.CornerRadius = new CornerRadius(coverSize * 0.025);
        Details.MaxWidth = narrow ? Math.Max(120, e.NewSize.Width - 40) : coverSize + 48;
        SongTitle.FontSize = narrow ? 21 : 30;
        SongTitle.Margin = new Thickness(0, narrow ? 10 : 22, 0, 0);
        Artist.FontSize = narrow ? 15 : 21;
    }
}