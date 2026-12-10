namespace Optimizer.Core.Infrastructure;

/// <summary>
/// 모니터 작업 영역에서 "너무 크지도 작지도 않은" 창 크기를 계산한다.
/// 전체 화면이 아니라 작업 영역의 85%, 최대 1920×1200을 권장한다.
/// </summary>
public static class WindowSizeAdvisor
{
    public const double WidthRatio = 0.85;
    public const double HeightRatio = 0.85;
    public const double MaxWidth = 1920;
    public const double MaxHeight = 1200;

    public static (double Width, double Height) Recommend(
        double workWidth,
        double workHeight,
        double minWidth = 1024,
        double minHeight = 480)
    {
        if (workWidth <= 0)
        {
            workWidth = minWidth;
        }

        if (workHeight <= 0)
        {
            workHeight = minHeight;
        }

        var maxWidth = Math.Max(minWidth, Math.Min(MaxWidth, workWidth));
        var maxHeight = Math.Max(minHeight, Math.Min(MaxHeight, workHeight));

        var width = Math.Round(Math.Clamp(workWidth * WidthRatio, minWidth, maxWidth));
        var height = Math.Round(Math.Clamp(workHeight * HeightRatio, minHeight, maxHeight));

        return (width, height);
    }
}
