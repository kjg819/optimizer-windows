using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using Optimizer.Core.Checks;
using Optimizer.Core.Infrastructure;

namespace Optimizer.Views;

/// <summary>네트워크 공유 진단 결과. 읽기 전용이며 설정 페이지만 연다.</summary>
public partial class ShareDiagnosticsDialog : Window
{
    public ShareDiagnosticsDialog(ShareDiagnosticReport report)
    {
        InitializeComponent();

        RowsList.ItemsSource = report.Items;

        SummaryText.Text = report.Error is { Length: > 0 }
            ? report.Error
            : report.HasProblems
                ? $"확인이 필요한 항목 {report.Items.Count(item => item.IsProblem)}개가 있습니다."
                : "모든 항목이 정상입니다.";
    }

    private void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ShareDiagnostic { SettingsUri: { } uri } })
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Warn($"설정 페이지 열기 실패({uri}): {ex.Message}");
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }
}
