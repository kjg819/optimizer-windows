using System.Windows;

namespace Optimizer.Infrastructure;

/// <summary>
/// 앱 전체 글자 크기를 런타임에 조절한다.
/// Themes/FontSizes.xaml 의 DynamicResource 값들을 배율에 맞게 갱신한다.
/// </summary>
internal static class FontScale
{
    private static readonly (string Key, double BaseSize)[] Sizes =
    {
        ("FontSize10", 10),
        ("FontSize10_5", 10.5),
        ("FontSize11", 11),
        ("FontSize11_5", 11.5),
        ("FontSize12", 12),
        ("FontSize12_5", 12.5),
        ("FontSize13", 13),
        ("FontSize13_5", 13.5),
        ("FontSize14", 14),
        ("FontSize15", 15),
        ("FontSize16", 16),
        ("FontSize17", 17),
        ("FontSize18", 18),
        ("FontSize20", 20),
        ("FontSize21", 21),
        ("FontSize24", 24),
        ("FontSize26", 26)
    };

    public static double Factor { get; private set; } = 1.0;

    public static void Apply(string? preset)
    {
        Factor = preset?.Trim().ToLowerInvariant() switch
        {
            "small" => 0.9,
            "large" => 1.1,
            "xlarge" => 1.2,
            _ => 1.0
        };

        var application = Application.Current;
        if (application is null)
        {
            return;
        }

        foreach (var (key, baseSize) in Sizes)
        {
            application.Resources[key] = Math.Round(baseSize * Factor, 1);
        }
    }
}
