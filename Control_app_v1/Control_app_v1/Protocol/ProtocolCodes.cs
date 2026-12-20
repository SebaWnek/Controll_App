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
    ErrorMessage = 0x50,
    KinematicsSetTargetPosition = 0x51,
    MotorsSetMaxSpeed = 0x52,
    KinematicsStop = 0x53,
    KinematicsStart = 0x54,
    KinematicsClearQueue = 0x55,
    PidSetParameters = 0x56,
    PidSetParametersAll = 0x57,
    PidReadParameters = 0x58,
    PidReadParametersResponse = 0x59,
    PidSaveParameters = 0x5A
}

public enum LedId : byte { Green = 0x41, Red = 0x42, Yellow = 0x43 }
public enum MotorAxis : byte { Axis1 = 0, Axis2 = 1, Axis3 = 2, Axis4 = 3 }
public enum MotorDirection : byte { Left = 0, Right = 1 }

public readonly record struct MotorSetSpeedData(MotorAxis Axis, MotorDirection Direction, byte Speed);
public readonly record struct LedToggleData(LedId Led, bool TurnOn);
public readonly record struct KinematicsVector3(float X, float Y, float Z);
public readonly record struct KinematicsOrientation(float Alpha, float Beta);
public readonly record struct TelemetryData(
    ushort[] AxisAngles,
    KinematicsVector3 CurrentPosition,
    KinematicsOrientation CurrentOrientation,
    KinematicsVector3 TargetPosition,
    KinematicsOrientation TargetOrientation);
public enum KinematicsPrecision : int { Coarse = 0, Medium = 1, Fine = 2 }
public readonly record struct KinematicsTargetPositionData(
    float PositionX,
    float PositionY,
    float PositionZ,
    float OrientationX,
    float OrientationY,
    KinematicsPrecision Precision);
public readonly record struct PidParametersData(float[] Kp, float[] Ki, float[] Kd);

/// <summary>Wire format defined by UDP_PROTOCOL_H.</summary>
public static class UdpProtocol
{
    public const int MessageSize = 68;
    public const int HeaderSize = 4;
    public const int TextSize = 64;
    public const int EmergencyFlagOffset = 1;
    public const int TelemetryPayloadSize = 52;
    public const int PidParametersPayloadSize = 48;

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
    public static byte[] EncodeMotorsMaxSpeed(byte speed) => [speed];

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

    public static byte[] EncodePidParameters(byte axis, float kp, float ki, float kd)
    {
        var payload = new byte[16];
        payload[0] = axis;
        WriteSingleLittleEndian(payload, 4, kp);
        WriteSingleLittleEndian(payload, 8, ki);
        WriteSingleLittleEndian(payload, 12, kd);
        return payload;
    }

    public static byte[] EncodeAllPidParameters(
        IReadOnlyList<float> kp,
        IReadOnlyList<float> ki,
        IReadOnlyList<float> kd)
    {
        if (kp.Count != 4 || ki.Count != 4 || kd.Count != 4)
            throw new ArgumentException("Exactly four values are required for each PID parameter.");

        var payload = new byte[PidParametersPayloadSize];
        for (var index = 0; index < 4; index++)
        {
            WriteSingleLittleEndian(payload, index * sizeof(float), kp[index]);
            WriteSingleLittleEndian(payload, (index + 4) * sizeof(float), ki[index]);
            WriteSingleLittleEndian(payload, (index + 8) * sizeof(float), kd[index]);
        }
        return payload;
    }

    public static PidParametersData DecodePidParameters(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < PidParametersPayloadSize)
            throw new ArgumentException($"PID parameters payload must contain at least {PidParametersPayloadSize} bytes.", nameof(payload));

        var kp = new float[4];
        var ki = new float[4];
        var kd = new float[4];
        for (var index = 0; index < 4; index++)
        {
            kp[index] = ReadSingleLittleEndian(payload, index * sizeof(float));
            ki[index] = ReadSingleLittleEndian(payload, (index + 4) * sizeof(float));
            kd[index] = ReadSingleLittleEndian(payload, (index + 8) * sizeof(float));
        }
        return new PidParametersData(kp, ki, kd);
    }

    public static byte[] EncodeKinematicsTargetPosition(KinematicsTargetPositionData data)
    {
        if (data.Precision is not (KinematicsPrecision.Coarse or KinematicsPrecision.Medium or KinematicsPrecision.Fine))
            throw new ArgumentOutOfRangeException(nameof(data), "Kinematics precision must be coarse, medium, or fine.");

        var payload = new byte[24];
        WriteSingleLittleEndian(payload, 0, data.PositionX);
        WriteSingleLittleEndian(payload, 4, data.PositionY);
        WriteSingleLittleEndian(payload, 8, data.PositionZ);
        WriteSingleLittleEndian(payload, 12, data.OrientationX);
        WriteSingleLittleEndian(payload, 16, data.OrientationY);
        BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(20), (int)data.Precision);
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

    public static TelemetryData DecodeTelemetry(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < TelemetryPayloadSize)
            throw new ArgumentException($"Telemetry payload must contain at least {TelemetryPayloadSize} bytes.", nameof(payload));

        var axisAngles = new ushort[5];
        for (var index = 0; index < axisAngles.Length; index++)
            axisAngles[index] = BinaryPrimitives.ReadUInt16LittleEndian(payload.Slice(index * sizeof(ushort), sizeof(ushort)));

        return new TelemetryData(
            axisAngles,
            new KinematicsVector3(ReadSingleLittleEndian(payload, 12), ReadSingleLittleEndian(payload, 16), ReadSingleLittleEndian(payload, 20)),
            new KinematicsOrientation(ReadSingleLittleEndian(payload, 24), ReadSingleLittleEndian(payload, 28)),
            new KinematicsVector3(ReadSingleLittleEndian(payload, 32), ReadSingleLittleEndian(payload, 36), ReadSingleLittleEndian(payload, 40)),
            new KinematicsOrientation(ReadSingleLittleEndian(payload, 44), ReadSingleLittleEndian(payload, 48)));
    }

    private static void WriteSingleLittleEndian(byte[] destination, int offset, float value) =>
        BinaryPrimitives.WriteInt32LittleEndian(destination.AsSpan(offset), BitConverter.SingleToInt32Bits(value));

    private static float ReadSingleLittleEndian(ReadOnlySpan<byte> source, int offset) =>
        BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(source.Slice(offset, sizeof(float))));

    public static double DecodeAngleDegrees(ushort value) => (value / (double)0xFFF * 360.0) - 180.0;

    public static string DecodeText(ReadOnlySpan<byte> payload)
    {
        var end = payload.IndexOf((byte)0);
        if (end >= 0)
            payload = payload[..end];
        return Encoding.UTF8.GetString(payload).TrimEnd();
    }
}

public readonly record struct MotorCommand(MotorAxis Axis, MotorDirection Direction);
