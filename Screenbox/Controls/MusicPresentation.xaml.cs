using System;
using System.ComponentModel;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.DependencyInjection;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.Services;
using Screenbox.Core.ViewModels;
using Screenbox.Helpers;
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
    private readonly PlayerSettingsContext _settings = Ioc.Default.GetRequiredService<PlayerSettingsContext>();
    private MediaViewModel? _media;
    private CancellationTokenSource? _artworkRequest;
    private bool _loaded;
    private Color _accent = Color.FromArgb(255, 209, 197, 233);
    private bool _lightArtwork;
    private bool _mirrorReady;
    private bool UseMirror => _settings.MusicPresentationStyle == MusicPresentationStyle.MirrorExtension && !_accessibility.HighContrast;

    /// <summary>Notifies the owning player when artwork changes the appropriate chrome theme.</summary>
    public event EventHandler? PaletteChanged;

    /// <summary>Leaves classic/fallback chrome unchanged; mirror controls follow artwork brightness.</summary>
    internal ElementTheme ChromeTheme => UseMirror && _mirrorReady
        ? (_lightArtwork ? ElementTheme.Light : ElementTheme.Dark) : ElementTheme.Default;

    /// <summary>Accent is available only when mirror artwork is ready and high contrast is off.</summary>
    internal Color? ChromeAccent => UseMirror && _mirrorReady ? _accent : null;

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
        _settings.PropertyChanged += OnSettingsChanged;
        SetMedia();
        UpdateLayoutForStyle();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _loaded = false;
        if (_player is not null) _player.PropertyChanged -= OnPlayerChanged;
        _accessibility.HighContrastChanged -= OnHighContrastChanged;
        _settings.PropertyChanged -= OnSettingsChanged;
        if (_media is not null) _media.PropertyChanged -= OnMediaChanged;
        _media = null;
        _artworkRequest?.Cancel();
        CoverImage.ImageSource = null;
        Backdrop.Source = null;
        MirrorBackdrop.Source = null;
        MirrorCover.Source = null;
        _mirrorReady = false;
    }

    private void OnPlayerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PlayerPageViewModel.Media)) SetMedia();
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(PlayerSettingsContext.MusicPresentationStyle)) return;
        _ = LoadArtworkAsync();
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
        MirrorBackdrop.Source = null;
        MirrorCover.Source = null;
        _mirrorReady = false;
        _lightArtwork = false;
        _accent = Color.FromArgb(255, 209, 197, 233);
        ApplyPalette();
        UpdateLayoutForStyle();
        try
        {
            if (media is null) return;
            using var stream = await _thumbnails.GetThumbnailStreamAsync(media.Source, UseMirror ? 1024u : 512u, request.Token);
            if (stream is null || request.IsCancellationRequested) return;
            BitmapImage cover = new() { DecodePixelWidth = 512 };
            await cover.SetSourceAsync(stream);
            request.Token.ThrowIfCancellationRequested();
            stream.Seek(0);
            var decoder = await BitmapDecoder.CreateAsync(stream);
            if (UseMirror)
            {
                await LoadMirrorAsync(media, decoder, request.Token);
                if (request.IsCancellationRequested || !_loaded || _media != media) return;
                CoverImage.ImageSource = cover;
                MissingCover.Visibility = Visibility.Collapsed;
                ApplyPalette();
                UpdateLayoutForStyle();
                return;
            }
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

    /// <summary>Processes only on artwork/style changes; resizing merely moves cached images.</summary>
    private async Task LoadMirrorAsync(MediaViewModel media, BitmapDecoder decoder, CancellationToken token)
    {
        // Both resolutions use the same centered square crop. No subject recognition or separate zooms.
        var palette = await ArtworkPaletteCache.GetAsync(media, decoder);
        if (palette is null) return;
        token.ThrowIfCancellationRequested();
        var small = (palette.Pixels, palette.Size);
        var large = await ArtworkPaletteCache.DecodeSquareAsync(decoder, 768);
        token.ThrowIfCancellationRequested();
        var prepared = await Task.Run(() =>
        {
            token.ThrowIfCancellationRequested();
            byte[] extended = MirrorArtwork.Extend(small.Pixels, small.Size);
            byte[] blurred = AlbumPalette.Blur(extended, small.Size * 2, small.Size * 2, 6);
            token.ThrowIfCancellationRequested();
            return (Background: blurred, Cover: MirrorArtwork.Feather(large.Pixels, large.Size));
        }, token);
        var background = await CreateBitmapAsync(prepared.Background, small.Size * 2);
        var cover = await CreateBitmapAsync(prepared.Cover, large.Size);
        token.ThrowIfCancellationRequested();
        if (!_loaded) return;
        MirrorBackdrop.Source = background;
        MirrorCover.Source = cover;
        _lightArtwork = palette.LightArtwork;
        _accent = _lightArtwork ? palette.LightBackground : palette.DarkBackground;
        _mirrorReady = true;
    }

    private static async Task<WriteableBitmap> CreateBitmapAsync(byte[] pixels, int size)
    {
        WriteableBitmap bitmap = new(size, size);
        using (var output = bitmap.PixelBuffer.AsStream()) await output.WriteAsync(pixels, 0, pixels.Length);
        bitmap.Invalidate();
        return bitmap;
    }

    private async void OnHighContrastChanged(AccessibilitySettings sender, object args)
    {
        await Dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Normal, () =>
        {
            if (_loaded) _ = LoadArtworkAsync();
        });
    }

    private void ApplyPalette()
    {
        bool highContrast = _accessibility.HighContrast;
        bool mirror = UseMirror && _mirrorReady;
        Atmosphere.Visibility = highContrast || mirror ? Visibility.Collapsed : Visibility.Visible;
        MirrorAtmosphere.Visibility = mirror ? Visibility.Visible : Visibility.Collapsed;
        Root.RequestedTheme = mirror && _lightArtwork ? ElementTheme.Light : ElementTheme.Dark;
        Root.Background = highContrast
            ? new SolidColorBrush(new UISettings().GetColorValue(UIColorType.Background))
            : new SolidColorBrush(Color.FromArgb(255, 16, 16, 24));
        Brush foreground = highContrast
            ? new SolidColorBrush(new UISettings().GetColorValue(UIColorType.Foreground))
            : new SolidColorBrush(_accent);
        if (mirror)
        {
            // Adapt text only; preserve the mirrored artwork's brightness in the lyrics pane.
            foreground = new SolidColorBrush(_lightArtwork ? Color.FromArgb(255, 24, 24, 28) : Colors.White);
            Brush inactive = new SolidColorBrush(_lightArtwork ? Color.FromArgb(255, 42, 42, 46) : Color.FromArgb(255, 224, 224, 228));
            SongTitle.Foreground = foreground;
            Artist.Foreground = inactive;
            Lyrics.SetAccent(foreground, false, inactive);
        }
        else
        {
            SongTitle.Foreground = foreground;
            Artist.Foreground = foreground;
            Lyrics.SetAccent(foreground, highContrast);
        }
        TintStart.Color = Color.FromArgb(65, (byte)(_accent.R / 3), (byte)(_accent.G / 3), (byte)(_accent.B / 3));
        TintEnd.Color = Color.FromArgb(208, (byte)(_accent.R / 14), (byte)(_accent.G / 14), (byte)(_accent.B / 14));
        PaletteChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateLayoutForStyle();
    }

    private void UpdateLayoutForStyle()
    {
        double width = ActualWidth, height = ActualHeight;
        var layout = MusicPresentationLayout.Calculate(width, height);
        bool narrow = UseMirror ? layout.Compact : width < 720;
        bool mirror = UseMirror && _mirrorReady;
        double availableHeight = Math.Max(160, height - 212);
        double coverSize = narrow ? Math.Clamp(availableHeight * 0.24, 80, 150)
            : Math.Clamp(Math.Min((width - 160) * 0.40, availableHeight - 140), 100, 380);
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
        Details.MaxWidth = narrow ? Math.Max(120, width - 40) : coverSize + 48;
        SongTitle.FontSize = narrow ? 21 : 30;
        SongTitle.Margin = new Thickness(0, narrow ? 10 : 22, 0, 0);
        Artist.FontSize = narrow ? 15 : 21;
        Artist.Margin = new Thickness(0, 10, 0, 0);
        if (!mirror || narrow) Lyrics.SetPresentationScale(1);
        Grid.SetRow(Details, 0);
        SongTitle.MaxLines = Artist.MaxLines = mirror && !narrow ? 1 : 2;
        SongTitle.Visibility = Artist.Visibility = mirror ? Visibility.Collapsed : Visibility.Visible;
        Cover.Visibility = mirror && !narrow ? Visibility.Collapsed : Visibility.Visible;
        ContentLayout.MaxWidth = mirror ? double.PositiveInfinity : 1440;
        Grid.SetColumn(Details, 0);
        Details.VerticalAlignment = VerticalAlignment.Center;
        if (mirror && !narrow)
        {
            // The title bar already identifies the track; let lyrics use the entire right pane.
            double scale = layout.Scale;
            ContentLayout.Margin = new Thickness(layout.Side, layout.Top, layout.Side, layout.Bottom);
            CoverColumn.Width = WordsColumn.Width = new GridLength(1, GridUnitType.Star);
            CoverRow.Height = GridLength.Auto;
            WordsRow.Height = new GridLength(1, GridUnitType.Star);
            Grid.SetColumn(Details, 1);
            Grid.SetRow(Lyrics, 1);
            Details.Margin = new Thickness(0);
            Lyrics.Margin = new Thickness(20 * scale, 0, 0, 0);
            Lyrics.SetPresentationScale(scale);
        }
        double tileWidth = Math.Max(1, width * 0.52);
        double tileHeight = narrow ? tileWidth : Math.Max(tileWidth, height / 2);
        MirrorBackdrop.Width = tileWidth * 2;
        MirrorBackdrop.Height = Math.Max(height, tileHeight * 2);
        MirrorCover.Width = MirrorCover.Height = layout.CoverSize;
        Canvas.SetLeft(MirrorCover, layout.CoverLeft);
        Canvas.SetTop(MirrorCover, layout.CoverTop);
        MirrorCover.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
        MirrorCanvas.Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, Math.Max(0, width), Math.Max(0, height)) };
    }
}