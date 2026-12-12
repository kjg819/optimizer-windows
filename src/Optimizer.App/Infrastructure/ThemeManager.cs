using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using Optimizer.Core.Infrastructure;

namespace Optimizer.Infrastructure;

/// <summary>
/// 다크·라이트 테마. 브러시 인스턴스의 색만 바꾸므로
/// StaticResource로 묶인 화면 전체가 즉시 따라온다.
/// </summary>
public static class ThemeManager
{
    private static readonly Dictionary<string, string> Dark = new(StringComparer.Ordinal)
    {
        ["BackgroundBrush"] = "#0F1117",
        ["SurfaceBrush"] = "#171A21",
        ["SurfaceAltBrush"] = "#1D212B",
        ["BorderBrush"] = "#262B36",
        ["TextBrush"] = "#E6E9EF",
        ["TextMutedBrush"] = "#8A93A6",
        ["AccentBrush"] = "#4C8DFF",
        ["AccentSoftBrush"] = "#1E2A44",
        ["SuccessBrush"] = "#3DDC97",
        ["WarningBrush"] = "#FFB020",
        ["DangerBrush"] = "#FF5C5C",
        ["TrackBrush"] = "#232733",
        ["ScrollThumbBrush"] = "#39404F",
        ["HoverBrush"] = "#1F242E",
        ["ChipAppliedBg"] = "#143026",
        ["ChipWarningBg"] = "#33280F",
        ["ChipDangerBg"] = "#331A1D",
        ["AvatarCacheBg"] = "#2A2038",
        ["AvatarCacheFg"] = "#C79BFF"
    };

    private static readonly Dictionary<string, string> Light = new(StringComparer.Ordinal)
    {
        ["BackgroundBrush"] = "#F4F6FA",
        ["SurfaceBrush"] = "#FFFFFF",
        ["SurfaceAltBrush"] = "#EEF1F6",
        ["BorderBrush"] = "#DDE2EA",
        ["TextBrush"] = "#1B2028",
        ["TextMutedBrush"] = "#5B6575",
        ["AccentBrush"] = "#2563EB",
        ["AccentSoftBrush"] = "#E4ECFD",
        ["SuccessBrush"] = "#0B8A5C",
        ["WarningBrush"] = "#A15C00",
        ["DangerBrush"] = "#C62828",
        ["TrackBrush"] = "#E3E7EF",
        ["ScrollThumbBrush"] = "#C3CAD6",
        ["HoverBrush"] = "#EDF0F5",
        ["ChipAppliedBg"] = "#E6F6EE",
        ["ChipWarningBg"] = "#FDF3DF",
        ["ChipDangerBg"] = "#FDE8E8",
        ["AvatarCacheBg"] = "#F1E9FE",
        ["AvatarCacheFg"] = "#7C3AED"
    };

    /// <summary>실제로 적용된 테마 ("dark" 또는 "light").</summary>
    public static string Current { get; private set; } = "dark";

    /// <summary>테마가 바뀐 뒤 브러시를 다시 그려야 하는 화면에 알린다.</summary>
    public static event EventHandler? ThemeChanged;

    private static string _requestedMode = "dark";
    private static bool _watchingSystem;

    /// <summary>"dark" · "light" · "system" 중 하나를 적용한다.</summary>
    public static void Apply(string? mode)
    {
        _requestedMode = mode ?? "dark";
        WatchSystemTheme();

        var resolved = Resolve(_requestedMode);
        var palette = resolved == "light" ? Light : Dark;
        var app = Application.Current;

        if (app is null)
        {
            Current = resolved;
            ThemeChanged?.Invoke(null, EventArgs.Empty);
            return;
        }

        foreach (var (key, hex) in palette)
        {
            // DynamicResource 참조는 리소스가 교체되면 즉시 갱신된다.
            app.Resources[key] = new SolidColorBrush(Parse(hex));
        }

        Current = resolved;
        ThemeChanged?.Invoke(null, EventArgs.Empty);
        Log.Info($"테마 적용: {resolved} (요청: {mode ?? "dark"})");
    }

    private static void WatchSystemTheme()
    {
        if (_watchingSystem)
        {
            return;
        }

        _watchingSystem = true;

        try
        {
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        }
        catch (Exception ex)
        {
            // 서비스/비대화형 세션에서는 시스템 이벤트를 구독할 수 없다.
            Log.Warn($"시스템 테마 감시를 시작하지 못했습니다: {ex.Message}");
        }
    }

    private static void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (!string.Equals(_requestedMode, "system", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var app = Application.Current;
        if (app is null)
        {
            return;
        }

        // 시스템 이벤트는 별도 스레드에서 오므로 UI 스레드로 넘긴다.
        app.Dispatcher.BeginInvoke(() => Apply("system"));
    }

    /// <summary>요청 값을 실제 테마로 해석한다. "system"이면 Windows 앱 테마를 따른다.</summary>
    public static string Resolve(string? mode) => mode?.Trim().ToLowerInvariant() switch
    {
        "light" => "light",
        "system" => IsSystemLight() ? "light" : "dark",
        _ => "dark"
    };

    private static bool IsSystemLight()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");

            return key?.GetValue("AppsUseLightTheme") is int value && value != 0;
        }
        catch
        {
            return false;
        }
    }

    private static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);
}
