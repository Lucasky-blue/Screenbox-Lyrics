using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.WinUI;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Helpers;
using Screenbox.Core.ViewModels;
using Windows.UI.Text;
using Windows.UI.ViewManagement;
using Windows.UI.Core;
using Windows.UI.Xaml.Hosting;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;

namespace Screenbox.Controls;

/// <summary>Virtualized lyric view; only scrolling and visual formatting live in the view.</summary>
public sealed partial class LyricsControl : UserControl
{
    internal LyricsViewModel ViewModel { get; } = Ioc.Default.GetRequiredService<LyricsViewModel>();
    private readonly PlayerSettingsContext _playerSettings = Ioc.Default.GetRequiredService<PlayerSettingsContext>();
    private Brush _accent = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 209, 197, 233));
    private Brush _inactiveBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 202, 202, 209));
    private bool _opaqueInactive;
    private double _presentationScale = 1;
    private readonly ConditionalWeakTable<TextBlock, LineVisualState> _lineVisuals = new();
    private bool _highContrast;
    private readonly UISettings _uiSettings = new();
    private readonly DispatcherTimer _resumeTimer = new() { Interval = TimeSpan.FromSeconds(4) };
    private ScrollViewer? _scrollViewer;
    private bool _loaded;
    private bool _manualScroll;
    private bool _animating;
    private int _scrollRequest;
    private int _corrections;
    private double _fromOffset;
    private double _toOffset;
    private readonly Stopwatch _motionClock = new();

    private sealed class LineVisualState
    {
        public float TargetOpacity { get; set; } = float.NaN;
    }

    /// <summary>Changes the realized lyric colors without rebuilding the virtualized collection.</summary>
    public void SetAccent(Brush brush, bool highContrast, Brush? inactive = null)
    {
        _accent = brush;
        _highContrast = highContrast;
        _inactiveBrush = inactive ?? new SolidColorBrush(Windows.UI.Color.FromArgb(255, 202, 202, 209));
        _opaqueInactive = inactive is not null;
        UpdateLineColors();
        if (_highContrast && _animating) ScrollToCurrent();
    }

    private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (!args.InRecycleQueue)
            args.RegisterUpdateCallback((_, updated) => ApplyLineColor(updated.ItemContainer, false));
    }

    /// <summary>Scales realized and subsequently recycled lines without rebuilding the lyrics collection.</summary>
    public void SetPresentationScale(double scale)
    {
        scale = Math.Clamp(scale, 0.55, 1.35);
        if (Math.Abs(_presentationScale - scale) < 0.001) return;
        _presentationScale = scale;
        StatusText.FontSize = 14 * scale;
        StatusText.Margin = new Thickness(24 * scale);
        UpdateLineColors();
        UpdateSpacing();
    }

    [DynamicWindowsRuntimeCast(typeof(Grid))]
    private void ApplyLineColor(Windows.UI.Xaml.Controls.Primitives.SelectorItem container, bool animate = true)
    {
        if (container.Content is not LyricLineViewModel line) return;
        var text = container.FindDescendant<TextBlock>();
        if (text is null) return;
        text.FontSize = 26 * _presentationScale;
        text.Margin = new Thickness(8 * _presentationScale, 0, 8 * _presentationScale, 0);
        if (text.Parent is Grid row)
        {
            row.MinHeight = 64 * _presentationScale;
            row.Padding = new Thickness(0, 16 * _presentationScale, 0, 16 * _presentationScale);
        }
        text.TextAlignment = _playerSettings.LyricsAlignment switch
        {
            LyricsAlignmentOption.Left => TextAlignment.Left,
            LyricsAlignmentOption.Right => TextAlignment.Right,
            _ => TextAlignment.Center
        };
        text.Foreground = line.IsCurrent || _highContrast ? _accent : _inactiveBrush;
        var visual = ElementCompositionPreview.GetElementVisual(text);
        float opacity = line.IsCurrent || _highContrast || _opaqueInactive ? 1f : 0.62f;
        var state = _lineVisuals.GetValue(text, static _ => new LineVisualState());
        bool canAnimate = animate && _loaded && _uiSettings.AnimationsEnabled && !_highContrast;
        // Most realized rows do not change at a timestamp boundary. Leave their
        // visuals alone; recycled containers still receive an immediate reset.
        if (canAnimate && state.TargetOpacity == opacity) return;
        state.TargetOpacity = opacity;
        visual.StopAnimation("Opacity");
        if (canAnimate)
        {
            using var animation = visual.Compositor.CreateScalarKeyFrameAnimation();
            animation.InsertKeyFrame(1, opacity);
            animation.Duration = TimeSpan.FromMilliseconds(320);
            visual.StartAnimation("Opacity", animation);
        }
        else visual.Opacity = opacity;
    }

    private void UpdateLineColors()
    {
        foreach (var item in LyricsList.FindDescendants().OfType<ListViewItem>()) ApplyLineColor(item);
    }

    public LyricsControl()
    {
        InitializeComponent();
        _resumeTimer.Tick += (_, _) =>
        {
            _resumeTimer.Stop();
            _manualScroll = false;
            ScrollToCurrent();
        };
        LyricsList.AddHandler(PointerWheelChangedEvent, new PointerEventHandler(OnManualPointer), true);
        LyricsList.AddHandler(PointerPressedEvent, new PointerEventHandler(OnManualPointer), true);
        LyricsList.AddHandler(KeyDownEvent, new KeyEventHandler(OnManualKey), true);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_loaded) return;
        _loaded = true;
        _scrollViewer = LyricsList.FindDescendant<ScrollViewer>();
        if (_scrollViewer is not null)
        {
            _scrollViewer.DirectManipulationStarted -= OnManipulationStarted;
            _scrollViewer.DirectManipulationStarted += OnManipulationStarted;
            _scrollViewer.DirectManipulationCompleted -= OnManipulationCompleted;
            _scrollViewer.DirectManipulationCompleted += OnManipulationCompleted;
        }
        UpdateSpacing();
        _playerSettings.PropertyChanged -= OnSettingsPropertyChanged;
        _playerSettings.PropertyChanged += OnSettingsPropertyChanged;
        UpdateLineColors();
        ViewModel.PropertyChanged -= OnPropertyChanged;
        ViewModel.PropertyChanged += OnPropertyChanged;
        await ViewModel.StartAsync();
        ScrollToCurrent();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _loaded = false;
        _scrollRequest++;
        StopMotion();
        _resumeTimer.Stop();
        _manualScroll = false;
        foreach (var item in LyricsList.FindDescendants().OfType<ListViewItem>()) ApplyLineColor(item, false);
        _lineVisuals.Clear();
        if (_scrollViewer is not null)
        {
            _scrollViewer.DirectManipulationStarted -= OnManipulationStarted;
            _scrollViewer.DirectManipulationCompleted -= OnManipulationCompleted;
        }
        _scrollViewer = null;
        _playerSettings.PropertyChanged -= OnSettingsPropertyChanged;
        ViewModel.PropertyChanged -= OnPropertyChanged;
        ViewModel.Stop();
    }

    private void OnSettingsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PlayerSettingsContext.LyricsAlignment)) UpdateLineColors();
    }

    private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LyricsViewModel.Lines))
        {
            _scrollRequest++;
            StopMotion();
            _manualScroll = false;
            _resumeTimer.Stop();
            ScrollToCurrent();
        }
        if (e.PropertyName == nameof(LyricsViewModel.CurrentLine))
        {
            ScrollToCurrent();
            UpdateLineColors();
        }
    }

    [DynamicWindowsRuntimeCast(typeof(ListViewItem))]
    private async void ScrollToCurrent(int corrections = 0)
    {
        int request = ++_scrollRequest;
        if (!_loaded || _manualScroll || ViewModel.Lines.Count == 0) return;
        var line = ViewModel.CurrentLine ?? ViewModel.Lines[0];
        // Let binding, wrapping and virtualization settle before measuring the target.
        await Dispatcher.RunAsync(CoreDispatcherPriority.Low, () => { });
        if (!_loaded || _manualScroll || request != _scrollRequest) return;
        _scrollViewer ??= LyricsList.FindDescendant<ScrollViewer>();
        if (_scrollViewer is null || _scrollViewer.ViewportHeight <= 0) return;
        StopMotion();
        if (LyricsList.ContainerFromItem(line) is not ListViewItem)
        {
            // Large seeks may target unrealized items. Realize once, then center exactly;
            // do not allocate thousands of lyric controls just to animate a long jump.
            LyricsList.ScrollIntoView(line, ScrollIntoViewAlignment.Leading);
            await Dispatcher.RunAsync(CoreDispatcherPriority.Low, () => { });
        }
        if (!_loaded || _manualScroll || request != _scrollRequest || _scrollViewer is null) return;
        LyricsList.UpdateLayout();
        if (LyricsList.ContainerFromItem(line) is not ListViewItem item) return;
        double top = item.TransformToVisual(_scrollViewer).TransformPoint(new Windows.Foundation.Point()).Y
            + _scrollViewer.VerticalOffset;
        _fromOffset = _scrollViewer.VerticalOffset;
        _corrections = corrections;
        _toOffset = LyricsMotion.TargetOffset(top, item.ActualHeight, _scrollViewer.ViewportHeight, _scrollViewer.ScrollableHeight);
        if (!_uiSettings.AnimationsEnabled || _highContrast || Math.Abs(_toOffset - _fromOffset) < 1)
        {
            _scrollViewer.ChangeView(null, _toOffset, null, true);
            return;
        }
        _motionClock.Restart();
        _animating = true;
        CompositionTarget.Rendering += OnMotionFrame;
    }

    [DynamicWindowsRuntimeCast(typeof(FrameworkElement))]
    private void OnMotionFrame(object? sender, object e)
    {
        if (!_loaded || _manualScroll || _scrollViewer is null) { StopMotion(); return; }
        double progress = _motionClock.Elapsed.TotalMilliseconds / 560;
        if (!_uiSettings.AnimationsEnabled || _highContrast) progress = 1;
        double offset = _fromOffset + (_toOffset - _fromOffset) * LyricsMotion.Ease(progress);
        _scrollViewer.ChangeView(null, offset, null, true);
        if (progress >= 1)
        {
            StopMotion();
            // Variable-height virtualized rows can refine the extent while scrolling.
            // Re-measure once settled rather than leaving a long seek off-center.
            var line = ViewModel.CurrentLine ?? ViewModel.Lines.FirstOrDefault();
            if (line is not null && LyricsList.ContainerFromItem(line) is FrameworkElement item)
            {
                double delta = item.TransformToVisual(_scrollViewer).TransformPoint(new Windows.Foundation.Point()).Y
                    - Math.Max(0, (_scrollViewer.ViewportHeight - item.ActualHeight) / 2);
                double corrected = Math.Clamp(_scrollViewer.VerticalOffset + delta, 0, _scrollViewer.ScrollableHeight);
                if (_corrections < 2 && Math.Abs(corrected - _scrollViewer.VerticalOffset) > 2)
                    ScrollToCurrent(_corrections + 1);
            }
        }
    }

    private void StopMotion()
    {
        if (_animating) CompositionTarget.Rendering -= OnMotionFrame;
        _animating = false;
        _motionClock.Stop();
    }

    private void PauseFollowing()
    {
        if (!_loaded) return;
        _manualScroll = true;
        _scrollRequest++;
        StopMotion();
        _resumeTimer.Stop();
        _resumeTimer.Start();
    }

    private void OnManualPointer(object sender, PointerRoutedEventArgs e) => PauseFollowing();

    private void OnManualKey(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key is Windows.System.VirtualKey.Up or Windows.System.VirtualKey.Down or
            Windows.System.VirtualKey.PageUp or Windows.System.VirtualKey.PageDown or
            Windows.System.VirtualKey.Home or Windows.System.VirtualKey.End) PauseFollowing();
    }

    private void OnManipulationStarted(object? sender, object e)
    {
        PauseFollowing();
        _resumeTimer.Stop();
    }

    private void OnManipulationCompleted(object? sender, object e)
    {
        if (_loaded && _manualScroll) _resumeTimer.Start();
    }

    private void UpdateSpacing()
    {
        double space = Math.Max(0, LyricsList.ActualHeight / 2 - 32 * _presentationScale);
        LeadingSpace.Height = space;
        TrailingSpace.Height = space;
    }

    private void OnLyricsSizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateSpacing();
        ScrollToCurrent();
    }

    /// <summary>Uses weight as well as color to identify the active line in high contrast.</summary>
    public static FontWeight GetLineWeight(bool isCurrent) => isCurrent ? FontWeights.Bold : FontWeights.Normal;

    private Visibility IsEmpty(bool hasLyrics) => hasLyrics ? Visibility.Collapsed : Visibility.Visible;

    private string GetStatus(bool isLoading, bool hasError) => isLoading
        ? Strings.Resources.LyricsLoading
        : hasError ? Strings.Resources.LyricsError : Strings.Resources.LyricsNotFound;
}