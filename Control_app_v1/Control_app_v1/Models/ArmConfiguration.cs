namespace Control_app_v1.Models;

public static class ArmConfiguration
{
    public const double Segment1LengthCm = 25;
    public const double Segment2LengthCm = 100;
    public const double Segment3LengthCm = 120;
    public const double Segment4LengthCm = 10;

    public static IReadOnlyList<double> SegmentLengthsCm { get; } =
    [
        Segment1LengthCm,
        Segment2LengthCm,
        Segment3LengthCm,
        Segment4LengthCm
    ];

    public static IReadOnlyList<double> DefaultAnglesDegrees { get; } =
        Array.AsReadOnly(new[] { 0d, 30d, 110d, -20d, 0d });
}
