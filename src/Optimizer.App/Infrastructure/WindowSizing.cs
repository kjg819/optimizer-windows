using System.Windows;
using Optimizer.Views;

namespace Optimizer.Infrastructure;

/// <summary>대화상자 크기를 현재 모니터 작업 영역 안으로 제한한다.</summary>
public static class WindowSizing
{
    private const double Margin = 24;

    /// <summary>창 크기를 작업 영역 안으로 제한한다. (순수 계산)</summary>
    public static (double Width, double Height) Clamp(
        double width,
        double height,
        double workWidth,
        double workHeight)
    {
        var maxWidth = Math.Max(640, workWidth - Margin);
        var maxHeight = Math.Max(420, workHeight - Margin);
        return (Math.Min(width, maxWidth), Math.Min(height, maxHeight));
    }

    public static void Fit(Window window)
    {
        if (window is MainWindow)
        {
            return;
        }

        try
        {
            var work = MonitorLayout.Get(window).WorkArea;
            var (maxWidth, maxHeight) = Clamp(window.Width, window.Height, work.Width, work.Height);

            window.MaxWidth = Math.Max(640, work.Width - Margin);
            window.MaxHeight = Math.Max(420, work.Height - Margin);

            if (window.SizeToContent == SizeToContent.Manual)
            {
                if (window.Width > maxWidth)
                {
                    window.Width = maxWidth;
                }

                if (window.Height > maxHeight)
                {
                    window.Height = maxHeight;
                }
            }
        }
        catch
        {
            // 크기 조정 실패는 창 표시를 막지 않는다.
        }
    }
}
