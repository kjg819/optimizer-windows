using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Optimizer.Core.Cleanup;
using Optimizer.Core.Infrastructure;
using Optimizer.Infrastructure;
using Optimizer.ViewModels;

namespace Optimizer.Views;

/// <summary>목록 한 줄. XAML 바인딩용 표시 속성을 제공한다.</summary>
public sealed class CleanupFileRow
{
    public CleanupFileRow(CleanupFileEntry entry)
    {
        Path = entry.Path;
        Length = entry.Length;
    }

    public string Path { get; }
    public long Length { get; }
    public string FileName => System.IO.Path.GetFileName(Path);
    public string FolderText => System.IO.Path.GetDirectoryName(Path) ?? string.Empty;
    public string SizeText => Format.Bytes(Length);
}

/// <summary>정리하지 못한 파일 한 줄.</summary>
public sealed class CleanupFailureRow
{
    public CleanupFailureRow(CleanupFailure failure)
    {
        Path = failure.Path;
        Reason = failure.Reason;
    }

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

public partial class CleanupFileListDialog : Window
{
    private const int MaxRows = 1000;

    private readonly CleanupTarget _target;
    private readonly CleanupEngine _engine = new();
    private readonly ObservableCollection<CleanupFileRow> _rows = new();
    private readonly ObservableCollection<CleanupFailureRow> _failureRows = new();

    public CleanupFileListDialog(CleanupItemViewModel item)
    {
        InitializeComponent();

        _target = item.Target;
        TitleText.Text = item.Name;
        FileList.ItemsSource = _rows;
        FailureList.ItemsSource = _failureRows;

        if (item.HasFailureDetails)
        {
            foreach (var failure in item.Failures)
            {
                _failureRows.Add(new CleanupFailureRow(failure));
            }

            FailurePanel.Visibility = Visibility.Visible;
            FailureCountText.Text = $"전체 {item.FailureTotal:N0}개";

            var reasons = new List<string>();
            if (item.InUseCount > 0)
            {
                reasons.Add($"사용 중 {item.InUseCount:N0}");
            }

            if (item.DeniedCount > 0)
            {
                reasons.Add($"권한 없음 {item.DeniedCount:N0}");
            }

            if (item.ProtectedCount > 0)
            {
                reasons.Add($"보호된 파일 {item.ProtectedCount:N0}");
            }

            FailureSummaryText.Text = string.Join(" · ", reasons);

            if (item.FailureDetailsTruncated)
            {
                FailureMoreText.Visibility = Visibility.Visible;
            }
        }

        Loaded += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        if (_target.Kind == CleanupKind.RecycleBin)
        {
            SummaryText.Text = "휴지통은 파일 목록을 표시하지 않습니다.";
            FilesTitleText.Visibility = Visibility.Collapsed;
            EmptyText.Text = "휴지통은 '휴지통 비우기'로 한 번에 비웁니다.";
            EmptyText.Visibility = Visibility.Visible;
            FolderButton.IsEnabled = false;
            return;
        }

        SummaryText.Text = "불러오는 중…";
        FolderButton.IsEnabled = false;

        try
        {
            var result = await _engine.ListFilesAsync(_target, MaxRows);

            foreach (var file in result.Files)
            {
                _rows.Add(new CleanupFileRow(file));
            }

            var countText = result.TotalCount > _rows.Count
                ? $"상위 {_rows.Count:N0}개 표시 · 전체 {result.TotalCount:N0}개"
                : $"{result.TotalCount:N0}개";

            SummaryText.Text = $"남은 파일 {countText} · {Format.Bytes(result.TotalBytes)}";
            if (result.ScanTruncated)
            {
                SummaryText.Text += " (최대 100,000개까지만 확인)";
            }

            if (result.ErrorCount > 0)
            {
                SummaryText.Text += $" · 읽기 오류 {result.ErrorCount}건";
            }

            if (_rows.Count == 0)
            {
                EmptyText.Text = "남은 파일이 없습니다.";
                EmptyText.Visibility = Visibility.Visible;
            }

            FolderButton.IsEnabled = _target.ExistingPaths.Count > 0;
        }
        catch (UnauthorizedAccessException)
        {
            SummaryText.Text = "목록을 읽지 못했습니다.";
            EmptyText.Text = "관리자 권한이 없어 이 폴더의 목록을 읽을 수 없습니다.";
            EmptyText.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            Log.Error($"정리 목록 조회 실패({_target.Id})", ex);
            SummaryText.Text = "목록을 읽지 못했습니다.";
            EmptyText.Text = "목록을 읽는 중 문제가 생겼습니다. 잠시 후 다시 시도해 보세요.";
            EmptyText.Visibility = Visibility.Visible;
        }
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        var path = _target.ExistingPaths.FirstOrDefault();
        if (path is null)
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"")
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Log.Warn($"폴더 열기 실패({path}): {ex.Message}");
        }
    }

    private void OpenFile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: CleanupFileRow row })
        {
            OpenInExplorer(row.Path);
            e.Handled = true;
        }
    }

    private void OpenFailureFile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: CleanupFailureRow row })
        {
            OpenInExplorer(row.Path);
            e.Handled = true;
        }
    }

    private void FileList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (FileList.SelectedItem is CleanupFileRow row)
        {
            OpenInExplorer(row.Path);
        }
    }

    private void FailureList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (FailureList.SelectedItem is CleanupFailureRow row)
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
