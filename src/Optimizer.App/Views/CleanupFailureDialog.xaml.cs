using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using Optimizer.Core.Cleanup;
using Optimizer.Core.Infrastructure;

namespace Optimizer.Views;

/// <summary>정리하지 못한 파일 한 줄 (여러 항목 통합).</summary>
public sealed class CleanupFailureDisplayRow
{
    public CleanupFailureDisplayRow(string targetName, string path, CleanupFailureReason reason)
    {
        TargetName = targetName;
        Path = path;
        Reason = reason;
    }

    public string TargetName { get; }
    public string Path { get; }
    public CleanupFailureReason Reason { get; }
    public string FileName => System.IO.Path.GetFileName(Path);
    public string FolderText => System.IO.Path.GetDirectoryName(Path) ?? string.Empty;

    public string ReasonText => Reason switch
    {
        CleanupFailureReason.InUse => "사용 중",
        CleanupFailureReason.AccessDenied => "권한 없음",
        CleanupFailureReason.Protected => "Windows 보호",
        _ => "기타"
    };
}

public partial class CleanupFailureDialog : Window
{
    public CleanupFailureDialog(string summary, IReadOnlyList<CleanupFailureDisplayRow> rows)
    {
        InitializeComponent();

        SummaryText.Text = string.IsNullOrWhiteSpace(summary)
            ? "일부 파일을 정리하지 못했습니다."
            : summary;

        FailureList.ItemsSource = rows;

        if (rows.Count == 0)
        {
            EmptyText.Visibility = Visibility.Visible;
        }
    }

    private void OpenFile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: CleanupFailureDisplayRow row })
        {
            OpenInExplorer(row.Path);
            e.Handled = true;
        }
    }

    private void FailureList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (FailureList.SelectedItem is CleanupFailureDisplayRow row)
        {
            OpenInExplorer(row.Path);
        }
    }

    private static void OpenInExplorer(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"")
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Log.Warn($"파일 위치 열기 실패({path}): {ex.Message}");
        }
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
