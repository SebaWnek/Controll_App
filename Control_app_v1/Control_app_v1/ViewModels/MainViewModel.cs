using System.Buffers.Binary;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Control_app_v1.Models;
using Control_app_v1.Protocol;
using Control_app_v1.Services;

namespace Control_app_v1.ViewModels;

public partial class MainViewModel : ViewModelBase, IAsyncDisposable
{
    public const int DummyLogCount = 100;

    private readonly UdpCommunicationService _udp = new();
    private readonly BlackBoxSerialCommunicationService _blackBox = new();

    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(ConnectCommand))]
    private string ip = "192.168.1.1";
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(ConnectCommand))]
    private string port = "8000";
    [ObservableProperty]
    private int speed = 10;
    [ObservableProperty] private bool greenLedOn;
    [ObservableProperty] private bool redLedOn;
    [ObservableProperty] private bool yellowLedOn;
    [ObservableProperty] private bool updateRealTime;
    [ObservableProperty] private string? ipError;
    [ObservableProperty] private string? portError;
    [ObservableProperty] private string? speedError;
    [ObservableProperty] private string? setpointError;
    [ObservableProperty] private string position1 = "0";
    [ObservableProperty] private string position2 = "0";
    [ObservableProperty] private string position3 = "0";
    [ObservableProperty] private string position4 = "0";
    [ObservableProperty] private string position5 = "0";
    [ObservableProperty] private string currentX = "0";
    [ObservableProperty] private string currentY = "0";
    [ObservableProperty] private string currentZ = "0";
    [ObservableProperty] private string currentAlpha = "0";
    [ObservableProperty] private string currentBeta = "0";
    [ObservableProperty] private string targetX = "0";
    [ObservableProperty] private string targetY = "0";
    [ObservableProperty] private string targetZ = "0";
    [ObservableProperty] private string targetAlpha = "0";
    [ObservableProperty] private string targetBeta = "0";
    [ObservableProperty] private string setX = "0";
    [ObservableProperty] private string setY = "0";
    [ObservableProperty] private string setZ = "0";
    [ObservableProperty] private string setAlpha = "0";
    [ObservableProperty] private string setBeta = "0";
    [ObservableProperty] private KinematicsPrecision selectedPrecision = KinematicsPrecision.Coarse;
    [ObservableProperty] private string? kinematicsError;
    [ObservableProperty] private double[] armAngles = ArmConfiguration.DefaultAnglesDegrees.ToArray();
    [ObservableProperty] private string setpoint1 = "0";
    [ObservableProperty] private string setpoint2 = "0";
    [ObservableProperty] private string setpoint3 = "0";
    [ObservableProperty] private string setpoint4 = "0";
    [ObservableProperty] private string setpoint5 = "0";
    [ObservableProperty] private string pidKp1 = "0";
    [ObservableProperty] private string pidKi1 = "0";
    [ObservableProperty] private string pidKd1 = "0";
    [ObservableProperty] private string pidKp2 = "0";
    [ObservableProperty] private string pidKi2 = "0";
    [ObservableProperty] private string pidKd2 = "0";
    [ObservableProperty] private string pidKp3 = "0";
    [ObservableProperty] private string pidKi3 = "0";
    [ObservableProperty] private string pidKd3 = "0";
    [ObservableProperty] private string pidKp4 = "0";
    [ObservableProperty] private string pidKi4 = "0";
    [ObservableProperty] private string pidKd4 = "0";
    [ObservableProperty] private string? pidParametersError;
    [ObservableProperty] private string blackBoxPort = "COM5";
    [ObservableProperty] private string lastLogsCount = "10";
    [ObservableProperty] private string? blackBoxPortError;
    [ObservableProperty] private string? lastLogsCountError;
    [ObservableProperty] private bool blackBoxConnected;

    private string[] Setpoints => [Setpoint1, Setpoint2, Setpoint3, Setpoint4, Setpoint5];

    public ObservableCollection<string> LogLines { get; } = [];
    public ObservableCollection<string> DeviceMessages { get; } = [];
    public ObservableCollection<BlackBoxLogRow> BlackBoxLogs { get; } = [];
    public event EventHandler<string>? ErrorPopupRequested;

    public MainViewModel()
    {
        _udp.MessageLogged += OnMessageLogged;
        _udp.DatagramReceived += OnDatagramReceived;
        _blackBox.MessageLogged += OnMessageLogged;
        _blackBox.LogEntryReceived += OnBlackBoxLogEntryReceived;
        AppendLog(_udp.StartupWarning ?? $"Listening for UDP replies on local port {UdpCommunicationService.ListenPort}.");
    }

    partial void OnBlackBoxPortChanged(string value) => BlackBoxPortError = null;
    partial void OnLastLogsCountChanged(string value) =>
        LastLogsCountError = IsValidLogCount(value) ? null : "Enter a whole number greater than 0.";

    partial void OnIpChanged(string value)
    {
        IpError = IsValidIpv4(value) ? null : "Enter a valid IPv4 address (four numbers from 0 to 255).";
        ConnectCommand.NotifyCanExecuteChanged();
    }
    partial void OnSelectedPrecisionChanged(KinematicsPrecision value)
    {
        OnPropertyChanged(nameof(IsCoarsePrecision));
        OnPropertyChanged(nameof(IsMediumPrecision));
        OnPropertyChanged(nameof(IsFinePrecision));
    }

    public bool IsCoarsePrecision
    {
        get => SelectedPrecision == KinematicsPrecision.Coarse;
        set { if (value) SelectedPrecision = KinematicsPrecision.Coarse; }
    }

    public bool IsMediumPrecision
    {
        get => SelectedPrecision == KinematicsPrecision.Medium;
        set { if (value) SelectedPrecision = KinematicsPrecision.Medium; }
    }

    public bool IsFinePrecision
    {
        get => SelectedPrecision == KinematicsPrecision.Fine;
        set { if (value) SelectedPrecision = KinematicsPrecision.Fine; }
    }

    partial void OnPortChanged(string value)
    {
        PortError = IsValidPort(value) ? null : "Port must be an integer from 0 to 65535.";
        ConnectCommand.NotifyCanExecuteChanged();
    }
    partial void OnSpeedChanged(int value)
    {
        if (value is < 0 or > 100)
        {
            SpeedError = "Speed must be an integer from 0 to 100.";
            return;
        }

        SpeedError = null;
        _ = SendMaxSpeedAsync((byte)value);
    }
    partial void OnGreenLedOnChanged(bool value) => _ = SendLedToggleAsync(LedId.Green, value);
    partial void OnRedLedOnChanged(bool value) => _ = SendLedToggleAsync(LedId.Red, value);
    partial void OnYellowLedOnChanged(bool value) => _ = SendLedToggleAsync(LedId.Yellow, value);
    partial void OnSetpoint1Changed(string value) => OnSetpointChanged(0, value);
    partial void OnSetpoint2Changed(string value) => OnSetpointChanged(1, value);
    partial void OnSetpoint3Changed(string value) => OnSetpointChanged(2, value);
    partial void OnSetpoint4Changed(string value) => OnSetpointChanged(3, value);
    partial void OnSetpoint5Changed(string value) => OnSetpointChanged(4, value);

    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task ConnectAsync()
    {
        if (TryGetDestination(out var address, out var port))
            await SendAsync(UdpProtocol.CreateMessage(CommandCode.Handshake), address, port);
    }

    [RelayCommand]
    private async Task HandshakeBlackBoxAsync()
    {
        try
        {
            _blackBox.Open(BlackBoxPort);
            BlackBoxConnected = true;
            BlackBoxPortError = null;
            await SendBlackBoxCommandAsync(BlackBoxProtocol.CreateCommand(UartPcCommand.Handshake));
        }
        catch (Exception exception) when (IsBlackBoxConnectionException(exception))
        {
            BlackBoxConnected = _blackBox.IsOpen;
            BlackBoxPortError = exception.Message;
            AppendLog($"UART connection error: {exception.Message}");
        }
    }

    [RelayCommand]
    private async Task ReadAllBlackBoxLogsAsync()
    {
        if (!EnsureBlackBoxConnected())
            return;

        _blackBox.ClearPendingData();
        await SendBlackBoxCommandAsync(BlackBoxProtocol.CreateCommand(UartPcCommand.SendLogs));
    }

    [RelayCommand]
    private async Task ReadLastBlackBoxLogsAsync()
    {
        if (!EnsureBlackBoxConnected())
            return;
        if (!int.TryParse(LastLogsCount, NumberStyles.None, CultureInfo.InvariantCulture, out var count) || count <= 0)
        {
            LastLogsCountError = "Enter a whole number greater than 0.";
            return;
        }

        LastLogsCountError = null;
        _blackBox.ClearPendingData();
        await SendBlackBoxCommandAsync(BlackBoxProtocol.CreateSendLogsCountCommand(count));
    }

    public async Task ClearBlackBoxLogsAsync()
    {
        if (!EnsureBlackBoxConnected())
            return;

        if (await SendBlackBoxCommandAsync(BlackBoxProtocol.CreateCommand(UartPcCommand.ClearLogs)))
            BlackBoxLogs.Clear();
    }

    [RelayCommand]
    private async Task FillBlackBoxWithDummyDataAsync()
    {
        BlackBoxLogs.Clear();
        var timestamp = (uint)(DateTimeOffset.UtcNow - BlackBoxProtocol.Epoch).TotalSeconds;
        var entries = Enumerable.Range(0, DummyLogCount)
            .Select(index =>
            {
                var type = (BlackBoxLogType)(index % ((int)BlackBoxLogType.Cm4FlashSettingsSaveFailed + 1));
                var level = type switch
                {
                    BlackBoxLogType.Cm7QueueFlushFailed
                        or BlackBoxLogType.Cm4PidInvalidParameters
                        or BlackBoxLogType.Cm4PidSetpointError
                        or BlackBoxLogType.Cm4FlashSettingsSaveFailed => (byte)BlackBoxLogLevel.Error,
                    BlackBoxLogType.Cm4PidParametersSet => (byte)BlackBoxLogLevel.Debug,
                    _ => (byte)(index % 4)
                };
                return new BlackBoxLogEntry(
                    (uint)(1001 + index),
                    timestamp - (uint)(DummyLogCount - index - 1),
                    level,
                    (byte)type,
                    CreateDummyLogData(type, index));
            })
            .ToArray();

        foreach (var entry in entries)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50));
            AddBlackBoxLog(entry);
        }
    }

    [RelayCommand]
    private async Task StartMotorAsync(MotorCommand motor)
    {
        if (!TryGetDestination(out var address, out var port)) { AppendLog("Motor command not sent: enter a valid IPv4 address and port."); return; }
        if (Speed is < 0 or > 100) { AppendLog("Motor command not sent: speed must be from 0 to 100."); return; }
        var data = new MotorSetSpeedData(motor.Axis, motor.Direction, (byte)Speed);
        await SendAsync(UdpProtocol.CreateMessage(CommandCode.MotorSetSpeed, UdpProtocol.EncodeMotorSpeed(data)), address, port);
    }

    [RelayCommand]
    private async Task ReleaseMotorAsync(MotorCommand motor)
    {
        if (!TryGetDestination(out var address, out var port)) return;
        var data = new MotorSetSpeedData(motor.Axis, motor.Direction, 0);
        await SendAsync(UdpProtocol.CreateMessage(CommandCode.MotorSetSpeed, UdpProtocol.EncodeMotorSpeed(data)), address, port);
    }

    [RelayCommand]
    private async Task StartKinematicsAsync() => await SendCommandAsync(CommandCode.KinematicsStart);

    [RelayCommand]
    private async Task StopKinematicsAsync() => await SendCommandAsync(CommandCode.KinematicsStop);

    [RelayCommand]
    private async Task ClearKinematicsQueueAsync() => await SendCommandAsync(CommandCode.KinematicsClearQueue);

    [RelayCommand]
    private async Task AddKinematicsPositionAsync()
    {
        if (!TryReadKinematicsTarget(out var target))
            return;

        if (!TryGetDestination(out var address, out var port))
        {
            AppendLog("Kinematics position not sent: enter a valid IPv4 address and port.");
            return;
        }

        var payload = UdpProtocol.EncodeKinematicsTargetPosition(target);
        await SendAsync(UdpProtocol.CreateMessage(CommandCode.KinematicsSetTargetPosition, payload), address, port);
    }

    [RelayCommand]
    private void AdjustKinematicsPosition(string parameter)
    {
        var parts = parameter.Split(':');
        if (parts.Length != 2 || !TryParseFiniteFloat(parts[1], out var adjustment))
        {
            KinematicsError = "Invalid kinematics adjustment.";
            return;
        }

        var currentText = parts[0] switch
        {
            "X" => SetX,
            "Y" => SetY,
            "Z" => SetZ,
            "Alpha" => SetAlpha,
            "Beta" => SetBeta,
            _ => null
        };
        if (currentText is null)
        {
            KinematicsError = "Invalid kinematics coordinate.";
            return;
        }

        if (!TryParseFiniteFloat(currentText, out var currentValue))
        {
            KinematicsError = $"Set {parts[0]} must be a finite number before it can be adjusted.";
            return;
        }

        var updatedValue = (currentValue + adjustment).ToString("0.#####", CultureInfo.InvariantCulture);
        switch (parts[0])
        {
            case "X": SetX = updatedValue; break;
            case "Y": SetY = updatedValue; break;
            case "Z": SetZ = updatedValue; break;
            case "Alpha": SetAlpha = updatedValue; break;
            case "Beta": SetBeta = updatedValue; break;
        }

        KinematicsError = null;
    }

    [RelayCommand]
    private void SetSpeedPreset(string value)
    {
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var speed) || speed is not (25 or 50 or 75 or 100))
        {
            AppendLog($"Invalid speed preset: {value}");
            return;
        }

        Speed = speed;
    }

    [RelayCommand]
    private async Task StopAllAsync()
    {
        if (TryGetDestination(out var address, out var port))
            await SendAsync(UdpProtocol.CreateMessage(CommandCode.MotorStop, emergency: true), address, port);
    }

    [RelayCommand]
    private async Task EnablePidAsync() => await SendCommandAsync(CommandCode.PidEnable);

    [RelayCommand]
    private async Task DisablePidAsync() => await SendCommandAsync(CommandCode.PidDisable);

    [RelayCommand]
    private async Task ReadPidParametersAsync() => await SendCommandAsync(CommandCode.PidReadParameters);

    [RelayCommand]
    private async Task UpdatePidParametersAsync(string axisParameter)
    {
        if (!int.TryParse(axisParameter, NumberStyles.None, CultureInfo.InvariantCulture, out var axis) || axis is < 0 or > 3)
        {
            AppendLog($"Invalid PID axis: {axisParameter}");
            return;
        }

        if (!TryReadPidParameters(axis, out var kp, out var ki, out var kd)
            || !TryGetDestination(out var address, out var port))
            return;

        var payload = UdpProtocol.EncodePidParameters((byte)axis, kp, ki, kd);
        await SendAsync(UdpProtocol.CreateMessage(CommandCode.PidSetParameters, payload), address, port);
    }

    [RelayCommand]
    private async Task UpdateAllPidParametersAsync()
    {
        if (!TryReadAllPidParameters(out var kp, out var ki, out var kd)
            || !TryGetDestination(out var address, out var port))
            return;

        var payload = UdpProtocol.EncodeAllPidParameters(kp, ki, kd);
        await SendAsync(UdpProtocol.CreateMessage(CommandCode.PidSetParametersAll, payload), address, port);
    }

    [RelayCommand]
    private async Task SavePidParametersAsync() => await SendCommandAsync(CommandCode.PidSaveParameters);

    [RelayCommand]
    private void ReadSetpoints()
    {
        Setpoint1 = Position1; Setpoint2 = Position2; Setpoint3 = Position3;
        Setpoint4 = Position4; Setpoint5 = Position5;
    }

    [RelayCommand]
    private async Task UpdateSetpointsAsync()
    {
        if (!TryReadSetpoints(out var values)) return;
        if (!TryGetDestination(out var address, out var port)) { AppendLog("Setpoints not sent: enter a valid IPv4 address and port."); return; }
        await SendAsync(UdpProtocol.CreateMessage(CommandCode.PidSetSetpointAll, UdpProtocol.EncodeAllSetpoints(values)), address, port);
    }

    [RelayCommand]
    private async Task AdjustSetpointAsync(string parameter)
    {
        var parts = parameter.Split(':');
        if (parts.Length != 2 || !int.TryParse(parts[0], out var index) || index is < 0 or > 4 || !int.TryParse(parts[1], out var delta)) return;
        var values = Setpoints;
        if (!TryParseSetpoint(values[index], out var current)) { SetpointError = $"Axis {index + 1} setpoint must be from 0 to 4095."; return; }
        SetpointError = null;
        SetpointAt(index, Math.Clamp(current + delta, 0, 0xFFF).ToString(CultureInfo.InvariantCulture));
    }

    private async Task SendLedToggleAsync(LedId led, bool turnOn)
    {
        if (!TryGetDestination(out var address, out var port)) { AppendLog($"LED {led} update not sent: enter a valid IPv4 address and port."); return; }
        await SendAsync(UdpProtocol.CreateMessage(CommandCode.LedToggle, UdpProtocol.EncodeLedToggle(led, turnOn)), address, port);
    }

    private async Task SendMaxSpeedAsync(byte speed)
    {
        if (!TryGetDestination(out var address, out var port)) { AppendLog("Max speed not sent: enter a valid IPv4 address and port."); return; }
        var payload = UdpProtocol.EncodeMotorsMaxSpeed(speed);
        await SendAsync(UdpProtocol.CreateMessage(CommandCode.MotorsSetMaxSpeed, payload), address, port);
    }

    private async Task SendCommandAsync(CommandCode code)
    {
        if (!TryGetDestination(out var address, out var port)) { AppendLog($"{code} command not sent: enter a valid IPv4 address and port."); return; }
        await SendAsync(UdpProtocol.CreateMessage(code), address, port);
    }

    private void OnSetpointChanged(int index, string value)
    {
        if (!TryParseSetpoint(value, out var parsed))
        {
            SetpointError = $"Axis {index + 1} setpoint must be from 0 to 4095.";
            return;
        }
        SetpointError = null;
        if (UpdateRealTime)
            _ = SendSingleSetpointAsync(index, parsed);
    }

    private async Task SendSingleSetpointAsync(int index, ushort value)
    {
        if (!TryGetDestination(out var address, out var port)) { AppendLog("Setpoint not sent: enter a valid IPv4 address and port."); return; }
        var payload = UdpProtocol.EncodeSetpoint((byte)index, value);
        await SendAsync(UdpProtocol.CreateMessage(CommandCode.PidSetSetpoint, payload), address, port);
    }

    private bool TryReadPidParameters(int axis, out float kp, out float ki, out float kd)
    {
        kp = 0;
        ki = 0;
        kd = 0;
        var values = GetPidParameters(axis);
        if (!TryParsePidParameter(values.Kp, axis, "Kp", out kp)
            || !TryParsePidParameter(values.Ki, axis, "Ki", out ki)
            || !TryParsePidParameter(values.Kd, axis, "Kd", out kd))
            return false;

        PidParametersError = null;
        return true;
    }

    private bool TryReadAllPidParameters(out float[] kp, out float[] ki, out float[] kd)
    {
        kp = new float[4];
        ki = new float[4];
        kd = new float[4];
        for (var axis = 0; axis < 4; axis++)
        {
            if (!TryReadPidParameters(axis, out kp[axis], out ki[axis], out kd[axis]))
                return false;
        }
        return true;
    }

    private bool TryParsePidParameter(string value, int axis, string parameter, out float parsed)
    {
        if (TryParseFiniteFloat(value, out parsed))
            return true;

        PidParametersError = $"Axis {axis + 1} {parameter} must be a finite number.";
        return false;
    }

    private (string Kp, string Ki, string Kd) GetPidParameters(int axis) => axis switch
    {
        0 => (PidKp1, PidKi1, PidKd1),
        1 => (PidKp2, PidKi2, PidKd2),
        2 => (PidKp3, PidKi3, PidKd3),
        3 => (PidKp4, PidKi4, PidKd4),
        _ => throw new ArgumentOutOfRangeException(nameof(axis))
    };

    private void SetPidParameters(int axis, float kp, float ki, float kd)
    {
        var format = "R";
        switch (axis)
        {
            case 0: PidKp1 = kp.ToString(format, CultureInfo.InvariantCulture); PidKi1 = ki.ToString(format, CultureInfo.InvariantCulture); PidKd1 = kd.ToString(format, CultureInfo.InvariantCulture); break;
            case 1: PidKp2 = kp.ToString(format, CultureInfo.InvariantCulture); PidKi2 = ki.ToString(format, CultureInfo.InvariantCulture); PidKd2 = kd.ToString(format, CultureInfo.InvariantCulture); break;
            case 2: PidKp3 = kp.ToString(format, CultureInfo.InvariantCulture); PidKi3 = ki.ToString(format, CultureInfo.InvariantCulture); PidKd3 = kd.ToString(format, CultureInfo.InvariantCulture); break;
            case 3: PidKp4 = kp.ToString(format, CultureInfo.InvariantCulture); PidKi4 = ki.ToString(format, CultureInfo.InvariantCulture); PidKd4 = kd.ToString(format, CultureInfo.InvariantCulture); break;
            default: throw new ArgumentOutOfRangeException(nameof(axis));
        }
    }

    private bool TryReadSetpoints(out ushort[] values)
    {
        var textValues = Setpoints;
        values = new ushort[5];
        for (var index = 0; index < textValues.Length; index++)
        {
            if (!TryParseSetpoint(textValues[index], out values[index]))
            {
                SetpointError = $"Axis {index + 1} setpoint must be an integer from 0 to 4095.";
                return false;
            }
        }
        SetpointError = null;
        return true;
    }

    private static bool TryParseSetpoint(string value, out ushort parsed)
    {
        parsed = 0;
        return ushort.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out parsed) && parsed <= 0xFFF;
    }

    private bool TryReadKinematicsTarget(out KinematicsTargetPositionData target)
    {
        target = default;
        if (!TryParseFiniteFloat(SetX, out var x))
        {
            KinematicsError = "Set X must be a finite number.";
            return false;
        }
        if (!TryParseFiniteFloat(SetY, out var y))
        {
            KinematicsError = "Set Y must be a finite number.";
            return false;
        }
        if (!TryParseFiniteFloat(SetZ, out var z))
        {
            KinematicsError = "Set Z must be a finite number.";
            return false;
        }
        if (!TryParseFiniteFloat(SetAlpha, out var alpha))
        {
            KinematicsError = "Set alpha must be a finite number.";
            return false;
        }
        if (!TryParseFiniteFloat(SetBeta, out var beta))
        {
            KinematicsError = "Set beta must be a finite number.";
            return false;
        }

        KinematicsError = null;
        target = new KinematicsTargetPositionData(x, y, z, alpha, beta, SelectedPrecision);
        return true;
    }

    private static bool TryParseFiniteFloat(string value, out float parsed) =>
        float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed) && float.IsFinite(parsed);

    private void SetpointAt(int index, string value)
    {
        switch (index)
        {
            case 0: Setpoint1 = value; break; case 1: Setpoint2 = value; break; case 2: Setpoint3 = value; break;
            case 3: Setpoint4 = value; break; case 4: Setpoint5 = value; break;
        }
    }

    private void OnDatagramReceived(object? sender, byte[] bytes)
    {
        if (!UdpProtocol.TryParse(bytes, out var code, out _, out var payload)) return;
        switch (code)
        {
            case CommandCode.Telemetry:
                var telemetry = UdpProtocol.DecodeTelemetry(payload.Span);
                var angles = telemetry.AxisAngles.Select(UdpProtocol.DecodeAngleDegrees).ToArray();
                Dispatcher.UIThread.Post(() =>
                {
                    Position1 = telemetry.AxisAngles[0].ToString(CultureInfo.InvariantCulture); Position2 = telemetry.AxisAngles[1].ToString(CultureInfo.InvariantCulture);
                    Position3 = telemetry.AxisAngles[2].ToString(CultureInfo.InvariantCulture); Position4 = telemetry.AxisAngles[3].ToString(CultureInfo.InvariantCulture);
                    Position5 = telemetry.AxisAngles[4].ToString(CultureInfo.InvariantCulture);
                    CurrentX = FormatTelemetryValue(telemetry.CurrentPosition.X); CurrentY = FormatTelemetryValue(telemetry.CurrentPosition.Y);
                    CurrentZ = FormatTelemetryValue(telemetry.CurrentPosition.Z); CurrentAlpha = FormatTelemetryValue(telemetry.CurrentOrientation.Alpha);
                    CurrentBeta = FormatTelemetryValue(telemetry.CurrentOrientation.Beta);
                    TargetX = FormatTelemetryValue(telemetry.TargetPosition.X); TargetY = FormatTelemetryValue(telemetry.TargetPosition.Y);
                    TargetZ = FormatTelemetryValue(telemetry.TargetPosition.Z); TargetAlpha = FormatTelemetryValue(telemetry.TargetOrientation.Alpha);
                    TargetBeta = FormatTelemetryValue(telemetry.TargetOrientation.Beta);
                    ArmAngles = angles;
                });
                break;
            case CommandCode.PidReadParametersResponse:
                var pidParameters = UdpProtocol.DecodePidParameters(payload.Span);
                Dispatcher.UIThread.Post(() =>
                {
                    for (var axis = 0; axis < 4; axis++)
                        SetPidParameters(axis, pidParameters.Kp[axis], pidParameters.Ki[axis], pidParameters.Kd[axis]);
                    PidParametersError = null;
                });
                break;
            case CommandCode.InfoMessage:
                AddDeviceMessage(UdpProtocol.DecodeText(payload.Span));
                break;
            case CommandCode.ErrorMessage:
                var error = UdpProtocol.DecodeText(payload.Span);
                AddDeviceMessage($"ERROR: {error}");
                Dispatcher.UIThread.Post(() => ErrorPopupRequested?.Invoke(this, error));
                break;
        }
    }

    private void OnBlackBoxLogEntryReceived(object? sender, BlackBoxLogEntry entry) => AddBlackBoxLog(entry);

    private void AddBlackBoxLog(BlackBoxLogEntry entry)
    {
        var timestamp = BlackBoxProtocol.Epoch.AddSeconds(entry.Timestamp).ToLocalTime();
        var level = BlackBoxProtocol.GetLevelName(entry.LogLevel);
        var background = (BlackBoxLogLevel)entry.LogLevel switch
        {
            BlackBoxLogLevel.Warn => new SolidColorBrush(Color.Parse("#FFFFF0B3")),
            BlackBoxLogLevel.Error => new SolidColorBrush(Color.Parse("#FFFFC7C7")),
            _ => new SolidColorBrush(Color.Parse("#00000000"))
        };
        var row = new BlackBoxLogRow(
            timestamp.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            entry.SequenceNumber.ToString(CultureInfo.InvariantCulture),
            level,
            BlackBoxProtocol.GetDetails(entry),
            background);

        if (Dispatcher.UIThread.CheckAccess())
            BlackBoxLogs.Add(row);
        else
            Dispatcher.UIThread.Post(() => BlackBoxLogs.Add(row));
    }

    private bool EnsureBlackBoxConnected()
    {
        if (_blackBox.IsOpen)
            return true;

        AppendLog("UART command not sent: click Handshake to open the serial port first.");
        BlackBoxConnected = false;
        return false;
    }

    private async Task<bool> SendBlackBoxCommandAsync(byte[] message)
    {
        try
        {
            await _blackBox.SendAsync(message);
            return true;
        }
        catch (Exception exception) when (IsBlackBoxConnectionException(exception))
        {
            BlackBoxConnected = _blackBox.IsOpen;
            AppendLog($"UART send error: {exception.Message}");
            return false;
        }
    }

    private static bool IsBlackBoxConnectionException(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException
            or System.ComponentModel.Win32Exception;

    private static bool IsValidLogCount(string value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var count) && count > 0;

    private static byte[] CreateTextLogData(string text)
    {
        var data = new byte[BlackBoxProtocol.DataSize];
        Encoding.UTF8.GetBytes(text.AsSpan(), data);
        return data;
    }

    private static byte[] CreatePowerCutLogData(BlackBoxSourceType source, uint additionalInfo = 0)
    {
        var data = new byte[BlackBoxProtocol.DataSize];
        BinaryPrimitives.WriteUInt32LittleEndian(data, (uint)source);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(sizeof(uint)), additionalInfo);
        return data;
    }

    private static byte[] CreateDummyLogData(BlackBoxLogType type, int index)
    {
        var data = new byte[BlackBoxProtocol.DataSize];
        switch (type)
        {
            case BlackBoxLogType.Text:
                return CreateTextLogData($"Sample event {index + 1}");
            case BlackBoxLogType.PowerCut:
                return CreatePowerCutLogData((BlackBoxSourceType)(index % 7), (uint)(0x1000 + index));
            case BlackBoxLogType.IpAddressSetFailed:
            case BlackBoxLogType.UdpSocketBindFailed:
            case BlackBoxLogType.UdpSocketReceiveFailed:
            case BlackBoxLogType.UdpSocketCreateFailed:
            case BlackBoxLogType.SntpStartFailed:
            case BlackBoxLogType.SntpTimeUpdateFailed:
                BinaryPrimitives.WriteUInt32LittleEndian(data, (uint)(0x1000 + index));
                break;
            case BlackBoxLogType.IpAddressAcquired:
            case BlackBoxLogType.SntpServerResolved:
                data[0] = 192;
                data[1] = 168;
                data[2] = (byte)(1 + index / 254);
                data[3] = (byte)(10 + index % 200);
                break;
            case BlackBoxLogType.UdpServerStarted:
                BinaryPrimitives.WriteUInt16LittleEndian(data, (ushort)(5000 + index));
                break;
            case BlackBoxLogType.UdpPeerCaptured:
                data[0] = 10;
                data[1] = 0;
                data[2] = (byte)(index % 255);
                data[3] = (byte)(1 + index % 254);
                BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(4), (ushort)(40000 + index));
                break;
            case BlackBoxLogType.RtcSynchronized:
                data[0] = (byte)(index % 60);
                data[1] = (byte)(index % 60);
                data[2] = (byte)(index % 24);
                data[3] = (byte)(1 + index % 7);
                data[4] = (byte)(1 + index % 28);
                data[5] = (byte)(1 + index % 12);
                data[6] = 26;
                break;
            case BlackBoxLogType.G4I2cError:
                data[0] = (byte)(index % 5);
                data[1] = (byte)(1 + index % 5);
                data[2] = (byte)(index % 8);
                data[3] = (byte)(1 + index % 3);
                BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), (uint)(0x2000 + index));
                break;
            case BlackBoxLogType.G4EncoderMagnetStatus:
                data[0] = (byte)(1 + index % 5);
                data[1] = (byte)(index % 2 == 0 ? 0x10 : 0x08);
                break;
            case BlackBoxLogType.G4UnknownFdcanMessage:
                BinaryPrimitives.WriteUInt32LittleEndian(data, (uint)(0x300 + index));
                break;
            case BlackBoxLogType.G4InvalidMuxChannel:
                data[0] = (byte)(8 + index % 8);
                break;
            case BlackBoxLogType.Cm4PidInvalidParameters:
            case BlackBoxLogType.Cm4PidParametersSet:
                data[0] = (byte)(index % 4);
                BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4),
                    BitConverter.SingleToInt32Bits(1.25f + index));
                BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(8),
                    BitConverter.SingleToInt32Bits(0.1f + index));
                BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(12),
                    BitConverter.SingleToInt32Bits(0.01f + index));
                break;
            case BlackBoxLogType.Cm4PidSetpointError:
                data[0] = (byte)(index % 5);
                BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), (uint)(0x1000 + index));
                break;
            case BlackBoxLogType.Cm4FlashSettingsSaveFailed:
            {
                var stage = (byte)(index % 6);
                data[0] = stage;
                data[1] = 1;
                BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4),
                    stage == (byte)BlackBoxFlashSettingsErrorStage.Erase ? 7U : uint.MaxValue);
                break;
            }
        }

        return data;
    }

    private bool CanSend() => TryGetDestination(out _, out _);
    private bool TryGetDestination(out IPAddress address, out int port)
    {
        address = IPAddress.None;
        var validIp = IsValidIpv4(Ip);
        if (validIp && IPAddress.TryParse(Ip, out var parsedAddress))
            address = parsedAddress!;
        else
            validIp = false;
        var validPort = IsValidPort(Port, out port);
        return validIp && validPort;
    }
    private static bool IsValidPort(string value) => IsValidPort(value, out _);
    private static bool IsValidPort(string value, out int port) => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out port) && port is >= 0 and <= 65535;
    private static string FormatTelemetryValue(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);
    private static bool IsValidIpv4(string value)
    {
        var parts = value.Split('.');
        return parts.Length == 4 && parts.All(part => part.Length > 0 && part.All(char.IsAsciiDigit) && byte.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out _))
               && IPAddress.TryParse(value, out var parsed) && parsed.AddressFamily == AddressFamily.InterNetwork;
    }

    private async Task SendAsync(byte[] payload, IPAddress address, int port)
    {
        try { await _udp.SendAsync(payload, address, port); }
        catch (Exception exception) when (exception is SocketException or OperationCanceledException or ObjectDisposedException) { AppendLog($"UDP send error: {exception.Message}"); }
    }
    private void OnMessageLogged(object? sender, string message) => AppendLog(message);
    private void AppendLog(string message)
    {
        var line = $"{DateTime.Now:HH:mm:ss}  {message}";
        if (Dispatcher.UIThread.CheckAccess()) LogLines.Add(line); else Dispatcher.UIThread.Post(() => LogLines.Add(line));
    }
    private void AddDeviceMessage(string message)
    {
        if (Dispatcher.UIThread.CheckAccess()) DeviceMessages.Add(message); else Dispatcher.UIThread.Post(() => DeviceMessages.Add(message));
    }
    public async ValueTask DisposeAsync()
    {
        _blackBox.Dispose();
        await _udp.DisposeAsync();
    }
}
