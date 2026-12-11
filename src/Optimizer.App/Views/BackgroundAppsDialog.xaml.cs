using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Processes;
using Optimizer.Infrastructure;

namespace Optimizer.Views;

/// <summary>백그라운드 앱 목록 한 줄.</summary>
public sealed class BackgroundAppRow
{
    public BackgroundAppRow(BackgroundProcess process)
    {
        Process = process;
    }

    public BackgroundProcess Process { get; }

    public int Id => Process.Id;
    public string Name => Process.Name;
    public string PathText => Process.Path ?? "경로 확인 불가";
    public string MemoryText => Format.Bytes(Process.WorkingSetBytes);

    public string CpuText => Process.CpuTime.TotalMinutes >= 1
        ? $"CPU {Process.CpuTime.TotalMinutes:0}분"
        : $"CPU {Process.CpuTime.TotalSeconds:0}초";
}

public partial class BackgroundAppsDialog : Window
{
    private readonly BackgroundProcessService _service = new();
    private readonly ObservableCollection<BackgroundAppRow> _rows = new();

    public BackgroundAppsDialog()
    {
        InitializeComponent();

        AppList.ItemsSource = _rows;
        Loaded += async (_, _) => await RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        StatusText.Text = "목록을 불러오는 중…";
        _rows.Clear();

        IReadOnlyList<BackgroundProcess> processes = Array.Empty<BackgroundProcess>();

        try
        {
            processes = await Task.Run(() => _service.List());
        }
        catch (Exception ex)
        {
            Log.Error("백그라운드 앱 목록 실패", ex);
            StatusText.Text = $"목록을 불러오지 못했습니다: {ex.Message}";
            return;
        }

        foreach (var process in processes)
        {
            _rows.Add(new BackgroundAppRow(process));
        }

        var total = processes.Sum(p => p.WorkingSetBytes);
        SummaryText.Text = processes.Count == 0
            ? "종료할 백그라운드 앱이 없습니다."
            : $"백그라운드 앱 {processes.Count:N0}개 · 합계 {Format.Bytes(total)}";

        StatusText.Text = "메모리 사용량이 큰 순서입니다. 종료는 앱마다 한 번 더 확인합니다.";
        EmptyText.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await RefreshAsync();

    private async void Kill_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: BackgroundAppRow row })
        {
            return;
        }

        var confirm = new ConfirmDialog(
            "프로세스 종료",
            $"{row.Name} ({row.MemoryText})을(를) 종료할까요?",
            "저장하지 않은 작업이 사라질 수 있습니다. 게임·동기화 중인 앱은 종료하지 마세요.",
            danger: true,
            yesText: "종료",
            noText: "취소")
        {
            Owner = this
        };

        if (confirm.ShowDialog() != true)
        {
            return;
        }

        var (success, message) = await Task.Run(() => BackgroundProcessService.TryKill(row.Id, row.Name));
        StatusText.Text = message;

        if (success)
        {
            Log.Info($"백그라운드 앱 종료: {row.Name} ({row.Id})");
            await Task.Delay(400);
            await RefreshAsync();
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

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
        }
    }
}
