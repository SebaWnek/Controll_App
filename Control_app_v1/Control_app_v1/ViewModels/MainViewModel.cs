using System.Collections.ObjectModel;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Control_app_v1.Protocol;
using Control_app_v1.Services;

namespace Control_app_v1.ViewModels;

public partial class MainViewModel : ViewModelBase, IAsyncDisposable
{
    private readonly UdpCommunicationService _udp = new();

    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(ConnectCommand))]
    private string ip = "192.168.1.1";
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(ConnectCommand))]
    private string port = "5000";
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
    [ObservableProperty] private string setpoint1 = "0";
    [ObservableProperty] private string setpoint2 = "0";
    [ObservableProperty] private string setpoint3 = "0";
    [ObservableProperty] private string setpoint4 = "0";
    [ObservableProperty] private string setpoint5 = "0";

    private string[] Setpoints => [Setpoint1, Setpoint2, Setpoint3, Setpoint4, Setpoint5];

    public ObservableCollection<string> LogLines { get; } = [];
    public ObservableCollection<string> DeviceMessages { get; } = [];
    public event EventHandler<string>? ErrorPopupRequested;

    public MainViewModel()
    {
        _udp.MessageLogged += OnMessageLogged;
        _udp.DatagramReceived += OnDatagramReceived;
        AppendLog(_udp.StartupWarning ?? $"Listening for UDP replies on local port {UdpCommunicationService.ListenPort}.");
    }

    partial void OnIpChanged(string value)
    {
        IpError = IsValidIpv4(value) ? null : "Enter a valid IPv4 address (four numbers from 0 to 255).";
        ConnectCommand.NotifyCanExecuteChanged();
    }
    partial void OnPortChanged(string value)
    {
        PortError = IsValidPort(value) ? null : "Port must be an integer from 0 to 65535.";
        ConnectCommand.NotifyCanExecuteChanged();
    }
    partial void OnSpeedChanged(int value) => SpeedError = value is >= 0 and <= 100 ? null : "Speed must be an integer from 0 to 100.";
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
                var positions = UdpProtocol.DecodeTelemetry(payload.Span);
                Dispatcher.UIThread.Post(() =>
                {
                    Position1 = positions[0].ToString(CultureInfo.InvariantCulture); Position2 = positions[1].ToString(CultureInfo.InvariantCulture);
                    Position3 = positions[2].ToString(CultureInfo.InvariantCulture); Position4 = positions[3].ToString(CultureInfo.InvariantCulture);
                    Position5 = positions[4].ToString(CultureInfo.InvariantCulture);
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
    public ValueTask DisposeAsync() => _udp.DisposeAsync();
}
