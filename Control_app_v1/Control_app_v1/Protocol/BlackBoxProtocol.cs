using System.Buffers.Binary;
using System.Text;

namespace Control_app_v1.Protocol;

public enum UartPcCommand : byte
{
    None = 0,
    Handshake = 1,
    SendLogs = 2,
    SendLogsCount = 3,
    ClearLogs = 4
}

public enum BlackBoxLogLevel : byte
{
    Debug = 0,
    Info = 1,
    Warn = 2,
    Error = 3
}

public enum BlackBoxLogType : byte
{
    Empty = 0,
    PowerCut = 1,
    Text = 2,
    EmergencyStopTriggered = 3,
    IpAddressSetFailed = 4,
    UdpSocketBindFailed = 5,
    UdpSocketReceiveFailed = 6,
    Cm7Started = 7,
    IpAddressAcquired = 8,
    UdpSocketCreateFailed = 9,
    UdpServerStarted = 10,
    UdpPeerCaptured = 11,
    SntpServerResolved = 12,
    SntpStartFailed = 13,
    SntpClientStarted = 14,
    SntpTimeUpdateFailed = 15,
    RtcSynchronized = 16,
    Cm4Started = 17,
    G4I2cError = 18,
    G4EncoderMagnetStatus = 19,
    G4UnknownFdcanMessage = 20,
    G4InvalidMuxChannel = 21,
    Cm7QueueFlushFailed = 22,
    Cm4PidInvalidParameters = 23,
    Cm4PidParametersSet = 24,
    Cm4PidSetpointError = 25,
    Cm4FlashSettingsSaveFailed = 26
}

public enum BlackBoxFlashSettingsErrorStage : byte
{
    InvalidArgument = 0,
    Unlock = 1,
    Erase = 2,
    Program = 3,
    Lock = 4,
    Verify = 5
}

public enum G4I2cOperation : byte
{
    MuxSelect = 0,
    EncoderInit = 1,
    EncoderStatusRead = 2,
    EncoderDebugRead = 3,
    EncoderAngleRead = 4
}

public enum BlackBoxSourceType : uint
{
    H7Alarm = 0,
    H7Request = 1,
    G4Alarm = 2,
    G4Request = 3,
    SafetyController = 4,
    Dc24VLine = 5,
    Ac230VLine = 6
}

public readonly record struct BlackBoxLogEntry(
    uint SequenceNumber,
    uint Timestamp,
    byte LogLevel,
    byte LogType,
    ReadOnlyMemory<byte> Data);

public static class BlackBoxProtocol
{
    public const int MessageSize = 16;
    public const int LogEntrySize = 32;
    public const int DataSize = 20;
    public const int LogCountOffset = 4;
    public const int LogDataOffset = 12;
    public const int BaudRate = 115200;

    public static readonly DateTime Epoch = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public static byte[] CreateCommand(UartPcCommand command)
    {
        var message = new byte[MessageSize];
        message[0] = (byte)command;
        return message;
    }

    public static byte[] CreateSendLogsCountCommand(int count)
    {
        if (count <= 0)
            throw new ArgumentOutOfRangeException(nameof(count), "Log count must be greater than zero.");

        var message = CreateCommand(UartPcCommand.SendLogsCount);
        BinaryPrimitives.WriteUInt32LittleEndian(message.AsSpan(LogCountOffset), (uint)count);
        return message;
    }

    public static bool TryDecodeLogEntry(ReadOnlySpan<byte> bytes, out BlackBoxLogEntry entry)
    {
        entry = default;
        if (bytes.Length != LogEntrySize)
            return false;

        entry = new BlackBoxLogEntry(
            BinaryPrimitives.ReadUInt32LittleEndian(bytes),
            BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]),
            bytes[8],
            bytes[9],
            bytes.Slice(LogDataOffset, DataSize).ToArray());
        return true;
    }

    public static string GetLevelName(byte level) =>
        Enum.IsDefined(typeof(BlackBoxLogLevel), level)
            ? ((BlackBoxLogLevel)level).ToString()
            : $"Unknown ({level})";

    public static string GetDetails(BlackBoxLogEntry entry)
    {
        switch ((BlackBoxLogType)entry.LogType)
        {
            case BlackBoxLogType.Empty:
                return "Empty log entry";
            case BlackBoxLogType.Text:
                var text = entry.Data.Span;
                var terminator = text.IndexOf((byte)0);
                if (terminator >= 0)
                    text = text[..terminator];
                return Encoding.UTF8.GetString(text).TrimEnd();
            case BlackBoxLogType.PowerCut:
                return GetPowerCutDetails(entry.Data.Span);
            case BlackBoxLogType.EmergencyStopTriggered:
                return "Emergency stop triggered";
            case BlackBoxLogType.IpAddressSetFailed:
                return GetStatusDetails("Failed to set the IP address", entry.Data.Span);
            case BlackBoxLogType.UdpSocketBindFailed:
                return GetStatusDetails("UDP socket bind failed", entry.Data.Span);
            case BlackBoxLogType.UdpSocketReceiveFailed:
                return GetStatusDetails("UDP socket receive failed", entry.Data.Span);
            case BlackBoxLogType.Cm7Started:
                return "H7 CM7 network processor started";
            case BlackBoxLogType.IpAddressAcquired:
                return $"IP address acquired: {GetIpAddress(entry.Data.Span)}";
            case BlackBoxLogType.UdpSocketCreateFailed:
                return GetStatusDetails("UDP socket creation failed", entry.Data.Span);
            case BlackBoxLogType.UdpServerStarted:
                return entry.Data.Length >= sizeof(ushort)
                    ? $"UDP server started on port {BinaryPrimitives.ReadUInt16LittleEndian(entry.Data.Span)}"
                    : "UDP server started (port unavailable)";
            case BlackBoxLogType.UdpPeerCaptured:
                return $"UDP peer captured: {GetEndpoint(entry.Data.Span)}";
            case BlackBoxLogType.SntpServerResolved:
                return $"SNTP server resolved: {GetIpAddress(entry.Data.Span)}";
            case BlackBoxLogType.SntpStartFailed:
                return GetStatusDetails("SNTP client startup failed", entry.Data.Span);
            case BlackBoxLogType.SntpClientStarted:
                return "SNTP client started";
            case BlackBoxLogType.SntpTimeUpdateFailed:
                return GetStatusDetails("SNTP time update failed", entry.Data.Span);
            case BlackBoxLogType.RtcSynchronized:
                return GetSynchronizedTime(entry.Data.Span);
            case BlackBoxLogType.Cm4Started:
                return "H7 CM4 communication processor started";
            case BlackBoxLogType.G4I2cError:
                return GetG4I2cErrorDetails(entry.Data.Span);
            case BlackBoxLogType.G4EncoderMagnetStatus:
                return GetG4MagnetStatusDetails(entry.Data.Span);
            case BlackBoxLogType.G4UnknownFdcanMessage:
                return entry.Data.Length >= sizeof(uint)
                    ? $"Unknown FDCAN message identifier 0x{BinaryPrimitives.ReadUInt32LittleEndian(entry.Data.Span):X8}"
                    : "Unknown FDCAN message (identifier unavailable)";
            case BlackBoxLogType.G4InvalidMuxChannel:
                return entry.Data.Length > 0
                    ? $"Invalid I2C multiplexer channel {entry.Data.Span[0]}"
                    : "Invalid I2C multiplexer channel (number unavailable)";
            case BlackBoxLogType.Cm7QueueFlushFailed:
                return "CM7 kinematics queue flush failed";
            case BlackBoxLogType.Cm4PidInvalidParameters:
                return GetPidParametersDetails("Invalid CM4 PID parameters", entry.Data.Span);
            case BlackBoxLogType.Cm4PidParametersSet:
                return GetPidParametersDetails("CM4 PID parameters set", entry.Data.Span);
            case BlackBoxLogType.Cm4PidSetpointError:
                return entry.Data.Length >= 8
                    ? $"Invalid CM4 PID setpoint for axis {entry.Data.Span[0]}: " +
                      $"{BinaryPrimitives.ReadUInt32LittleEndian(entry.Data.Span[4..])}"
                    : "Invalid CM4 PID setpoint (details unavailable)";
            case BlackBoxLogType.Cm4FlashSettingsSaveFailed:
                return GetFlashSettingsErrorDetails(entry.Data.Span);
            default:
                return $"Unknown log type ({entry.LogType})";
        }
    }

    private static string GetPidParametersDetails(string description, ReadOnlySpan<byte> data)
    {
        if (data.Length < 16)
            return $"{description} (details unavailable)";

        var kp = ReadSingleLittleEndian(data, 4);
        var ki = ReadSingleLittleEndian(data, 8);
        var kd = ReadSingleLittleEndian(data, 12);
        return $"{description} for axis {data[0]} (Kp={kp:G}, Ki={ki:G}, Kd={kd:G})";
    }

    private static string GetFlashSettingsErrorDetails(ReadOnlySpan<byte> data)
    {
        if (data.Length < 8)
            return "CM4 flash settings save failed (details unavailable)";

        var stage = (BlackBoxFlashSettingsErrorStage)data[0] switch
        {
            BlackBoxFlashSettingsErrorStage.InvalidArgument => "argument validation",
            BlackBoxFlashSettingsErrorStage.Unlock => "unlock",
            BlackBoxFlashSettingsErrorStage.Erase => "erase",
            BlackBoxFlashSettingsErrorStage.Program => "program",
            BlackBoxFlashSettingsErrorStage.Lock => "lock",
            BlackBoxFlashSettingsErrorStage.Verify => "verification",
            _ => $"unknown stage {data[0]}"
        };
        var status = data[1] switch
        {
            0 => "OK",
            1 => "error",
            2 => "busy",
            3 => "timeout",
            _ => $"status {data[1]}"
        };
        var sectorError = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        var details = $"CM4 flash settings save failed during {stage} (HAL {status}";
        if (sectorError != uint.MaxValue)
            details += $", sector {sectorError}";
        return details + ")";
    }

    private static string GetStatusDetails(string description, ReadOnlySpan<byte> data) =>
        data.Length >= sizeof(uint)
            ? $"{description} (status 0x{BinaryPrimitives.ReadUInt32LittleEndian(data):X8})"
            : $"{description} (status unavailable)";

    private static float ReadSingleLittleEndian(ReadOnlySpan<byte> data, int offset) =>
        BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(data.Slice(offset, sizeof(float))));

    private static string GetIpAddress(ReadOnlySpan<byte> data) =>
        data.Length >= 4 ? $"{data[0]}.{data[1]}.{data[2]}.{data[3]}" : "address unavailable";

    private static string GetEndpoint(ReadOnlySpan<byte> data) =>
        data.Length >= 6
            ? $"{GetIpAddress(data)}:{BinaryPrimitives.ReadUInt16LittleEndian(data[4..])}"
            : "endpoint unavailable";

    private static string GetSynchronizedTime(ReadOnlySpan<byte> data)
    {
        if (data.Length < 7)
            return "RTC synchronized (time unavailable)";

        return $"RTC synchronized to UTC: {2000 + data[6]:D4}-{data[5]:D2}-{data[4]:D2} " +
               $"{data[2]:D2}:{data[1]:D2}:{data[0]:D2}";
    }

    private static string GetG4I2cErrorDetails(ReadOnlySpan<byte> data)
    {
        if (data.Length < 8)
            return "G4 I2C operation failed (details unavailable)";

        var operation = data[0] switch
        {
            (byte)G4I2cOperation.MuxSelect => "multiplexer channel select",
            (byte)G4I2cOperation.EncoderInit => "encoder initialization",
            (byte)G4I2cOperation.EncoderStatusRead => "encoder status read",
            (byte)G4I2cOperation.EncoderDebugRead => "encoder debug read",
            (byte)G4I2cOperation.EncoderAngleRead => "encoder angle read",
            _ => $"unknown operation {data[0]}"
        };
        var status = data[3] switch
        {
            0 => "OK",
            1 => "error",
            2 => "busy",
            3 => "timeout",
            _ => $"status {data[3]}"
        };
        var halError = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        return $"G4 I2C {operation} failed for axis {data[1]}, mux channel {data[2]} " +
               $"(HAL {status}, error 0x{halError:X8})";
    }

    private static string GetG4MagnetStatusDetails(ReadOnlySpan<byte> data)
    {
        if (data.Length < 2)
            return "G4 encoder magnet status unavailable";

        var status = data[1];
        var conditions = new List<string>();
        if ((status & 0x20) == 0)
            conditions.Add("magnet not detected");
        else
            conditions.Add("magnet detected");

        if ((status & 0x10) != 0)
            conditions.Add("magnet too weak");
        else if ((status & 0x08) != 0)
            conditions.Add("magnet too strong");
        else if ((status & 0x20) != 0)
            conditions.Add("magnet strength OK");

        return $"G4 encoder axis {data[0]}: {string.Join(", ", conditions)} (status 0x{status:X2})";
    }

    private static string GetPowerCutDetails(ReadOnlySpan<byte> data)
    {
        var sourceValue = BinaryPrimitives.ReadUInt32LittleEndian(data);
        var source = (BlackBoxSourceType)sourceValue;
        var info = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        var description = source switch
        {
            BlackBoxSourceType.H7Alarm => "the H7 alarm line was pulled down",
            BlackBoxSourceType.H7Request => "the H7 request was received",
            BlackBoxSourceType.G4Alarm => "the G4 alarm line was pulled down",
            BlackBoxSourceType.G4Request => "the G4 request was received",
            BlackBoxSourceType.SafetyController => "the safety controller requested a power cut",
            BlackBoxSourceType.Dc24VLine => "the DC 24V line triggered a power cut",
            BlackBoxSourceType.Ac230VLine => "the AC 230V line triggered a power cut",
            _ => $"unknown source ({sourceValue})"
        };
        var details = $"The power cut was requested: {description}";
        if (source is BlackBoxSourceType.H7Request or BlackBoxSourceType.G4Request)
            details += $", additional data: 0x{info:X8}";
        return details;
    }
}
