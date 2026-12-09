using System.Windows;
using System.Windows.Media;

namespace Optimizer.Controls;

/// <summary>0~100 값을 그리는 간단한 라인 차트.</summary>
public sealed class Sparkline : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(IEnumerable<double>), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(Sparkline),
        new FrameworkPropertyMetadata(Brushes.DodgerBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(Sparkline),
        new FrameworkPropertyMetadata(100d, FrameworkPropertyMetadataOptions.AffectsRender));

    public IEnumerable<double>? Values
    {
        get => (IEnumerable<double>?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public Brush Stroke
    {
        get => (Brush)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public Brush? Fill
    {
        get => (Brush?)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var values = Values?.ToArray();
        if (values is null || values.Length < 2 || ActualWidth <= 1 || ActualHeight <= 1)
        {
            return;
        }

        var max = Maximum <= 0 ? 100 : Maximum;
        var stepX = ActualWidth / (values.Length - 1);
        var points = new Point[values.Length];

        for (var i = 0; i < values.Length; i++)
        {
            var ratio = Math.Clamp(values[i] / max, 0, 1);
            points[i] = new Point(i * stepX, ActualHeight - ratio * ActualHeight);
        }

        var line = new StreamGeometry();
        using (var ctx = line.Open())
        {
            ctx.BeginFigure(points[0], false, false);
            for (var i = 1; i < points.Length; i++)
            {
                ctx.LineTo(points[i], true, false);
            }
        }

        line.Freeze();

        if (Fill is not null)
        {
            var area = new StreamGeometry();
            using (var ctx = area.Open())
            {
                ctx.BeginFigure(new Point(0, ActualHeight), true, true);
                foreach (var point in points)
                {
                    ctx.LineTo(point, true, false);
                }

                ctx.LineTo(new Point(ActualWidth, ActualHeight), true, false);
            }

            area.Freeze();
            dc.DrawGeometry(Fill, null, area);
        }

        dc.DrawGeometry(null, new Pen(Stroke, 1.6), line);
    }
}
