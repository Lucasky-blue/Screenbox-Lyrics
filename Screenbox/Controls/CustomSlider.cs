using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Input;

namespace Screenbox.Controls;

internal sealed partial class CustomSlider : Slider
{
    private Thumb? _horizontalThumb;
    private Thumb? _verticalThumb;
    private bool _revealThumbOnInteraction;
    private bool _pointerOver;
    private bool _pointerPressed;

    internal bool RevealThumbOnInteraction
    {
        get => _revealThumbOnInteraction;
        set
        {
            _revealThumbOnInteraction = value;
            UpdateThumbVisibility();
        }
    }

    public CustomSlider()
    {
        // Slider/Thumb handle these events themselves; observe without intercepting seeking.
        AddHandler(PointerPressedEvent, (PointerEventHandler)OnPointerInteractionStarted, true);
        AddHandler(PointerReleasedEvent, (PointerEventHandler)OnPointerInteractionEnded, true);
        AddHandler(PointerCanceledEvent, (PointerEventHandler)OnPointerInteractionEnded, true);
        AddHandler(PointerCaptureLostEvent, (PointerEventHandler)OnPointerInteractionEnded, true);
        RegisterPropertyChangedCallback(IsEnabledProperty, (_, _) => UpdateThumbVisibility());
        Unloaded += (_, _) =>
        {
            _pointerOver = _pointerPressed = false;
            UpdateThumbVisibility();
        };
    }

    [DynamicWindowsRuntimeCast(typeof(Thumb))]
    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _horizontalThumb = GetTemplateChild("HorizontalThumb") as Thumb;
        _verticalThumb = GetTemplateChild("VerticalThumb") as Thumb;
        UpdateThumbVisibility();
    }

    protected override void OnPointerEntered(PointerRoutedEventArgs e)
    {
        base.OnPointerEntered(e);
        _pointerOver = true;
        UpdateThumbVisibility();
    }

    protected override void OnPointerExited(PointerRoutedEventArgs e)
    {
        base.OnPointerExited(e);
        _pointerOver = false;
        UpdateThumbVisibility();
    }

    protected override void OnGotFocus(RoutedEventArgs e)
    {
        base.OnGotFocus(e);
        UpdateThumbVisibility();
    }

    protected override void OnLostFocus(RoutedEventArgs e)
    {
        base.OnLostFocus(e);
        UpdateThumbVisibility();
    }

    private void OnPointerInteractionStarted(object sender, PointerRoutedEventArgs e)
    {
        _pointerPressed = true;
        UpdateThumbVisibility();
    }

    private void OnPointerInteractionEnded(object sender, PointerRoutedEventArgs e)
    {
        _pointerPressed = false;
        var point = e.GetCurrentPoint(this).Position;
        _pointerOver = point.X >= 0 && point.X <= ActualWidth && point.Y >= 0 && point.Y <= ActualHeight;
        UpdateThumbVisibility();
    }

    /// <summary>Opacity preserves the original hit target, tooltip and accessible range control.</summary>
    private void UpdateThumbVisibility()
    {
        double opacity = !_revealThumbOnInteraction || IsEnabled &&
            (_pointerOver || _pointerPressed || FocusState == FocusState.Keyboard) ? 1 : 0;
        if (_horizontalThumb is not null) _horizontalThumb.Opacity = opacity;
        if (_verticalThumb is not null) _verticalThumb.Opacity = opacity;
    }

    public static readonly DependencyProperty IsKeyDownEnabledProperty = DependencyProperty.Register(
        nameof(IsKeyDownEnabled), typeof(bool), typeof(CustomSlider), new PropertyMetadata(true));

    public bool IsKeyDownEnabled
    {
        get => (bool)GetValue(IsKeyDownEnabledProperty);
        set => SetValue(IsKeyDownEnabledProperty, value);
    }

    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        if (!IsKeyDownEnabled && !IsFocusEngaged) return;
        base.OnKeyDown(e);
    }
}
