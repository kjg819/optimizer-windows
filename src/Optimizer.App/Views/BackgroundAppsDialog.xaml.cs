using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Processes;
using Optimizer.Infrastructure;

namespace Optimizer.Views;

/// <summary>같은 앱의 프로세스를 묶은 목록 한 줄.</summary>
public sealed class BackgroundAppRow : ObservableObject
{
    private bool _isPaused;

    public BackgroundAppRow(BackgroundAppGroup group)
    {
        Group = group;
        Advice = ProcessGuide.Classify(group.Name, group.Path);
    }

    public BackgroundAppGroup Group { get; }

    public ProcessAdvice Advice { get; }

    public string Name => Group.Name;

    public IReadOnlyList<BackgroundProcess> Processes => Group.Processes;

    public int ProcessCount => Group.Count;

    public string CountText => ProcessCount > 1 ? $"{ProcessCount}개 프로세스" : string.Empty;

    public string PathText => Group.Path ?? "경로 확인 불가";

    public string MemoryText => Format.Bytes(Group.WorkingSetBytes);

    public string CpuText => Group.CpuTime.TotalMinutes >= 1
        ? $"CPU {Group.CpuTime.TotalMinutes:0}분"
        : $"CPU {Group.CpuTime.TotalSeconds:0}초";

    public bool IsPaused
    {
        get => _isPaused;
        set
        {
            if (!SetProperty(ref _isPaused, value))
            {
                return;
            }

            OnPropertyChanged(nameof(PauseButtonText));
            OnPropertyChanged(nameof(PauseButtonToolTip));
        }
    }

    public string PauseButtonText => IsPaused ? "재개" : "일시중지";

    public string PauseButtonToolTip => IsPaused
        ? "일시중지한 앱을 다시 실행합니다."
        : "게임하는 동안 이 앱의 모든 프로세스를 잠시 멈춥니다. 재개할 수 있습니다.";

    public bool IsRecommended => Advice.Advice == KillAdvice.Recommended;

    public string AdviceText => Advice.AdviceLabel;

    /// <summary>XAML 색상 트리거용 키 (Recommended/Caution/Avoid).</summary>
    public string AdviceKey => Advice.Advice switch
    {
        KillAdvice.Recommended => "Recommended",
        KillAdvice.Caution => "Caution",
        _ => "Avoid"
    };

    public string CategoryText => Advice.CategoryLabel;

    public string AdviceToolTip => $"{Advice.CategoryLabel} · {Advice.Reason}";

    public bool Matches(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return true;
        }

        return Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
               PathText.Contains(query, StringComparison.OrdinalIgnoreCase) ||
               CategoryText.Contains(query, StringComparison.OrdinalIgnoreCase) ||
               AdviceText.Contains(query, StringComparison.OrdinalIgnoreCase);
    }
}

public partial class BackgroundAppsDialog : Window
{
    private readonly BackgroundProcessService _service = new();
    private readonly ObservableCollection<BackgroundAppRow> _rows = new();
    private readonly PausedProcessStore _store = new();
    private ICollectionView? _view;
    private string _search = string.Empty;
    private bool _recommendedOnly;

    public BackgroundAppsDialog()
    {
        InitializeComponent();

        _view = CollectionViewSource.GetDefaultView(_rows);
        _view.Filter = FilterRow;
        AppList.ItemsSource = _view;

        Loaded += async (_, _) =>
        {
            await RefreshAsync();
            SearchInput.Focus();
        };
    }

    private async Task RefreshAsync()
    {
        StatusText.Text = "목록을 불러오는 중…";
        _rows.Clear();

        IReadOnlyList<BackgroundProcess> processes = Array.Empty<BackgroundProcess>();

        try
        {
            processes = await Task.Run(() => _service.List(200));
        }
        catch (Exception ex)
        {
            Log.Error("백그라운드 앱 목록 실패", ex);
            StatusText.Text = $"목록을 불러오지 못했습니다: {ex.Message}";
            return;
        }

        var pausedNames = _store.Load()
            .Select(item => BackgroundProcessService.NormalizeName(item.Name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var group in BackgroundAppGrouper.Group(processes))
        {
            _rows.Add(new BackgroundAppRow(group)
            {
                IsPaused = pausedNames.Contains(BackgroundProcessService.NormalizeName(group.Name))
            });
        }

        var total = _rows.Sum(row => row.Group.WorkingSetBytes);
        var processCount = _rows.Sum(row => row.ProcessCount);

        SummaryText.Text = _rows.Count == 0
            ? "백그라운드 앱이 없습니다."
            : $"앱 {_rows.Count:N0}개 · 프로세스 {processCount:N0}개 · 합계 {Format.Bytes(total)}";

        _view?.Refresh();
        UpdateVisibleCount();
        UpdatePausedSummary();
    }

    private void Search_TextChanged(object sender, TextChangedEventArgs e)
    {
        _search = SearchInput.Text?.Trim() ?? string.Empty;
        _view?.Refresh();
        UpdateVisibleCount();
    }

    private void ClearSearch_Click(object sender, RoutedEventArgs e)
    {
        SearchInput.Text = string.Empty;
        SearchInput.Focus();
    }

    private void Filter_Click(object sender, RoutedEventArgs e)
    {
        _recommendedOnly = !_recommendedOnly;
        RecommendedOnlyButton.Tag = _recommendedOnly ? "On" : null;
        _view?.Refresh();
        UpdateVisibleCount();
    }

    private bool FilterRow(object item)
    {
        if (item is not BackgroundAppRow row)
        {
            return false;
        }

        if (_recommendedOnly && !row.IsRecommended)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(_search))
        {
            return true;
        }

        return row.Matches(_search);
    }

    private void UpdateVisibleCount()
    {
        var visible = _view?.Cast<object>().Count() ?? _rows.Count;
        EmptyText.Visibility = visible == 0 ? Visibility.Visible : Visibility.Collapsed;

        StatusText.Text = string.IsNullOrWhiteSpace(_search) && !_recommendedOnly
            ? "메모리 사용량이 큰 순서입니다. 같은 앱의 프로세스는 한 줄로 묶었습니다."
            : $"표시 {visible} / {_rows.Count}개 앱";
    }

    private async void Pause_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: BackgroundAppRow row })
        {
            return;
        }

        if (row.IsPaused)
        {
            var (resumed, failed) = await Task.Run(() => ProcessSuspension.Resume(row.Name));
            row.IsPaused = new PausedProcessStore().Load().Any(item =>
                string.Equals(
                    BackgroundProcessService.NormalizeName(item.Name),
                    BackgroundProcessService.NormalizeName(row.Name),
                    StringComparison.OrdinalIgnoreCase));

            StatusText.Text = failed == 0
                ? $"{row.Name} 프로세스 {resumed}개를 재개했습니다."
                : $"{row.Name} 프로세스 {resumed}개 재개, {failed}개는 재개하지 못했습니다.";

            UpdatePausedSummary();
            return;
        }

        var store = new PausedProcessStore();
        var pending = store.Load();
        var paused = 0;
        var errors = 0;

        foreach (var process in row.Processes)
        {
            if (pending.Any(item => item.Id == process.Id))
            {
                paused++;
                continue;
            }

            var (success, _) = await Task.Run(() =>
                ProcessSuspender.TrySuspend(process.Id, process.Name));

            if (success)
            {
                pending.Add(new PausedProcess(process.Id, process.Name, process.Path));
                paused++;
            }
            else
            {
                errors++;
            }
        }

        store.Save(pending);
        row.IsPaused = paused > 0;

        StatusText.Text = errors == 0
            ? $"{row.Name} 프로세스 {paused}개를 일시중지했습니다. 재개 버튼으로 되돌릴 수 있습니다."
            : $"{row.Name} 프로세스 {paused}개 일시중지, {errors}개는 일시중지하지 못했습니다.";

        UpdatePausedSummary();
    }

    private void UpdatePausedSummary()
    {
        var count = _rows.Count(row => row.IsPaused);
        PauseSummaryText.Text = count == 0
            ? "일시중지 중인 앱: 없음"
            : $"일시중지 중인 앱: {count}개";
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await RefreshAsync();

    private async void Kill_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: BackgroundAppRow row })
        {
            return;
        }

        var countText = row.ProcessCount > 1 ? $" 프로세스 {row.ProcessCount}개를" : "을(를)";
        var confirm = new ConfirmDialog(
            "프로세스 종료",
            $"{row.Name}{countText} 종료할까요?",
            "저장하지 않은 작업이 사라질 수 있습니다. 게임·동기화·통화 중인 앱은 종료하지 마세요.",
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

        var killed = 0;
        var failed = 0;

        foreach (var process in row.Processes)
        {
            var (success, _) = await Task.Run(() =>
                BackgroundProcessService.TryKill(process.Id, process.Name));

            if (success)
            {
                killed++;
            }
            else
            {
                failed++;
            }
        }

        // 종료한 앱은 일시중지 목록에서도 제거한다.
        var store = new PausedProcessStore();
        store.Save(store.Load().Where(item =>
            !string.Equals(
                BackgroundProcessService.NormalizeName(item.Name),
                BackgroundProcessService.NormalizeName(row.Name),
                StringComparison.OrdinalIgnoreCase)).ToList());

        row.IsPaused = false;

        Log.Info($"백그라운드 앱 종료: {row.Name} ({killed}개 성공, {failed}개 실패)");
        StatusText.Text = failed == 0
            ? $"{row.Name} 프로세스 {killed}개를 종료했습니다."
            : $"{row.Name} 프로세스 {killed}개 종료, {failed}개는 종료하지 못했습니다.";

        await Task.Delay(400);
        await RefreshAsync();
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
        if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            SearchInput.Focus();
            SearchInput.SelectAll();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape)
        {
            Close();
        }
    }
}
