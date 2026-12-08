using Avalonia.Controls;
using Avalonia.Input;
using Control_app_v1.Protocol;

namespace Control_app_v1.Views;

/// <summary>A button that reports the full duration of a left mouse press.</summary>
public sealed class MotorHoldButton : Button
{
    private bool _motorIsPressed;

    // Reuse the Fluent Button template and visual states for this behavior-only subclass.
    protected override Type StyleKeyOverride => typeof(Button);

    public MotorAxis Axis { get; set; }
    public MotorDirection Direction { get; set; }

    public event EventHandler? MotorPressed;
    public event EventHandler? MotorReleased;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        if (IsEnabled && !_motorIsPressed && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _motorIsPressed = true;
            MotorPressed?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        ReleaseMotor();
        base.OnPointerReleased(e);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        ReleaseMotor();
        base.OnPointerCaptureLost(e);
    }

    private void ReleaseMotor()
    {
        if (!_motorIsPressed)
            return;

        _motorIsPressed = false;
        MotorReleased?.Invoke(this, EventArgs.Empty);
    }
}
