using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using Optimizer.Core.Infrastructure;
using Optimizer.Infrastructure;
using Optimizer.ViewModels;

namespace Optimizer.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new();
    private readonly AppSettings _settings;

    public MainWindow()
    {
        _settings = AppSettings.Load();

        InitializeComponent();
        DataContext = _viewModel;
        StateChanged += (_, _) => UpdateChrome();
        UpdateChrome();

        ApplySettings();

        _viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.CurrentView))
            {
                PageScroll.ScrollToTop();
            }
        };

        Closing += OnClosing;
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
        if (e.Key == Key.OemComma && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            e.Handled = true;
            OpenSettings();
        }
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

        if (!_settings.Maximized &&
            string.Equals(_settings.StartSize, "monitor", StringComparison.OrdinalIgnoreCase))
        {
            var (recommendedWidth, recommendedHeight) =
                WindowSizeAdvisor.Recommend(work.Width, work.Height, MinWidth, MinHeight);
            ApplyWindowSize(recommendedWidth, recommendedHeight, work);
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

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        // 파일 정리 중에는 부분 삭제를 막기 위해 한 번 확인한다.
        if (_viewModel.CurrentView is FrameworkElement element &&
            element.DataContext is CleanupViewModel cleanup &&
            cleanup.IsBusy)
        {
            var result = MessageBox.Show(
                "정리 작업이 진행 중입니다. 지금 닫으면 일부 파일만 삭제됩니다.\n\n그래도 닫을까요?",
                "정리 중",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No);

            if (result != MessageBoxResult.Yes)
            {
                e.Cancel = true;
                return;
            }
        }

        SaveSettings();
    }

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
