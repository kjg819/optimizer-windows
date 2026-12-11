using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Optimizer.Infrastructure;

/// <summary>시스템 항목용 간단한 벡터 아이콘(Windows 로고, 업데이트).</summary>
public static class GlyphIcons
{
    private static readonly Brush White = Frozen(Colors.White);

    private static Brush Accent
    {
        get
        {
            if (System.Windows.Application.Current?.TryFindResource("AccentBrush") is SolidColorBrush resource)
            {
                return Frozen(resource.Color);
            }

            return Frozen(Color.FromRgb(0, 120, 215));
        }
    }

    public static ImageSource CreateWindowsUpdate() => Render(dc =>
    {
        dc.DrawEllipse(Accent, null, new Point(16, 16), 15, 15);

        var typeface = new Typeface(
            new FontFamily("Segoe MDL2 Assets"),
            FontStyles.Normal,
            FontWeights.Normal,
            FontStretches.Normal);

        var text = new FormattedText(
            "\uE895",
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            typeface,
            18,
            White,
            1.0);

        dc.DrawText(text, new Point((32 - text.Width) / 2, (32 - text.Height) / 2));
    });

    public static ImageSource CreateWindowsLogo() => Render(dc =>
    {
        dc.DrawRectangle(Accent, null, new Rect(4, 4, 11, 11));
        dc.DrawRectangle(Accent, null, new Rect(17, 4, 11, 11));
        dc.DrawRectangle(Accent, null, new Rect(4, 17, 11, 11));
        dc.DrawRectangle(Accent, null, new Rect(17, 17, 11, 11));
    });

    private static ImageSource Render(Action<DrawingContext> draw)
    {
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            draw(context);
        }

        var bitmap = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
