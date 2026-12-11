using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using System.Windows.Input;

namespace Control_app_v1.Views;

public sealed class HoldAdjustButton : Button
{
    public static readonly StyledProperty<object?> RepeatCommandParameterProperty =
        AvaloniaProperty.Register<HoldAdjustButton, object?>(nameof(RepeatCommandParameter));

    public static readonly StyledProperty<int> RepeatDelayProperty =
        AvaloniaProperty.Register<HoldAdjustButton, int>(nameof(RepeatDelay), 500);

    public static readonly StyledProperty<int> RepeatIntervalProperty =
        AvaloniaProperty.Register<HoldAdjustButton, int>(nameof(RepeatInterval), 120);

    public static readonly StyledProperty<ICommand?> ReleaseCommandProperty =
        AvaloniaProperty.Register<HoldAdjustButton, ICommand?>(nameof(ReleaseCommand));

    private readonly DispatcherTimer _repeatTimer = new();
    private bool _pointerPressed;
    private bool _repeating;
    private bool _suppressClick;

    protected override Type StyleKeyOverride => typeof(Button);

    public HoldAdjustButton()
    {
        _repeatTimer.Tick += OnRepeatTimerTick;
    }

    public object? RepeatCommandParameter
    {
        get => GetValue(RepeatCommandParameterProperty);
        set => SetValue(RepeatCommandParameterProperty, value);
    }

    public int RepeatDelay
    {
        get => GetValue(RepeatDelayProperty);
        set => SetValue(RepeatDelayProperty, value);
    }

    public int RepeatInterval
    {
        get => GetValue(RepeatIntervalProperty);
        set => SetValue(RepeatIntervalProperty, value);
    }

    public ICommand? ReleaseCommand
    {
        get => GetValue(ReleaseCommandProperty);
        set => SetValue(ReleaseCommandProperty, value);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!IsEnabled || _pointerPressed || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        _pointerPressed = true;
        _repeating = false;
        ExecuteCommand(CommandParameter);
        _repeatTimer.Interval = TimeSpan.FromMilliseconds(RepeatDelay);
        _repeatTimer.Start();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        var wasPressed = _pointerPressed;
        if (wasPressed)
        {
            _suppressClick = true;
            FinishPress();
        }

        base.OnPointerReleased(e);
        _suppressClick = false;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        if (_pointerPressed)
            FinishPress();
        base.OnPointerCaptureLost(e);
    }

    protected override void OnClick()
    {
        if (_pointerPressed || _suppressClick)
            return;

        base.OnClick();
        ExecuteReleaseCommand();
    }

    private void OnRepeatTimerTick(object? sender, EventArgs e)
    {
        if (!_pointerPressed)
        {
            StopRepeating();
            return;
        }

        if (!_repeating)
        {
            _repeating = true;
            _repeatTimer.Interval = TimeSpan.FromMilliseconds(RepeatInterval);
        }

        ExecuteCommand(RepeatCommandParameter);
    }

    private void ExecuteCommand(object? parameter)
    {
        if (Command?.CanExecute(parameter) == true)
            Command.Execute(parameter);
    }

    private void StopRepeating()
    {
        _pointerPressed = false;
        _repeating = false;
        _repeatTimer.Stop();
    }

    private void FinishPress()
    {
        if (!_pointerPressed)
            return;

        StopRepeating();
        ExecuteReleaseCommand();
    }

    private void ExecuteReleaseCommand()
    {
        if (ReleaseCommand?.CanExecute(null) == true)
            ReleaseCommand.Execute(null);
    }
}
