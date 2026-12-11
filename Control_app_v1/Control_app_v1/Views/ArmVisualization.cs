using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Control_app_v1.Models;

namespace Control_app_v1.Views;

public sealed class ArmVisualization : Control
{
    public static readonly StyledProperty<IReadOnlyList<double>> AnglesProperty =
        AvaloniaProperty.Register<ArmVisualization, IReadOnlyList<double>>(nameof(Angles), Array.Empty<double>());

    private static readonly Pen[] SegmentPens =
    [
        new(Brushes.SteelBlue, 8),
        new(Brushes.RoyalBlue, 8),
        new(Brushes.DodgerBlue, 8),
        new(Brushes.DeepSkyBlue, 8)
    ];

    static ArmVisualization()
    {
        AffectsRender<ArmVisualization>(AnglesProperty);
    }

    public IReadOnlyList<double> Angles
    {
        get => GetValue(AnglesProperty);
        set => SetValue(AnglesProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var lengths = ArmConfiguration.SegmentLengthsCm;
        var availableWidth = Bounds.Width - 40;
        var availableHeight = Bounds.Height - 40;
        if (availableWidth <= 0 || availableHeight <= 0)
            return;

        var points = new Point[lengths.Count + 1];
        points[0] = new Point(0, 0);
        var cumulativeAngle = 0.0;

        for (var index = 0; index < lengths.Count; index++)
        {
            if (index > 0 && index < Angles.Count - 1)
                cumulativeAngle += Angles[index];

            var radians = cumulativeAngle * Math.PI / 180.0;
            points[index + 1] = new Point(
                points[index].X + Math.Sin(radians) * lengths[index],
                points[index].Y - Math.Cos(radians) * lengths[index]);
        }

        var minX = points.Min(point => point.X);
        var maxX = points.Max(point => point.X);
        var minY = points.Min(point => point.Y);
        var maxY = points.Max(point => point.Y);
        var spanX = maxX - minX;
        var spanY = maxY - minY;
        var scaleX = spanX > 0 ? availableWidth / spanX : double.PositiveInfinity;
        var scaleY = spanY > 0 ? availableHeight / spanY : double.PositiveInfinity;
        var scale = Math.Min(scaleX, scaleY);
        var offsetX = (Bounds.Width - spanX * scale) / 2 - minX * scale;
        var offsetY = (Bounds.Height - spanY * scale) / 2 - minY * scale;

        for (var index = 0; index < points.Length; index++)
            points[index] = new Point(points[index].X * scale + offsetX, points[index].Y * scale + offsetY);

        for (var index = 0; index < lengths.Count; index++)
            context.DrawLine(SegmentPens[index], points[index], points[index + 1]);

        foreach (var point in points)
            context.DrawEllipse(Brushes.DimGray, null, point, 5, 5);
    }
}
