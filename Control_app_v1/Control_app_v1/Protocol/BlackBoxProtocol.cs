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
    EmergencyStopTriggered = 3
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
            default:
                return $"Unknown log type ({entry.LogType})";
        }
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
