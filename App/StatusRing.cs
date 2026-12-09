using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace DangUy;

public sealed class StatusRing : FrameworkElement
{
    private const double Thickness = 17;
    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(nameof(TrackBrush), typeof(Brush), typeof(StatusRing),
        new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

    public Brush TrackBrush
    {
        get => (Brush)GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }
    private IReadOnlyList<(int Count, Brush Fill)> segments = Array.Empty<(int, Brush)>();

    internal IReadOnlyList<(int Count, Brush Fill)> Segments
    {
        get => segments;
        set { segments = value; InvalidateVisual(); }
    }

    protected override void OnRender(DrawingContext drawing)
    {
        base.OnRender(drawing);
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var radius = Math.Max(0, Math.Min(center.X, center.Y) - 11);
        drawing.DrawEllipse(null, CreatePen(TrackBrush, Thickness), center, radius, radius);
        var visible = segments.Where(segment => segment.Count > 0).ToArray();
        var total = visible.Sum(segment => segment.Count);
        if (total == 0) return;
        if (visible.Length == 1)
        {
            drawing.DrawEllipse(null, CreatePen(visible[0].Fill, Thickness), center, radius, radius);
            return;
        }

        var angle = -90d;
        foreach (var (count, fill) in visible)
        {
            var sweep = 360d * count / total;
            var gap = Math.Min(2.3, sweep / 3);
            var arc = new StreamGeometry();
            using (var coordinates = arc.Open())
            {
                coordinates.BeginFigure(PointOnRing(center, radius, angle + gap / 2), false, false);
                coordinates.ArcTo(PointOnRing(center, radius, angle + sweep - gap / 2), new Size(radius, radius), 0,
                    sweep - gap > 180, SweepDirection.Clockwise, true, false);
            }
            arc.Freeze();
            drawing.DrawGeometry(null, CreatePen(fill, Thickness), arc);
            angle += sweep;
        }
    }

    private static Point PointOnRing(Point center, double radius, double degrees)
    {
        var angle = degrees * Math.PI / 180;
        return new Point(center.X + radius * Math.Cos(angle), center.Y + radius * Math.Sin(angle));
    }

    private static Pen CreatePen(Brush brush, double thickness)
    {
        var pen = new Pen(brush, thickness);
        pen.Freeze();
        return pen;
    }
}
