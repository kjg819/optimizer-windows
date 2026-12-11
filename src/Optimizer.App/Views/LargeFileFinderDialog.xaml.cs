using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Optimizer.Core.Cleanup;
using Optimizer.Core.Infrastructure;
using Optimizer.Infrastructure;

namespace Optimizer.Views;

/// <summary>큰 파일 목록 한 줄.</summary>
public sealed class LargeFileRow
{
    public LargeFileRow(LargeFileEntry entry)
    {
        Path = entry.Path;
        Length = entry.Length;
        Modified = entry.LastWriteTime;
    }

    public string Path { get; }
    public long Length { get; }
    public DateTime Modified { get; }

    public string FileName => System.IO.Path.GetFileName(Path);
    public string FolderText => System.IO.Path.GetDirectoryName(Path) ?? string.Empty;
    public string SizeText => Format.Bytes(Length);
    public string ModifiedText => Modified.ToString("yyyy-MM-dd HH:mm");
}

public partial class LargeFileFinderDialog : Window
{
    private const int MaxResults = 200;

    private static readonly (string Label, long Bytes)[] MinSizes =
    {
        ("50 MB", 50L * 1024 * 1024),
        ("100 MB", 100L * 1024 * 1024),
        ("500 MB", 500L * 1024 * 1024),
        ("1 GB", 1024L * 1024 * 1024)
    };

    private readonly LargeFileScanner _scanner = new();
    private readonly ObservableCollection<LargeFileRow> _rows = new();
    private CancellationTokenSource? _cts;
    private bool _isScanning;

    public LargeFileFinderDialog()
    {
        InitializeComponent();

        FileList.ItemsSource = _rows;
        PopulateDrives();
        PopulateMinSizes();
    }

    private void PopulateDrives()
    {
        var drives = DriveInfo.GetDrives()
            .Where(d => d.IsReady && d.DriveType == DriveType.Fixed)
            .ToList();

        var systemRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
        if (drives.Count == 0)
        {
            AddDrive(systemRoot, "시스템");
            return;
        }

        foreach (var drive in drives)
        {
            var isSystem = string.Equals(
                drive.RootDirectory.FullName,
                systemRoot,
                StringComparison.OrdinalIgnoreCase);

            AddDrive(drive.RootDirectory.FullName, isSystem ? "시스템" : null);
        }
    }

    private void AddDrive(string root, string? note)
    {
        var label = root.TrimEnd('\\');
        if (!string.IsNullOrEmpty(note))
        {
            label += " · " + note;
        }

        var button = new RadioButton
        {
            Content = label,
            Tag = root,
            GroupName = "LargeFileDrive",
            Style = (Style)FindResource("ChipRadio"),
            IsChecked = DrivePanel.Children.Count == 0
        };

        DrivePanel.Children.Add(button);
    }

    private void PopulateMinSizes()
    {
        foreach (var (label, bytes) in MinSizes)
        {
            var button = new RadioButton
            {
                Content = label,
                Tag = bytes,
                GroupName = "LargeFileMinSize",
                Style = (Style)FindResource("ChipRadio"),
                IsChecked = bytes == 100L * 1024 * 1024
            };

            MinSizePanel.Children.Add(button);
        }
    }

    private async void Scan_Click(object sender, RoutedEventArgs e)
    {
        await ScanAsync();
    }

    private async Task ScanAsync()
    {
        if (_isScanning)
        {
            return;
        }

        var root = GetCheckedTag<string>(DrivePanel);
        var minBytes = GetCheckedTag<long?>(MinSizePanel) ?? 100L * 1024 * 1024;

        if (string.IsNullOrWhiteSpace(root))
        {
            return;
        }

        _isScanning = true;
        _cts = new CancellationTokenSource();
        _rows.Clear();
        EmptyText.Visibility = Visibility.Collapsed;
        SetBusy(true);
        StatusText.Text = "스캔 중…";
        PathText.Text = root;

        try
        {
            var progress = new Progress<LargeFileScanProgress>(value =>
            {
                StatusText.Text = $"{value.FilesScanned:N0}개 파일 · {value.DirectoriesScanned:N0}개 폴더 확인 중…";
                PathText.Text = Shorten(value.CurrentDirectory, 90);
            });

            var result = await _scanner.ScanAsync(
                root,
                minBytes,
                MaxResults,
                IncludeWindowsBox.IsChecked == true,
                progress,
                _cts.Token);

            foreach (var file in result.Files)
            {
                _rows.Add(new LargeFileRow(file));
            }

            var summary = $"{result.Files.Count:N0}개 · {result.Elapsed.TotalSeconds:0.0}초 · " +
                          $"파일 {result.FilesScanned:N0}개 확인";

            if (result.Truncated)
            {
                summary += $" · 상위 {MaxResults:N0}개만 표시";
            }

            if (result.Errors > 0)
            {
                summary += $" · 건너뜀 {result.Errors:N0}";
            }

            StatusText.Text = summary;
            PathText.Text = root;

            if (result.Files.Count == 0)
            {
                EmptyText.Text = "조건에 맞는 큰 파일이 없습니다. 최소 크기를 낮춰 보세요.";
                EmptyText.Visibility = Visibility.Visible;
            }
        }
        catch (AggregateException ex) when (ex.Flatten().InnerExceptions.All(inner => inner is OperationCanceledException))
        {
            StatusText.Text = "스캔을 취소했습니다.";
            PathText.Text = string.Empty;
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = "스캔을 취소했습니다.";
            PathText.Text = string.Empty;
        }
        catch (Exception ex)
        {
            Log.Warn($"큰 파일 스캔 실패: {ex.Message}");
            StatusText.Text = $"스캔하지 못했습니다: {ex.Message}";
            PathText.Text = string.Empty;
        }
        finally
        {
            _isScanning = false;
            SetBusy(false);
            _cts?.Dispose();
            _cts = null;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        _cts?.Cancel();
        StatusText.Text = "스캔을 취소하는 중…";
    }

    private void SetBusy(bool busy)
    {
        ScanButton.IsEnabled = !busy;
        CancelButton.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        ScanProgress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        DrivePanel.IsEnabled = !busy;
        MinSizePanel.IsEnabled = !busy;
        IncludeWindowsBox.IsEnabled = !busy;
        CopyButton.IsEnabled = !busy && FileList.SelectedItem is LargeFileRow;
    }

    private static T? GetCheckedTag<T>(Panel panel)
    {
        foreach (var child in panel.Children)
        {
            if (child is RadioButton { IsChecked: true } button && button.Tag is T value)
            {
                return value;
            }
        }

        return default;
    }

    private void OpenFile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: LargeFileRow row })
        {
            OpenInExplorer(row.Path);
            e.Handled = true;
        }
    }

    private void FileList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (FileList.SelectedItem is LargeFileRow row)
        {
            OpenInExplorer(row.Path);
        }
    }

    private void FileList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        CopyButton.IsEnabled = !_isScanning && FileList.SelectedItem is LargeFileRow;
    }

    private void CopyPath_Click(object sender, RoutedEventArgs e)
    {
        if (FileList.SelectedItem is not LargeFileRow row)
        {
            return;
        }

        try
        {
            Clipboard.SetText(row.Path);
            StatusText.Text = "경로를 클립보드에 복사했습니다.";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"경로를 복사하지 못했습니다: {ex.Message}";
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

    private static string Shorten(string text, int max)
    {
        if (string.IsNullOrEmpty(text) || text.Length <= max)
        {
            return text;
        }

        return "…" + text[^max..];
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        _cts?.Cancel();
        base.OnClosing(e);
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
        }
    }
}
