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

                // 축소 후에도 제목 표시줄·아래 버튼이 화면 안에 남도록 위치를 보정한다.
                if (!double.IsNaN(window.Left) && !double.IsNaN(window.Top))
                {
                    if (window.Left < work.Left)
                    {
                        window.Left = work.Left;
                    }

                    if (window.Top < work.Top)
                    {
                        window.Top = work.Top;
                    }

                    if (window.Left + window.Width > work.Right)
                    {
                        window.Left = Math.Max(work.Left, work.Right - window.Width);
                    }

                    if (window.Top + window.Height > work.Bottom)
                    {
                        window.Top = Math.Max(work.Top, work.Bottom - window.Height);
                    }
                }
            }
        }
        catch
        {
            // 크기 조정 실패는 창 표시를 막지 않는다.
        }
    }
}
