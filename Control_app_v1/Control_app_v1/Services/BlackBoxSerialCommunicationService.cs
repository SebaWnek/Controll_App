using System.IO.Ports;
using Control_app_v1.Protocol;

namespace Control_app_v1.Services;

public sealed class BlackBoxSerialCommunicationService : IDisposable
{
    private readonly object _sync = new();
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly List<byte> _receiveBuffer = [];
    private SerialPort? _serialPort;

    public event EventHandler<string>? MessageLogged;
    public event EventHandler<BlackBoxLogEntry>? LogEntryReceived;

    public bool IsOpen
    {
        get
        {
            lock (_sync)
                return _serialPort?.IsOpen == true;
        }
    }

    public void Open(string portName)
    {
        if (string.IsNullOrWhiteSpace(portName))
            throw new ArgumentException("Enter a serial port name.", nameof(portName));

        lock (_sync)
        {
            if (_serialPort?.IsOpen == true &&
                string.Equals(_serialPort.PortName, portName.Trim(), StringComparison.OrdinalIgnoreCase))
                return;

            ClosePort();
            var port = new SerialPort(portName.Trim(), BlackBoxProtocol.BaudRate, Parity.None, 8, StopBits.One)
            {
                Handshake = Handshake.None
            };
            port.DataReceived += OnDataReceived;
            try
            {
                port.Open();
                _serialPort = port;
                _receiveBuffer.Clear();
            }
            catch
            {
                port.DataReceived -= OnDataReceived;
                port.Dispose();
                throw;
            }
        }

        Log($"UART opened on {portName.Trim()} at {BlackBoxProtocol.BaudRate} baud.");
    }

    public async Task SendAsync(byte[] message)
    {
        if (message.Length != BlackBoxProtocol.MessageSize)
            throw new ArgumentException($"UART command must be {BlackBoxProtocol.MessageSize} bytes.", nameof(message));

        await _sendLock.WaitAsync();
        try
        {
            lock (_sync)
            {
                if (_serialPort?.IsOpen != true)
                    throw new InvalidOperationException("UART is not connected. Click Handshake first.");

                _serialPort.Write(message, 0, message.Length);
            }
            Log($"UART TX [{Convert.ToHexString(message)}]");
        }
        finally
        {
            _sendLock.Release();
        }
    }

    public void ClearPendingData()
    {
        lock (_sync)
            _receiveBuffer.Clear();
    }

    private void OnDataReceived(object sender, SerialDataReceivedEventArgs e)
    {
        if (sender is not SerialPort port)
            return;

        var entries = new List<byte[]>();
        try
        {
            lock (_sync)
            {
                if (!ReferenceEquals(port, _serialPort) || !port.IsOpen)
                    return;

                while (port.BytesToRead > 0)
                {
                    var buffer = new byte[port.BytesToRead];
                    var count = port.Read(buffer, 0, buffer.Length);
                    for (var index = 0; index < count; index++)
                        _receiveBuffer.Add(buffer[index]);
                }

                while (_receiveBuffer.Count >= BlackBoxProtocol.LogEntrySize)
                {
                    entries.Add(_receiveBuffer.GetRange(0, BlackBoxProtocol.LogEntrySize).ToArray());
                    _receiveBuffer.RemoveRange(0, BlackBoxProtocol.LogEntrySize);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            Log($"UART receive error: {exception.Message}");
            return;
        }

        foreach (var bytes in entries)
        {
            if (!BlackBoxProtocol.TryDecodeLogEntry(bytes, out var entry))
                continue;

            Log($"UART RX log entry sequence {entry.SequenceNumber} ({bytes.Length} bytes).");
            LogEntryReceived?.Invoke(this, entry);
        }
    }

    private void ClosePort()
    {
        if (_serialPort is null)
            return;

        _serialPort.DataReceived -= OnDataReceived;
        if (_serialPort.IsOpen)
            _serialPort.Close();
        _serialPort.Dispose();
        _serialPort = null;
        _receiveBuffer.Clear();
    }

    private void Log(string message) => MessageLogged?.Invoke(this, message);

    public void Dispose()
    {
        lock (_sync)
            ClosePort();
        _sendLock.Dispose();
    }
}
