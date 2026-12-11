using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using Optimizer.Core.Cleanup;
using Optimizer.Core.Infrastructure;
using Optimizer.Infrastructure;

namespace Optimizer.Views;

/// <summary>중복 그룹 한 줄.</summary>
public sealed class DuplicateGroupRow
{
    public DuplicateGroupRow(DuplicateGroup group)
    {
        FileSize = group.FileSize;
        Paths = group.Paths;
        WastedBytes = group.WastedBytes;
    }

    public long FileSize { get; }
    public IReadOnlyList<string> Paths { get; }
    public long WastedBytes { get; }

    private const int MaxPathsShown = 50;

    public IReadOnlyList<string> DisplayPaths => Paths.Take(MaxPathsShown).ToList();
    public bool HasMorePaths => Paths.Count > MaxPathsShown;
    public string MorePathsText => HasMorePaths ? $"외 {Paths.Count - MaxPathsShown:N0}개" : string.Empty;

    public string FolderPath => Path.GetDirectoryName(Paths.FirstOrDefault() ?? string.Empty) ?? string.Empty;

    public string SummaryText =>
        $"{Format.Bytes(FileSize)} × {Paths.Count:N0}개 · 절약 가능 {Format.Bytes(WastedBytes)}";
}

public partial class DuplicateFinderDialog : Window
{
    private readonly DuplicateScanner _scanner = new();
    private readonly ObservableCollection<DuplicateGroupRow> _rows = new();
    private CancellationTokenSource? _cts;
    private string _root;
    private long _minBytes = 1024L * 1024;
    private bool _isScanning;

    public DuplicateFinderDialog(string? initialPath = null, bool autoScan = false)
    {
        InitializeComponent();

        GroupList.ItemsSource = _rows;

        _root = !string.IsNullOrWhiteSpace(initialPath) && Directory.Exists(initialPath)
            ? Path.GetFullPath(initialPath)
            : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        UpdatePath();
        UpdateMinSizeChips();
        Closed += (_, _) => _cts?.Cancel();

        if (autoScan)
        {
            Loaded += async (_, _) => await ScanAsync();
        }
    }

    private void UpdatePath()
    {
        PathText.Text = _root;
        PathText.ToolTip = _root;
    }

    private void UpdateMinSizeChips()
    {
        StyleChip(Min1Button, 1);
        StyleChip(Min10Button, 10);
        StyleChip(Min100Button, 100);

        void StyleChip(Button button, long megabytes)
        {
            var selected = megabytes * 1024 * 1024 == _minBytes;
            button.Background = selected
                ? (System.Windows.Media.Brush)FindResource("AccentSoftBrush")
                : System.Windows.Media.Brushes.Transparent;
            button.Foreground = selected
                ? (System.Windows.Media.Brush)FindResource("AccentBrush")
                : (System.Windows.Media.Brush)FindResource("TextBrush");
            button.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
        }
    }

    private void MinSize_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string tag } || !long.TryParse(tag, out var mb))
        {
            return;
        }

        _minBytes = Math.Max(1, mb) * 1024 * 1024;
        UpdateMinSizeChips();
    }

    private async void Scan_Click(object sender, RoutedEventArgs e) => await ScanAsync();

    private async Task ScanAsync()
    {
        if (_isScanning)
        {
            return;
        }

        _isScanning = true;
        SetBusy(true);
        _rows.Clear();
        EmptyText.Visibility = Visibility.Collapsed;
        SummaryText.Text = string.Empty;
        StatusText.Text = "스캔 중…";

        _cts = new CancellationTokenSource();

        var progress = new Progress<DuplicateScanProgress>(value =>
        {
            if (_isScanning)
            {
                StatusText.Text =
                    $"스캔 중… 후보 {value.FilesScanned:N0}개 · 해시 {value.FilesHashed:N0}개 · {Format.Bytes(value.BytesHashed)}";
            }
        });

        try
        {
            var result = await _scanner.ScanAsync(_root, _minBytes, progress, _cts.Token);

            foreach (var group in result.Groups)
            {
                _rows.Add(new DuplicateGroupRow(group));
            }

            var groupCount = result.Truncated ? $"{_rows.Count:N0}개+" : $"{_rows.Count:N0}개";

            SummaryText.Text =
                $"중복 {groupCount} · 절약 가능 {Format.Bytes(result.WastedBytes)} · " +
                $"파일 {result.FilesConsidered:N0}개 확인" +
                (result.Errors > 0 ? $" · 읽기 오류 {result.Errors:N0}" : string.Empty);

            StatusText.Text = _rows.Count == 0
                ? "내용이 같은 파일을 찾지 못했습니다."
                : $"{_rows.Count:N0}개 그룹 · {result.Elapsed.TotalSeconds:0.0}초";

            if (_rows.Count == 0)
            {
                EmptyText.Text = "중복 파일이 없습니다.";
                EmptyText.Visibility = Visibility.Visible;
            }
        }
        catch (AggregateException ex) when (ex.Flatten().InnerExceptions.All(inner => inner is OperationCanceledException))
        {
            StatusText.Text = "스캔을 취소했습니다.";
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = "스캔을 취소했습니다.";
        }
        catch (DirectoryNotFoundException)
        {
            StatusText.Text = "폴더를 찾을 수 없습니다. 경로를 확인해 주세요.";
        }
        catch (Exception ex)
        {
            Log.Error("중복 파일 스캔 실패", ex);
            StatusText.Text = "폴더를 읽지 못했습니다. 접근 권한을 확인해 주세요.";
        }
        finally
        {
            _isScanning = false;
            _cts?.Dispose();
            _cts = null;
            SetBusy(false);
        }
    }

    private void SetBusy(bool busy)
    {
        ScanButton.IsEnabled = !busy;
        ScanButton.Content = busy ? "스캔 중…" : "스캔";
        CancelButton.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        ScanProgress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        _cts?.Cancel();
        StatusText.Text = "스캔을 취소하는 중…";
    }

    private async void PickFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "중복 파일을 찾을 폴더 선택",
            InitialDirectory = _root
        };

        if (dialog.ShowDialog(this) != true || string.IsNullOrWhiteSpace(dialog.FolderName))
        {
            return;
        }

        _root = Path.GetFullPath(dialog.FolderName);
        UpdatePath();
        await ScanAsync();
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: DuplicateGroupRow row })
        {
            return;
        }

        OpenInExplorer(row.FolderPath);
        e.Handled = true;
    }

    private void GroupList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (GroupList.SelectedItem is DuplicateGroupRow row)
        {
            OpenInExplorer(row.FolderPath);
        }
    }

    private void CopyList_Click(object sender, RoutedEventArgs e)
    {
        if (_rows.Count == 0)
        {
            return;
        }

        var text = new StringBuilder();
        text.AppendLine($"중복 파일 · {PathText.Text}");
        text.AppendLine();

        foreach (var row in _rows)
        {
            text.AppendLine($"[{Format.Bytes(row.FileSize)} × {row.Paths.Count}개 · 절약 {Format.Bytes(row.WastedBytes)}]");
            foreach (var path in row.Paths)
            {
                text.AppendLine(path);
            }

            text.AppendLine();
        }

        try
        {
            Clipboard.SetText(text.ToString());
            StatusText.Text = "목록을 클립보드에 복사했습니다.";
        }
        catch (Exception ex)
        {
            Log.Warn($"중복 목록 복사 실패: {ex.Message}");
        }
    }

    private static void OpenInExplorer(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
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

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        _cts?.Cancel();
        Close();
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            _cts?.Cancel();
            Close();
        }
    }
}
