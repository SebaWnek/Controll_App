using System.Net;
using System.Net.Sockets;
using Control_app_v1.Protocol;

namespace Control_app_v1.Services;

/// <summary>
/// Sends UDP datagrams to the selected robot and listens for replies on the same
/// local socket. It prefers local port 8000 and falls back to an available port if needed.
/// </summary>
public sealed class UdpCommunicationService : IAsyncDisposable
{
    public const int ListenPort = 8000;

    private readonly UdpClient _client;
    private readonly CancellationTokenSource _cancellation = new();
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly Task _receiveTask;

    public event EventHandler<string>? MessageLogged;
    public event EventHandler<byte[]>? DatagramReceived;
    public string? StartupWarning { get; }
    public int LocalPort => ((IPEndPoint)_client.Client.LocalEndPoint!).Port;

    public UdpCommunicationService()
    {
        try
        {
            _client = new UdpClient(new IPEndPoint(IPAddress.Any, ListenPort));
        }
        catch (SocketException exception)
        {
            // Keep the application usable if another process already owns port 8000.
            // The fallback socket can still send and receive replies on its assigned port.
            _client = new UdpClient(0);
            StartupWarning = $"UDP port {ListenPort} is unavailable ({exception.Message}). "
                             + $"Listening on fallback local port {LocalPort}; robot replies must target this port.";
        }

        _receiveTask = ReceiveLoopAsync();
    }

    public async Task SendAsync(byte[] payload, IPAddress address, int port)
    {
        await _sendLock.WaitAsync(_cancellation.Token);
        try
        {
            await _client.SendAsync(payload, new IPEndPoint(address, port), _cancellation.Token);
            Log($"TX {Format(payload)} -> {address}:{port}");
        }
        finally
        {
            _sendLock.Release();
        }
    }

    private async Task ReceiveLoopAsync()
    {
        try
        {
            while (!_cancellation.IsCancellationRequested)
            {
                var result = await _client.ReceiveAsync(_cancellation.Token);
                Log($"RX {Format(result.Buffer)} <- {result.RemoteEndPoint}");
                DatagramReceived?.Invoke(this, result.Buffer);
            }
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) when (_cancellation.IsCancellationRequested) { }
        catch (SocketException) when (_cancellation.IsCancellationRequested) { }
        catch (Exception exception)
        {
            Log($"UDP receive error: {exception.Message}");
        }
    }

    private static string Format(byte[] bytes)
    {
        var hex = string.Join(' ', bytes.Select(value => value.ToString("X2")));
        var ascii = new string(bytes
            .Select(value => value is >= 0x20 and <= 0x7E ? (char)value : '.')
            .ToArray());

        return $"HEX [{hex}]  ASCII [{ascii}]";
    }

    private void Log(string message) => MessageLogged?.Invoke(this, message);

    public async ValueTask DisposeAsync()
    {
        _cancellation.Cancel();
        _client.Dispose();
        try { await _receiveTask; }
        catch (ObjectDisposedException) { }
        _sendLock.Dispose();
        _cancellation.Dispose();
    }
}
