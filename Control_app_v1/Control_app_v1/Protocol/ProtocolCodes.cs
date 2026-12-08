using System.Buffers.Binary;
using System.Text;

namespace Control_app_v1.Protocol;

public enum CommandCode : byte
{
    Ack = 0x41,
    Nack = 0x42,
    UnknownFunction = 0x43,
    Handshake = 0x44,
    LedToggle = 0x45,
    MotorSetSpeed = 0x46,
    MotorStop = 0x47,
    MotorDisable = 0x48,
    MotorInit = 0x49,
    PidEnable = 0x4A,
    PidDisable = 0x4B,
    PidSetSetpoint = 0x4C,
    PidSetSetpointAll = 0x4D,
    Telemetry = 0x4E,
    InfoMessage = 0x4F,
    ErrorMessage = 0x50
}

public enum LedId : byte { Green = 0x41, Red = 0x42, Yellow = 0x43 }
public enum MotorAxis : byte { Axis1 = 0, Axis2 = 1, Axis3 = 2, Axis4 = 3 }
public enum MotorDirection : byte { Left = 0, Right = 1 }

public readonly record struct MotorSetSpeedData(MotorAxis Axis, MotorDirection Direction, byte Speed);
public readonly record struct LedToggleData(LedId Led, bool TurnOn);

/// <summary>Wire format defined by UDP_PROTOCOL_H.</summary>
public static class UdpProtocol
{
    public const int MessageSize = 68;
    public const int HeaderSize = 4;
    public const int TextSize = 64;
    public const int EmergencyFlagOffset = 1;

    public static byte[] CreateMessage(CommandCode code, ReadOnlySpan<byte> payload = default, bool emergency = false)
    {
        if (payload.Length > TextSize)
            throw new ArgumentOutOfRangeException(nameof(payload), "UDP payload cannot exceed 64 bytes.");

        var message = new byte[MessageSize];
        message[0] = (byte)code;
        message[EmergencyFlagOffset] = emergency ? (byte)1 : (byte)0;
        payload.CopyTo(message.AsSpan(HeaderSize));
        return message;
    }

    public static byte[] EncodeLedToggle(LedId led, bool turnOn) => [(byte)led, turnOn ? (byte)1 : (byte)0];

    public static byte[] EncodeMotorSpeed(MotorSetSpeedData data) => [(byte)data.Axis, (byte)data.Direction, data.Speed];

    public static byte[] EncodeSetpoint(byte axis, ushort setpoint)
    {
        // The C struct has a padding byte between its uint8 axis and uint16 value.
        var payload = new byte[4];
        payload[0] = axis;
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(2), setpoint);
        return payload;
    }

    public static byte[] EncodeAllSetpoints(IReadOnlyList<ushort> setpoints)
    {
        if (setpoints.Count != 5)
            throw new ArgumentException("Exactly five setpoints are required.", nameof(setpoints));

        var payload = new byte[10];
        for (var index = 0; index < setpoints.Count; index++)
            BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(index * 2), setpoints[index]);
        return payload;
    }

    public static bool TryParse(byte[] message, out CommandCode code, out bool emergency, out ReadOnlyMemory<byte> payload)
    {
        code = default;
        emergency = false;
        payload = default;
        if (message.Length != MessageSize)
            return false;

        code = (CommandCode)message[0];
        emergency = message[EmergencyFlagOffset] == 1;
        payload = message.AsMemory(HeaderSize, TextSize);
        return true;
    }

    public static ushort[] DecodeTelemetry(ReadOnlySpan<byte> payload)
    {
        var positions = new ushort[5];
        for (var index = 0; index < positions.Length; index++)
            positions[index] = BinaryPrimitives.ReadUInt16LittleEndian(payload.Slice(index * 2, 2));
        return positions;
    }

    public static string DecodeText(ReadOnlySpan<byte> payload)
    {
        var end = payload.IndexOf((byte)0);
        if (end >= 0)
            payload = payload[..end];
        return Encoding.UTF8.GetString(payload).TrimEnd();
    }
}

public readonly record struct MotorCommand(MotorAxis Axis, MotorDirection Direction);
