using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Updates;
using Optimizer.Infrastructure;

namespace Optimizer.Views;

public partial class SettingsDialog : Window
{
    private const string RepoUrl = "https://github.com/kjg819/optimizer-windows";
    private const string ReleasesUrl = RepoUrl + "/releases/latest";
    private const string NoticesUrl = RepoUrl + "/blob/main/THIRD-PARTY-NOTICES.md";

    private readonly MainWindow? _owner;
    private readonly UpdateService _updateService = new();
    private AppSettings _settings;
    private UpdateInfo? _availableUpdate;
    private bool _loading;

    public SettingsDialog(MainWindow? owner = null)
    {
        InitializeComponent();

        _owner = owner;
        _settings = AppSettings.Load();

        if (owner is null)
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        DataPathText.Text = AppPaths.Root;
        VersionValue.Text = "v" + (Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "?");
        BuildValue.Text = FormatBuild();
        BuildValue.ToolTip = FormatBuild(full: true);
        UpdateStatusText.Text = $"현재 {VersionValue.Text} · 확인 전";

        SectionList.SelectedIndex = 0;
        LoadControls();
        RefreshLogStats();
        RefreshWindowSize();

        if (_owner?.AvailableUpdate is { } available)
        {
            ApplyUpdateStatus(available);
        }
    }

    /// <summary>개발/검증용: 표시할 탭을 고른다.</summary>
    public void SelectSection(int index) => SectionList.SelectedIndex = Math.Clamp(index, 0, 2);

    private void LoadControls()
    {
        _loading = true;
        UpdateStartChips();
        UpdateStartSizeChips();
        UpdateFontScaleChips();
        UpdateThemeChips();
        UpdateDashboardLiveChips();
        UpdateRememberPositionChips();
        UpdateCheckForUpdatesChips();
        UpdateLogChips();
        _loading = false;
    }

    private void SectionList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (GeneralPanel is null || LogPanel is null || AboutPanel is null)
        {
            return;
        }

        var index = SectionList.SelectedIndex;
        GeneralPanel.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
        LogPanel.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
        AboutPanel.Visibility = index == 2 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void StartLast_Click(object sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        _settings.StartPage = "last";
        AppSettings.Update(settings => settings.StartPage = "last");
        UpdateStartChips();
        StatusText.Text = "시작 화면을 마지막 페이지로 설정했습니다.";
    }

    private void StartDashboard_Click(object sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        _settings.StartPage = "dashboard";
        AppSettings.Update(settings => settings.StartPage = "dashboard");
        UpdateStartChips();
        StatusText.Text = "시작 화면을 대시보드로 설정했습니다.";
    }

    private void UpdateStartChips()
    {
        var dashboard = string.Equals(_settings.StartPage, "dashboard", StringComparison.OrdinalIgnoreCase);
        SetChip(StartLastButton, !dashboard);
        SetChip(StartDashboardButton, dashboard);
    }

    private void StartSizeLast_Click(object sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        _settings.StartSize = "last";
        AppSettings.Update(settings => settings.StartSize = "last");
        UpdateStartSizeChips();
        StatusText.Text = "시작 크기를 마지막 크기로 설정했습니다.";
    }

    private void StartSizeMonitor_Click(object sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        _settings.StartSize = "monitor";
        AppSettings.Update(settings => settings.StartSize = "monitor");
        UpdateStartSizeChips();
        StatusText.Text = "시작 크기를 자동(권장 크기)으로 설정했습니다. 다음 실행부터 적용됩니다.";
    }

    private void UpdateStartSizeChips()
    {
        var monitor = string.Equals(_settings.StartSize, "monitor", StringComparison.OrdinalIgnoreCase);
        SetChip(StartSizeLastButton, !monitor);
        SetChip(StartSizeMonitorButton, monitor);
    }

    private void RememberPositionYes_Click(object sender, RoutedEventArgs e) => SetRememberPosition(true);

    private void RememberPositionNo_Click(object sender, RoutedEventArgs e) => SetRememberPosition(false);

    private void SetRememberPosition(bool remember)
    {
        if (_loading)
        {
            return;
        }

        _settings.RememberWindowPosition = remember;

        AppSettings.Update(settings =>
        {
            settings.RememberWindowPosition = remember;

            if (remember && _owner is not null)
            {
                var bounds = _owner.WindowState == WindowState.Normal
                    ? new Rect(_owner.Left, _owner.Top, _owner.Width, _owner.Height)
                    : _owner.RestoreBounds;

                settings.WindowLeft = bounds.Left;
                settings.WindowTop = bounds.Top;
            }
            else if (!remember)
            {
                settings.WindowLeft = null;
                settings.WindowTop = null;
            }
        });

        UpdateRememberPositionChips();
        StatusText.Text = remember
            ? "창 위치를 기억합니다."
            : "창 위치를 기억하지 않습니다. 다음 실행 시 화면 가운데에 엽니다.";
    }

    private void UpdateRememberPositionChips()
    {
        SetChip(RememberPositionYesButton, _settings.RememberWindowPosition);
        SetChip(RememberPositionNoButton, !_settings.RememberWindowPosition);
    }

    private void ResetWindowPosition_Click(object sender, RoutedEventArgs e)
    {
        _owner?.CenterOnMonitor();

        AppSettings.Update(settings =>
        {
            settings.WindowLeft = null;
            settings.WindowTop = null;
        });

        _settings = AppSettings.Load();
        UpdateRememberPositionChips();
        StatusText.Text = "창 위치를 초기화했습니다.";
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdatesButton.IsEnabled = false;
        UpdateStatusText.Text = "업데이트 확인 중…";

        try
        {
            var result = await _updateService.CheckAsync(force: true);

            if (result.Update is { } update)
            {
                ApplyUpdateStatus(update);
                StatusText.Text = $"새 버전 v{update.Version}이 있습니다.";
            }
            else if (result.Error is not null)
            {
                UpdateStatusText.Text = result.Error;
                StatusText.Text = result.Error;
            }
            else
            {
                ApplyUpdateStatus(null);
                StatusText.Text = "최신 버전입니다.";
            }
        }
        finally
        {
            CheckUpdatesButton.IsEnabled = true;
        }
    }

    private void OpenAvailableUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_availableUpdate is { } update)
        {
            if (!UpdateService.IsTrustedReleaseUrl(update.ReleaseUrl))
            {
                Log.Warn($"신뢰할 수 없는 업데이트 링크: {update.ReleaseUrl}");
                StatusText.Text = "업데이트 링크를 열지 못했습니다.";
                return;
            }

            OpenUrl(update.ReleaseUrl);
        }
    }

    private void CheckUpdatesYes_Click(object sender, RoutedEventArgs e) => SetCheckForUpdates(true);

    private void CheckUpdatesNo_Click(object sender, RoutedEventArgs e) => SetCheckForUpdates(false);

    private void SetCheckForUpdates(bool enabled)
    {
        if (_loading)
        {
            return;
        }

        _settings.CheckForUpdates = enabled;
        AppSettings.Update(settings => settings.CheckForUpdates = enabled);
        UpdateCheckForUpdatesChips();
        StatusText.Text = enabled
            ? "시작할 때 새 버전을 확인합니다."
            : "시작할 때 새 버전을 확인하지 않습니다.";
    }

    private void UpdateCheckForUpdatesChips()
    {
        SetChip(CheckUpdatesYesButton, _settings.CheckForUpdates);
        SetChip(CheckUpdatesNoButton, !_settings.CheckForUpdates);
    }

    private void ApplyUpdateStatus(UpdateInfo? update)
    {
        _availableUpdate = update;
        UpdateStatusText.Text = update is null
            ? "최신 버전입니다."
            : $"새 버전 v{update.Version}이 있습니다.";
        OpenUpdateButton.Visibility = update is null
            ? Visibility.Collapsed
            : Visibility.Visible;

        _owner?.SetAvailableUpdate(update);
    }

    private void ThemeDark_Click(object sender, RoutedEventArgs e) => SetTheme("dark");
    private void ThemeLight_Click(object sender, RoutedEventArgs e) => SetTheme("light");

    private void ThemeSystem_Click(object sender, RoutedEventArgs e) => SetTheme("system");

    private void SetTheme(string value)
    {
        if (_loading)
        {
            return;
        }

        _settings.Theme = value;
        AppSettings.Update(settings => settings.Theme = value);
        ThemeManager.Apply(value);
        UpdateThemeChips();

        StatusText.Text = value switch
        {
            "light" => "라이트 테마를 적용했습니다.",
            "system" => $"시스템 설정에 따라 {(ThemeManager.Current == "light" ? "라이트" : "다크")} 테마를 적용했습니다.",
            _ => "다크 테마를 적용했습니다."
        };
    }

    private void UpdateThemeChips()
    {
        SetChip(ThemeDarkButton, _settings.Theme == "dark");
        SetChip(ThemeLightButton, _settings.Theme == "light");
        SetChip(ThemeSystemButton, _settings.Theme == "system");
    }

    private void DashboardLiveOn_Click(object sender, RoutedEventArgs e) => SetDashboardLiveUpdates(true);

    private void DashboardLiveOff_Click(object sender, RoutedEventArgs e) => SetDashboardLiveUpdates(false);

    private void SetDashboardLiveUpdates(bool enabled)
    {
        if (_loading)
        {
            return;
        }

        _settings.DashboardLiveUpdates = enabled;
        AppSettings.Update(settings => settings.DashboardLiveUpdates = enabled);
        UpdateDashboardLiveChips();

        // 열려 있는 대시보드에 즉시 반영한다.
        _owner?.RefreshDashboardLiveUpdates();

        StatusText.Text = enabled
            ? "대시보드 실시간 갱신을 켰습니다."
            : "대시보드 실시간 갱신을 껐습니다. 페이지에 들어갈 때 한 번만 갱신합니다.";
    }

    private void UpdateDashboardLiveChips()
    {
        SetChip(DashboardLiveOnButton, _settings.DashboardLiveUpdates);
        SetChip(DashboardLiveOffButton, !_settings.DashboardLiveUpdates);
    }

    private void FontSmall_Click(object sender, RoutedEventArgs e) => SetFontScale("small");
    private void FontNormal_Click(object sender, RoutedEventArgs e) => SetFontScale("normal");

    private void FontLarge_Click(object sender, RoutedEventArgs e) => SetFontScale("large");

    private void FontXLarge_Click(object sender, RoutedEventArgs e) => SetFontScale("xlarge");

    private void SetFontScale(string value)
    {
        if (_loading)
        {
            return;
        }

        _settings.FontScale = value;
        AppSettings.Update(settings => settings.FontScale = value);
        FontScale.Apply(value);
        UpdateFontScaleChips();
        StatusText.Text = value switch
        {
            "small" => "글자 크기를 작게로 변경했습니다.",
            "large" => "글자 크기를 크게로 변경했습니다.",
            "xlarge" => "글자 크기를 아주 크게로 변경했습니다.",
            _ => "글자 크기를 보통으로 변경했습니다."
        };
    }

    private void UpdateFontScaleChips()
    {
        var scale = _settings.FontScale;
        SetChip(FontSmallButton, scale == "small");
        SetChip(FontNormalButton, scale == "normal");
        SetChip(FontLargeButton, scale == "large");
        SetChip(FontXLargeButton, scale == "xlarge");
    }

    private void LogDays_Click(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not Button { Tag: string tag } ||
            !int.TryParse(tag, out var days))
        {
            return;
        }

        _settings.LogRetentionDays = days;
        SaveLogPolicy();
    }

    private void LogSize_Click(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not Button { Tag: string tag } ||
            !int.TryParse(tag, out var megabytes))
        {
            return;
        }

        _settings.LogMaxBytes = megabytes * 1024L * 1024L;
        SaveLogPolicy();
    }

    private void SaveLogPolicy()
    {
        AppSettings.Update(settings =>
        {
            settings.LogRetentionDays = _settings.LogRetentionDays;
            settings.LogMaxBytes = _settings.LogMaxBytes;
        });

        Log.CleanupOldLogs(_settings.LogRetentionDays, _settings.LogMaxBytes);
        UpdateLogChips();
        RefreshLogStats();
        StatusText.Text = "로그 보관 설정을 적용했습니다.";
    }

    private void UpdateLogChips()
    {
        var days = _settings.LogRetentionDays;
        SetChip(Days3Button, days <= 3);
        SetChip(Days7Button, days > 3 && days <= 7);
        SetChip(Days14Button, days > 7 && days <= 14);
        SetChip(Days30Button, days > 14);

        var megabytes = _settings.LogMaxBytes / (1024 * 1024);
        SetChip(Size2Button, megabytes <= 2);
        SetChip(Size5Button, megabytes > 2 && megabytes <= 5);
        SetChip(Size10Button, megabytes > 5 && megabytes <= 10);
        SetChip(Size20Button, megabytes > 10);
    }

    private void RefreshLogStats()
    {
        try
        {
            var directory = AppPaths.Logs;
            if (!Directory.Exists(directory))
            {
                LogStatsText.Text = "저장된 로그가 없습니다.";
                return;
            }

            var files = Directory.GetFiles(directory, "*.log");
            long bytes = 0;

            foreach (var file in files)
            {
                try
                {
                    bytes += new FileInfo(file).Length;
                }
                catch
                {
                    // 사용 중인 파일은 크기 계산에서 건너뛴다.
                }
            }

            LogStatsText.Text = files.Length == 0
                ? "저장된 로그가 없습니다."
                : $"현재 {Format.Bytes(bytes)} · {files.Length:N0}개 파일";
        }
        catch (Exception ex)
        {
            Log.Warn($"로그 크기 확인 실패: {ex.Message}");
            LogStatsText.Text = "로그 크기를 확인하지 못했습니다.";
        }
    }

    private void CleanNow_Click(object sender, RoutedEventArgs e)
    {
        Log.CleanupOldLogs(_settings.LogRetentionDays, _settings.LogMaxBytes);
        RefreshLogStats();
        StatusText.Text = "오래된 로그를 정리했습니다.";
    }

    private void WindowSizePreset_Click(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not Button { Tag: string tag })
        {
            return;
        }

        double width;
        double height;

        if (string.Equals(tag, "fit", StringComparison.OrdinalIgnoreCase))
        {
            if (_owner is not null)
            {
                _owner.ApplyRecommendedWindowSize();
                width = _owner.Width;
                height = _owner.Height;
            }
            else
            {
                var monitor = MonitorLayout.Get(this);
                var recommended = WindowSizeAdvisor.Recommend(
                    monitor.WorkArea.Width, monitor.WorkArea.Height, 1024, 480);
                width = recommended.Width;
                height = recommended.Height;
            }
        }
        else
        {
            var parts = tag.Split(',');
            if (parts.Length != 2 ||
                !double.TryParse(parts[0], out width) ||
                !double.TryParse(parts[1], out height))
            {
                return;
            }

            _owner?.ApplyWindowSize(width, height);
        }

        if (_owner is not null)
        {
            width = _owner.Width;
            height = _owner.Height;
        }

        _settings.WindowWidth = width;
        _settings.WindowHeight = height;
        _settings.Maximized = false;

        AppSettings.Update(settings =>
        {
            settings.WindowWidth = width;
            settings.WindowHeight = height;
            settings.Maximized = false;
        });

        RefreshWindowSize();
        StatusText.Text = $"창 크기를 {width:0} × {height:0}로 설정했습니다.";
    }

    private void RefreshWindowSize()
    {
        Window window = _owner is not null ? _owner : this;
        var monitor = MonitorLayout.Get(window);
        var maximized = _owner is { WindowState: WindowState.Maximized };
        var work = monitor.WorkArea;

        var width = maximized ? work.Width : _owner?.Width ?? _settings.WindowWidth;
        var height = maximized ? work.Height : _owner?.Height ?? _settings.WindowHeight;

        WindowSizeText.Text = $"현재 {width:0} × {height:0}";
        MonitorText.Text = $"감지된 모니터: {monitor.PixelWidth:N0} × {monitor.PixelHeight:N0} · " +
                           $"작업 영역 {work.Width:0} × {work.Height:0}";

        var recommended = WindowSizeAdvisor.Recommend(
            work.Width, work.Height, _owner?.MinWidth ?? 1024, _owner?.MinHeight ?? 480);
        RecommendedText.Text = $"자동 권장 크기: {recommended.Width:0} × {recommended.Height:0}";

        SetChip(PresetMinimumButton, Near(width, 1024) && Near(height, 480));
        SetChip(PresetDefaultButton, Near(width, 1240) && Near(height, 780));
        SetChip(PresetWideButton, Near(width, 1440) && Near(height, 900));
        SetChip(PresetFitButton, Near(width, recommended.Width) && Near(height, recommended.Height));
    }

    private static bool Near(double value, double expected) => Math.Abs(value - expected) < 2;

    private void ResetSettings_Click(object sender, RoutedEventArgs e)
    {
        var confirm = new ConfirmDialog(
            "설정 초기화",
            "모든 설정을 기본값으로 되돌립니다.",
            "창 크기·시작 화면·로그 보관 설정이 초기화됩니다.",
            danger: true,
            yesText: "초기화")
        {
            Owner = this
        };

        if (confirm.ShowDialog() != true)
        {
            return;
        }

        new AppSettings().Save();
        _settings = AppSettings.Load();
        FontScale.Apply(_settings.FontScale);
        ThemeManager.Apply(_settings.Theme);
        _owner?.RefreshDashboardLiveUpdates();
        LoadControls();
        RefreshLogStats();
        RefreshWindowSize();
        StatusText.Text = "설정을 초기화했습니다.";
    }

    private void OpenLogFolder_Click(object sender, RoutedEventArgs e) => OpenFolder(AppPaths.Logs);

    private void OpenDataFolder_Click(object sender, RoutedEventArgs e) => OpenFolder(AppPaths.Root);

    private void OpenSettingsFile_Click(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(AppPaths.SettingsFile))
        {
            OpenFolder(AppPaths.Root);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{AppPaths.SettingsFile}\"")
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Log.Warn($"설정 파일 위치 열기 실패: {ex.Message}");
            StatusText.Text = "설정 파일 위치를 열지 못했습니다.";
        }
    }

    private void OpenRepo_Click(object sender, RoutedEventArgs e) => OpenUrl(RepoUrl);

    private void OpenReleases_Click(object sender, RoutedEventArgs e) => OpenUrl(ReleasesUrl);

    private void OpenNotices_Click(object sender, RoutedEventArgs e) => OpenUrl(NoticesUrl);

    private void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Warn($"폴더 열기 실패({path}): {ex.Message}");
            StatusText.Text = "폴더를 열지 못했습니다.";
        }
    }

    private void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Warn($"링크 열기 실패({url}): {ex.Message}");
            StatusText.Text = "링크를 열지 못했습니다.";
        }
    }

    private static void SetChip(Button button, bool selected)
    {
        button.Background = selected
            ? (Brush)button.FindResource("AccentSoftBrush")
            : Brushes.Transparent;
        button.Foreground = selected
            ? (Brush)button.FindResource("AccentBrush")
            : (Brush)button.FindResource("TextBrush");
        button.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
    }

    private static string FormatBuild(bool full = false)
    {
        var informational = Assembly.GetEntryAssembly()?
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;

        if (string.IsNullOrWhiteSpace(informational))
        {
            return "로컬 빌드";
        }

        var plus = informational.IndexOf('+');
        if (plus < 0 || plus == informational.Length - 1)
        {
            return informational;
        }

        var hash = informational[(plus + 1)..];
        return full || hash.Length <= 12 ? hash : hash[..12];
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
        }
    }
}
