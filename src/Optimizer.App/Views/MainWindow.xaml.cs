using System.ComponentModel;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Updates;
using Optimizer.Infrastructure;
using Optimizer.ViewModels;

namespace Optimizer.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new();
    private readonly AppSettings _settings;
    private readonly UpdateService _updates = new();
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(1.6) };
    private static readonly string[] FontScalePresets = { "small", "normal", "large", "xlarge" };
    private UpdateInfo? _availableUpdate;
    private bool _restorePositionOnLoad;
    private bool _fitOnLoad;

    public MainWindow()
    {
        _settings = AppSettings.Load();

        InitializeComponent();
        DataContext = _viewModel;
        StateChanged += (_, _) =>
        {
            UpdateChrome();

            if (WindowState == WindowState.Normal)
            {
                EnsureVisibleOnMonitor();
            }
        };
        UpdateChrome();

        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            Toast.Visibility = Visibility.Collapsed;
        };

        SystemParameters.StaticPropertyChanged += OnSystemParametersChanged;
        Closed += OnClosed;
        SizeChanged += (_, _) => ApplyCompactLayout();

        ApplySettings();

        _viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.CurrentView))
            {
                PageScroll.ScrollToTop();
            }
        };

        Closing += OnClosing;
        Loaded += OnLoaded;
    }

    /// <summary>미리보기 렌더링 시 설정을 저장하지 않는다.</summary>
    public bool SuppressSettingsSave { get; set; }

    /// <summary>개발/검증용: 사이드바 키로 페이지를 선택한다.</summary>
    public bool SelectPage(string key) => _viewModel.SelectByKey(key);

    /// <summary>개발/검증용: 현재 페이지가 지원하면 스캔 작업을 실행한다.</summary>
    public Task? ScanCurrentViewAsync() => _viewModel.CurrentView switch
    {
        CleanupView cleanup => cleanup.ScanNowAsync(),
        ChecksView checks => checks.RunNowAsync(),
        _ => null
    };

    /// <summary>개발/검증용: 페이지 스크롤 위치를 이동한다.</summary>
    public void ScrollPage(double offset) => PageScroll.ScrollToVerticalOffset(offset);

    /// <summary>개발/검증용: 현재 페이지의 검색어를 지정한다.</summary>
    public void ApplySearch(string query)
    {
        switch (_viewModel.CurrentView)
        {
            case FrameworkElement { DataContext: CleanupViewModel cleanup }:
                cleanup.SearchText = query;
                break;
            case FrameworkElement { DataContext: ChecksViewModel checks }:
                checks.SearchText = query;
                break;
        }
    }

    /// <summary>좁은 화면에서는 사이드바·여백을 줄여 본문 공간을 확보한다.</summary>
    private void ApplyCompactLayout()
    {
        if (ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        var compact = ActualWidth < 1180 || ActualHeight < 720;
        SidebarColumn.Width = new GridLength(compact ? 190 : 220);
        PageContent.Margin = compact
            ? new Thickness(18, 14, 14, 18)
            : new Thickness(28, 22, 22, 28);
    }

    /// <summary>지정한 크기로 창을 조정한다. 화면 작업 영역을 넘지 않게 한다.</summary>
    public void ApplyWindowSize(double width, double height)
    {
        var work = MonitorLayout.Get(this).WorkArea;
        ApplyWindowSize(width, height, work);
    }

    private void ApplyWindowSize(double width, double height, Rect work)
    {
        WindowState = WindowState.Normal;

        var maxWidth = Math.Max(MinWidth, work.Width);
        var maxHeight = Math.Max(MinHeight, work.Height);
        var actualWidth = Math.Clamp(width, MinWidth, maxWidth);
        var actualHeight = Math.Clamp(height, MinHeight, maxHeight);

        Width = actualWidth;
        Height = actualHeight;
        Left = work.Left + Math.Max(0, (work.Width - actualWidth) / 2);
        Top = work.Top + Math.Max(0, (work.Height - actualHeight) / 2);
    }

    /// <summary>모니터 작업 영역에서 권장 크기를 계산해 적용한다.</summary>
    public void ApplyRecommendedWindowSize()
    {
        var work = MonitorLayout.Get(this).WorkArea;
        var (width, height) = WindowSizeAdvisor.Recommend(work.Width, work.Height, MinWidth, MinHeight);
        ApplyWindowSize(width, height, work);
    }

    /// <summary>설정 창에서 창 크기를 기본값으로 되돌릴 때 사용한다.</summary>
    public void ResetWindowSize() => ApplyWindowSize(1240, 780);

    private void SettingsButton_Click(object sender, RoutedEventArgs e) => OpenSettings();

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F1)
        {
            e.Handled = true;
            new ShortcutsDialog { Owner = this }.ShowDialog();
            return;
        }

        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0)
        {
            return;
        }

        // Ctrl+1 ~ Ctrl+7: 왼쪽 메뉴 순서대로 이동
        if (e.Key is >= Key.D1 and <= Key.D7)
        {
            e.Handled = true;
            NavigateTo(e.Key - Key.D1);
            return;
        }

        if (e.Key is >= Key.NumPad1 and <= Key.NumPad7)
        {
            e.Handled = true;
            NavigateTo(e.Key - Key.NumPad1);
            return;
        }

        switch (e.Key)
        {
            case Key.OemComma:
                e.Handled = true;
                OpenSettings();
                break;

            case Key.OemPlus:
            case Key.Add:
                e.Handled = true;
                ChangeFontScale(1);
                break;

            case Key.OemMinus:
            case Key.Subtract:
                e.Handled = true;
                ChangeFontScale(-1);
                break;

            case Key.D0:
            case Key.NumPad0:
                e.Handled = true;
                ApplyFontScale("normal");
                break;
        }
    }

    private void NavigateTo(int index)
    {
        var items = _viewModel.NavItems;
        if (index < 0 || index >= items.Count)
        {
            return;
        }

        _viewModel.SelectedNav = items[index];
        ShowToast($"{items[index].Title}  ·  Ctrl+{index + 1}");
    }

    private void ChangeFontScale(int direction)
    {
        var current = AppSettings.Load().FontScale;
        var index = Array.IndexOf(FontScalePresets, current);
        if (index < 0)
        {
            index = 1;
        }

        var next = Math.Clamp(index + direction, 0, FontScalePresets.Length - 1);
        ApplyFontScale(FontScalePresets[next]);
    }

    private void ApplyFontScale(string preset)
    {
        FontScale.Apply(preset);
        AppSettings.Update(settings => settings.FontScale = preset);
        ShowToast($"글자 크기: {FontScaleLabel(preset)}");
    }

    private static string FontScaleLabel(string preset) => preset switch
    {
        "small" => "작게",
        "large" => "크게",
        "xlarge" => "아주 크게",
        _ => "보통"
    };

    private void ShowToast(string message)
    {
        ToastText.Text = message;
        Toast.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void OpenSettings()
    {
        new SettingsDialog(this)
        {
            Owner = this
        }.ShowDialog();
    }

    private void ApplySettings()
    {
        // 작은 화면(높은 배율)에서 창이 화면 밖으로 나가지 않도록 작업 영역에 맞춘다.
        var work = MonitorLayout.Get(this).WorkArea;
        var maxWidth = Math.Max(MinWidth, work.Width);
        var maxHeight = Math.Max(MinHeight, work.Height);

        Width = Math.Clamp(_settings.WindowWidth, MinWidth, maxWidth);
        Height = Math.Clamp(_settings.WindowHeight, MinHeight, maxHeight);

        if (_settings.RememberWindowPosition &&
            _settings.WindowLeft is double left &&
            _settings.WindowTop is double top)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = left;
            Top = top;
            _restorePositionOnLoad = !_settings.Maximized;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        if (!_settings.Maximized &&
            string.Equals(_settings.StartSize, "monitor", StringComparison.OrdinalIgnoreCase))
        {
            _fitOnLoad = true;
        }

        if (!string.IsNullOrWhiteSpace(_settings.LastPage))
        {
            var startPage = string.Equals(_settings.StartPage, "dashboard", StringComparison.OrdinalIgnoreCase)
                ? "dashboard"
                : _settings.LastPage;

            if (!string.IsNullOrWhiteSpace(startPage))
            {
                SelectPage(startPage);
            }
        }

        if (_settings.Maximized)
        {
            WindowState = WindowState.Maximized;
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (SuppressSettingsSave)
        {
            return;
        }

        if (_fitOnLoad)
        {
            if (_restorePositionOnLoad)
            {
                var work = MonitorLayout.Get(this).WorkArea;
                var (width, height) =
                    WindowSizeAdvisor.Recommend(work.Width, work.Height, MinWidth, MinHeight);
                Width = width;
                Height = height;
                EnsureVisibleOnMonitor();
            }
            else
            {
                ApplyRecommendedWindowSize();
            }
        }
        else if (_restorePositionOnLoad)
        {
            EnsureVisibleOnMonitor();
        }

        _ = CheckForUpdatesAsync();
    }

    private async Task CheckForUpdatesAsync(bool force = false)
    {
        try
        {
            var result = await _updates.CheckAsync(force);
            ApplyUpdate(result.Update);

            if (result.HasUpdate && result.Update is { } update)
            {
                ShowToast($"새 버전 v{update.Version}이 있습니다.");
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"업데이트 확인 실패: {ex.Message}");
        }
    }

    /// <summary>설정 창에서 수동 확인한 결과를 제목 표시줄 배지에 반영한다.</summary>
    public void SetAvailableUpdate(UpdateInfo? update) => ApplyUpdate(update);

    /// <summary>설정 창이 현재 배지 상태를 읽을 때 사용한다.</summary>
    public UpdateInfo? AvailableUpdate => _availableUpdate;

    private void ApplyUpdate(UpdateInfo? update)
    {
        _availableUpdate = update;

        if (update is null)
        {
            UpdateBadge.Visibility = Visibility.Collapsed;
            return;
        }

        UpdateBadge.Content = "새 버전";
        UpdateBadge.ToolTip = $"새 버전 v{update.Version} · 클릭하여 릴리스 페이지 열기";
        UpdateBadge.Visibility = Visibility.Visible;
    }

    private void UpdateBadge_Click(object sender, RoutedEventArgs e)
    {
        if (_availableUpdate is not { } update)
        {
            return;
        }

        if (!UpdateService.IsTrustedReleaseUrl(update.ReleaseUrl))
        {
            Log.Warn($"신뢰할 수 없는 업데이트 링크: {update.ReleaseUrl}");
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(update.ReleaseUrl) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Warn($"릴리스 페이지 열기 실패: {ex.Message}");
        }
    }

    private void OnSystemParametersChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (WindowState != WindowState.Normal)
        {
            return;
        }

        if (e.PropertyName is nameof(SystemParameters.WorkArea)
            or nameof(SystemParameters.VirtualScreenLeft)
            or nameof(SystemParameters.VirtualScreenTop)
            or nameof(SystemParameters.VirtualScreenWidth)
            or nameof(SystemParameters.VirtualScreenHeight))
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (IsLoaded)
                {
                    EnsureVisibleOnMonitor();
                }
            });
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        SystemParameters.StaticPropertyChanged -= OnSystemParametersChanged;
        _toastTimer.Stop();
    }

    /// <summary>저장된 위치가 현재 모니터 작업 영역 밖이면 안으로 보정한다.</summary>
    private void EnsureVisibleOnMonitor()
    {
        var work = MonitorLayout.Get(this).WorkArea;
        var width = Math.Clamp(Width, MinWidth, Math.Max(MinWidth, work.Width));
        var height = Math.Clamp(Height, MinHeight, Math.Max(MinHeight, work.Height));
        var maxLeft = Math.Max(work.Left, work.Right - width);
        var maxTop = Math.Max(work.Top, work.Bottom - height);

        Width = width;
        Height = height;
        Left = Math.Clamp(Left, work.Left, maxLeft);
        Top = Math.Clamp(Top, work.Top, maxTop);
    }

    /// <summary>현재 모니터의 작업 영역 가운데로 이동한다.</summary>
    public void CenterOnMonitor()
    {
        var work = MonitorLayout.Get(this).WorkArea;
        var width = Math.Clamp(Width, MinWidth, Math.Max(MinWidth, work.Width));
        var height = Math.Clamp(Height, MinHeight, Math.Max(MinHeight, work.Height));

        Width = width;
        Height = height;
        Left = work.Left + Math.Max(0, (work.Width - width) / 2);
        Top = work.Top + Math.Max(0, (work.Height - height) / 2);
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        // 닫기 전에 확인이 필요한 상태. 창이 닫히는 중에 대화상자를 띄우지 않도록
        // 먼저 취소해 두고, 사용자가 동의하면 다시 닫는다.
        e.Cancel = true;

        if (_viewModel.HasRunningWork)
        {
            if (!ConfirmClose(
                    "일부 작업이 진행 중입니다. 지금 닫으면 결과가 저장되지 않거나 일부만 처리됩니다.",
                    "작업 진행 중",
                    "그래도 닫기"))
            {
                return;
            }

            // 긴 작업은 취소 신호를 보내고, 최대 2초 동안 정리될 시간을 준다.
            _viewModel.CancelRunningWork();
            var deadline = DateTime.UtcNow.AddSeconds(2);
            while (_viewModel.HasRunningWork && DateTime.UtcNow < deadline)
            {
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                Thread.Sleep(20);
            }
        }

        e.Cancel = false;
        SaveSettings();
    }

    /// <summary>앱 스타일 확인 창. 기본 버튼은 '아니요'.</summary>
    private bool ConfirmClose(string message, string title, string yesText)
    {
        var dialog = new ConfirmDialog(title, message, null, danger: true, yesText, "아니요")
        {
            Owner = this
        };

        return dialog.ShowDialog() == true;
    }

    /// <summary>설정에서 대시보드 실시간 갱신을 바꿨을 때 즉시 반영한다.</summary>
    public void RefreshDashboardLiveUpdates() => _viewModel.Dashboard?.ApplyLiveUpdateSetting();

    private void SaveSettings()
    {
        if (SuppressSettingsSave)
        {
            return;
        }

        var bounds = WindowState == WindowState.Normal
            ? new Rect(Left, Top, Width, Height)
            : RestoreBounds;

        AppSettings.Update(settings =>
        {
            if (bounds.Width >= MinWidth && bounds.Height >= MinHeight)
            {
                settings.WindowWidth = bounds.Width;
                settings.WindowHeight = bounds.Height;
            }

            var validPosition = !double.IsNaN(bounds.Left) &&
                                !double.IsNaN(bounds.Top) &&
                                !double.IsInfinity(bounds.Left) &&
                                !double.IsInfinity(bounds.Top);

            if (!settings.RememberWindowPosition)
            {
                settings.WindowLeft = null;
                settings.WindowTop = null;
            }
            else if (validPosition)
            {
                settings.WindowLeft = bounds.Left;
                settings.WindowTop = bounds.Top;
            }

            settings.Maximized = WindowState == WindowState.Maximized;
            settings.LastPage = _viewModel.SelectedNav.Key;
        });
    }

    private void UpdateChrome()
    {
        var maximized = WindowState == WindowState.Maximized;

        // WindowChrome + WindowStyle=None 조합에서 최대화 시 창이 작업 영역을 넘는 문제 보정.
        RootBorder.Margin = maximized ? new Thickness(7) : new Thickness(0);

        MaximizeGlyph.Visibility = maximized ? Visibility.Collapsed : Visibility.Visible;
        RestoreGlyph.Visibility = maximized ? Visibility.Visible : Visibility.Collapsed;
        RestoreFrontGlyph.Visibility = maximized ? Visibility.Visible : Visibility.Collapsed;
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void MaximizeButton_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
