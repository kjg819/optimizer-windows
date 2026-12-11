using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using Optimizer.Core.Cleanup;
using Optimizer.Core.Infrastructure;
using Optimizer.Infrastructure;

namespace Optimizer.Views;

/// <summary>폴더 용량 목록 한 줄.</summary>
public sealed class FolderSizeRow
{
    public FolderSizeRow(FolderSizeEntry entry, long totalBytes)
    {
        Path = entry.Path;
        TotalBytes = entry.TotalBytes;
        FileCount = entry.FileCount;
        Percent = totalBytes > 0 ? entry.TotalBytes * 100.0 / totalBytes : 0;
    }

    public string Path { get; }
    public long TotalBytes { get; }
    public long FileCount { get; }
    public double Percent { get; }

    public string Name
    {
        get
        {
            var trimmed = Path.TrimEnd(System.IO.Path.DirectorySeparatorChar);
            var name = System.IO.Path.GetFileName(trimmed);
            return string.IsNullOrWhiteSpace(name) ? Path : name;
        }
    }

    public string SizeText => Format.Bytes(TotalBytes);
    public string FileCountText => $"{FileCount:N0}개";
    public string PercentText => $"{Percent:0.#}%";
}

public partial class FolderSizeDialog : Window
{
    private const int MaxResults = 200;

    private readonly FolderSizeScanner _scanner = new();
    private readonly ObservableCollection<FolderSizeRow> _rows = new();
    private readonly Stack<string> _history = new();
    private readonly Dictionary<string, CachedScan> _cache = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _cts;
    private string _root;
    private bool _isScanning;

    /// <summary>같은 세션에서 다시 볼 때 재스캔을 피하기 위한 캐시 유효 시간.</summary>
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromMinutes(5);

    private sealed record CachedScan(FolderSizeScanResult Result, DateTime ScannedAt);

    public FolderSizeDialog(string? initialPath = null, bool autoScan = false)
    {
        InitializeComponent();

        FolderList.ItemsSource = _rows;
        _root = !string.IsNullOrWhiteSpace(initialPath) && Directory.Exists(initialPath)
            ? Path.GetFullPath(initialPath)
            : Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";

        UpdatePath();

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

        var parent = Directory.GetParent(Path.GetFullPath(_root));
        UpButton.IsEnabled = !_isScanning && parent is not null;
        BackButton.IsEnabled = !_isScanning && _history.Count > 0;
    }

    /// <summary>이동: 캐시가 있으면 즉시 보여주고, 없거나 오래됐으면 스캔한다.</summary>
    private async Task ShowAsync(bool force = false)
    {
        var key = Path.GetFullPath(_root).TrimEnd(Path.DirectorySeparatorChar);

        if (!force &&
            _cache.TryGetValue(key, out var cached) &&
            DateTime.UtcNow - cached.ScannedAt < CacheLifetime)
        {
            ApplyResult(cached.Result, fromCache: true);
            UpdatePath();
            return;
        }

        await ScanAsync();
    }

    /// <summary>폴더로 이동하고 이전 위치를 뒤로 가기 기록에 남긴다.</summary>
    private async Task NavigateAsync(string path)
    {
        var full = Path.GetFullPath(path);
        if (string.Equals(full.TrimEnd(Path.DirectorySeparatorChar),
                Path.GetFullPath(_root).TrimEnd(Path.DirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _history.Push(_root);
        _root = full;
        UpdatePath();
        await ShowAsync();
    }

    private async Task GoBackAsync()
    {
        if (_history.Count == 0)
        {
            return;
        }

        _root = _history.Pop();
        UpdatePath();
        await ShowAsync();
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

        var progress = new Progress<FolderSizeScanProgress>(value =>
        {
            if (_isScanning)
            {
                StatusText.Text =
                    $"스캔 중… {value.FilesScanned:N0}개 파일 · {Format.Bytes(value.BytesScanned)}";
            }
        });

        try
        {
            var result = await _scanner.ScanAsync(_root, MaxResults, progress, _cts.Token);
            CacheAndApply(result);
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
            Log.Error("폴더 용량 스캔 실패", ex);
            StatusText.Text = "폴더를 읽지 못했습니다. 접근 권한을 확인해 주세요.";
        }
        finally
        {
            _isScanning = false;
            _cts?.Dispose();
            _cts = null;
            SetBusy(false);
            UpdatePath();
        }
    }

    private void CacheAndApply(FolderSizeScanResult result)
    {
        var key = Path.GetFullPath(_root).TrimEnd(Path.DirectorySeparatorChar);

        // 세션 캐시가 지나치게 커지지 않게 가끔 비운다.
        if (_cache.Count > 100)
        {
            _cache.Clear();
        }

        _cache[key] = new CachedScan(result, DateTime.UtcNow);
        ApplyResult(result, fromCache: false);
    }

    /// <summary>스캔 결과를 목록·요약·상태 문구에 반영한다.</summary>
    private void ApplyResult(FolderSizeScanResult result, bool fromCache)
    {
        _rows.Clear();
        foreach (var folder in result.Folders)
        {
            _rows.Add(new FolderSizeRow(folder, result.TotalBytes));
        }

        var folderCount = result.Truncated
            ? $"{result.Folders.Count:N0}개+"
            : $"{result.Folders.Count:N0}개";

        var summary = $"총 {Format.Bytes(result.TotalBytes)} · " +
                      $"파일 {result.FilesScanned:N0}개 · 하위 폴더 {folderCount}";

        if (result.RootFileBytes > 0)
        {
            summary += $" · 루트 파일 {Format.Bytes(result.RootFileBytes)}({result.RootFileCount:N0}개)";
        }

        if (result.Errors > 0)
        {
            summary += $" · 읽기 오류 {result.Errors:N0}";
        }

        if (result.SkippedDirectories > 0)
        {
            summary += $" · 건너뜀 {result.SkippedDirectories:N0}";
        }

        SummaryText.Text = summary;

        StatusText.Text = _rows.Count == 0
            ? "하위 폴더가 없습니다."
            : $"상위 {result.Folders.Count:N0}개 폴더 · {result.Elapsed.TotalSeconds:0.0}초";

        if (fromCache)
        {
            StatusText.Text += " · 저장된 결과 (스캔을 누르면 새로 계산)";
        }

        if (result.Truncated)
        {
            StatusText.Text += " (일부만 표시)";
        }

        EmptyText.Text = "표시할 폴더가 없습니다.";
        EmptyText.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetBusy(bool busy)
    {
        ScanButton.IsEnabled = !busy;
        ScanButton.Content = busy ? "스캔 중…" : "스캔";
        PickButton.IsEnabled = !busy;
        UpButton.IsEnabled = !busy && Directory.GetParent(Path.GetFullPath(_root)) is not null;
        BackButton.IsEnabled = !busy && _history.Count > 0;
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
            Title = "분석할 폴더 선택",
            InitialDirectory = _root
        };

        if (dialog.ShowDialog(this) != true || string.IsNullOrWhiteSpace(dialog.FolderName))
        {
            return;
        }

        await NavigateAsync(dialog.FolderName);
    }

    private async void Up_Click(object sender, RoutedEventArgs e)
    {
        var parent = Directory.GetParent(Path.GetFullPath(_root));
        if (parent is null)
        {
            return;
        }

        await NavigateAsync(parent.FullName);
    }

    private async void Back_Click(object sender, RoutedEventArgs e) => await GoBackAsync();

    private async void FolderList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (FolderList.SelectedItem is not FolderSizeRow row)
        {
            return;
        }

        await NavigateAsync(row.Path);
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: FolderSizeRow row })
        {
            return;
        }

        OpenInExplorer(row.Path);
        e.Handled = true;
    }

    private static void OpenInExplorer(string path)
    {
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
            return;
        }

        // 뒤로 가기: Alt+←, Backspace
        var altLeft = e.Key == Key.Left && (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
        if (altLeft || e.Key == Key.Back)
        {
            if (BackButton.IsEnabled)
            {
                _ = GoBackAsync();
                e.Handled = true;
            }
        }
    }

    /// <summary>마우스의 '뒤로' 버튼도 뒤로 가기로 동작한다.</summary>
    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.XButton1 && BackButton.IsEnabled)
        {
            _ = GoBackAsync();
            e.Handled = true;
        }
    }
}
