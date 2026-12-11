using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Optimizer.Core.Infrastructure;

namespace Optimizer.Infrastructure;

/// <summary>
/// 브랜드 로고를 앱에 포함된 SVG 경로로 그린다. 외부 요청은 하지 않는다.
/// 로고는 해당 프로그램을 식별하기 위한 용도로만 쓰고, 제휴를 암시하지 않는다.
/// </summary>
public static partial class BrandIcons
{
    private const int Size = 64;
    private const double SourceSize = 24.0;

    /// <summary>정리 대상 ID에 맞는 브랜드 아이콘. 없으면 null (첫 글자 아바타 사용).</summary>
    public static ImageSource? Create(string targetId)
    {
        var brand = BrandFor(targetId);
        if (brand is null || !Data.TryGetValue(brand, out var icon))
        {
            return null;
        }

        // Roblox 로고는 흰색이라 라이트 테마에서 보이지 않는다.
        var color = brand == "roblox" && ThemeManager.Current == "light"
            ? "#393B3D"
            : icon.Color;

        return Render(icon.Path, color);
    }

    /// <summary>정리 대상 ID → 브랜드 키.</summary>
    public static string? BrandFor(string targetId) => targetId switch
    {
        "chrome.cache" => "chrome",
        "firefox.cache" => "firefox",
        "cache.npm" => "npm",
        "cache.pip" => "python",
        "shader.nvidia" or "cache.nvidia" => "nvidia",
        "shader.amd" => "amd",
        "cache.roblox" or "cache.roblox.assets" => "roblox",
        "steam.appcache" or "steam.shadercache" => "steam",
        "discord.cache" => "discord",
        "cache.teamviewer.logs" => "teamviewer",
        _ => null
    };

    private static ImageSource? Render(string path, string color)
    {
        try
        {
            var geometry = Geometry.Parse(path);
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            brush.Freeze();

            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.PushTransform(new ScaleTransform(Size / SourceSize, Size / SourceSize));
                dc.DrawGeometry(brush, null, geometry);
                dc.Pop();
            }

            var bitmap = new RenderTargetBitmap(Size, Size, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex)
        {
            Log.Warn($"브랜드 아이콘을 그리지 못했습니다({color}): {ex.Message}");
            return null;
        }
    }
}
