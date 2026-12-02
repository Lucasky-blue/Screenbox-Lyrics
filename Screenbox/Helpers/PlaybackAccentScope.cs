using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Media;

namespace Screenbox.Helpers;

/// <summary>Local, reversible playback accent overrides; never changes application/system resources.</summary>
internal sealed class PlaybackAccentScope(FrameworkElement target)
{
    private readonly ResourceDictionary _resources = new();
    private readonly SolidColorBrush _normal = new();
    private readonly SolidColorBrush _hover = new();
    private readonly SolidColorBrush _pressed = new();
    private bool _active;

    /// <summary>Reuse three brushes on track changes; refresh theme lookups only when entering/leaving the scope.</summary>
    internal void SetColor(Color? color)
    {
        if (color is Color value)
        {
            _normal.Color = value;
            _hover.Color = Color.FromArgb(230, value.R, value.G, value.B);
            _pressed.Color = Color.FromArgb(204, value.R, value.G, value.B);
        }
        bool active = color.HasValue;
        if (_active == active) return;
        _active = active;
        if (active)
        {
            _resources["ProgressBarForeground"] = _normal;
            _resources["SliderThumbBackground"] = _normal;
            _resources["SliderThumbBackgroundPointerOver"] = _hover;
            _resources["SliderThumbBackgroundPressed"] = _pressed;
            _resources["SliderTrackValueFill"] = _normal;
            _resources["SliderTrackValueFillPointerOver"] = _hover;
            _resources["SliderTrackValueFillPressed"] = _pressed;
            _resources["SystemControlFocusVisualPrimaryBrush"] = _normal;
            target.Resources.MergedDictionaries.Add(_resources);
        }
        else
        {
            target.Resources.MergedDictionaries.Remove(_resources);
        }
        // ThemeResource consumers may already be realized. Invalidate their lookup without
        // rebuilding controls, changing playback state, or losing slider pointer handlers.
        ElementTheme requested = target.RequestedTheme;
        target.RequestedTheme = target.ActualTheme == ElementTheme.Dark ? ElementTheme.Light : ElementTheme.Dark;
        target.RequestedTheme = requested;
    }
}