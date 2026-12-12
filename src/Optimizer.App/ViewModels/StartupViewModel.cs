using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Data;
using System.Windows.Input;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Startup;
using Optimizer.Infrastructure;

namespace Optimizer.ViewModels;

public sealed class StartupViewModel : ObservableObject, IRunningWorkSource
{
    private readonly IStartupManager _manager;
    private bool _isBusy;
    private bool _activated;
    private string _stateFilter = "All";
    private string _impactFilter = "All";
    private string _searchText = string.Empty;
    private string _statusMessage = "시작프로그램 목록을 불러오는 중…";

    public StartupViewModel() : this(new StartupManager())
    {
    }

    internal StartupViewModel(IStartupManager manager)
    {
        _manager = manager;
        Items = new ObservableCollection<StartupItemViewModel>();

        ItemsView = CollectionViewSource.GetDefaultView(Items);
        ItemsView.Filter = o => o is StartupItemViewModel item && Matches(item);

        RefreshCommand = new AsyncRelayCommand(async () => await RefreshAsync(), () => !IsBusy);
        ToggleCommand = new AsyncRelayCommand<StartupItemViewModel>(ToggleAsync, item => item.CanToggle && !IsBusy);
        DisableSelectedCommand = new AsyncRelayCommand(DisableSelectedAsync, () => CanDisableSelected);
        SelectAllCommand = new RelayCommand(SelectAll, () => !IsBusy);
        ClearSelectionCommand = new RelayCommand(ClearSelection, () => !IsBusy);
        SelectHighImpactCommand = new RelayCommand(SelectHighImpact, () => !IsBusy);
        SetStateFilterCommand = new RelayCommand<string>(SetStateFilter);
        SetImpactFilterCommand = new RelayCommand<string>(SetImpactFilter);
        OpenLocationCommand = new RelayCommand<StartupItemViewModel>(OpenLocation);
        ClearSearchCommand = new RelayCommand(() => SearchText = string.Empty);
    }

    public ObservableCollection<StartupItemViewModel> Items { get; }

    public ICollectionView ItemsView { get; }

    public bool IsElevated => AdminGuard.IsElevated;

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!SetProperty(ref _isBusy, value))
            {
                return;
            }

            OnPropertyChanged(nameof(CanInteract));
            OnPropertyChanged(nameof(CanDisableSelected));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public bool CanInteract => !IsBusy;

    public int SelectedCount => Items.Count(i => i.IsSelected);

    public int SelectedEnabledCount => Items.Count(i => i.IsSelected && i.IsEnabled);

    public string DisableSelectedText => $"선택 항목 끄기 ({SelectedEnabledCount})";

    public bool CanDisableSelected => !IsBusy && SelectedEnabledCount > 0;

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public int EnabledCount => Items.Count(i => i.IsEnabled);

    public int DisabledCount => TotalCount - EnabledCount;

    public int TotalCount => Items.Count;

    public string SummaryText => $"{EnabledCount} / {TotalCount} 사용 중";

    /// <summary>영향도 출처 요약 (측정 n · 추정 n).</summary>
    public string ImpactSummaryText
    {
        get
        {
            if (Items.Count == 0)
            {
                return string.Empty;
            }

            var measured = Items.Count(i => i.IsImpactMeasured);
            var estimated = Items.Count(i => i.HasImpact && !i.IsImpactMeasured);
            return measured == 0
                ? $"영향도: 추정 {estimated}개"
                : $"영향도: 측정 {measured}개 · 추정 {estimated}개";
        }
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (!SetProperty(ref _searchText, value))
            {
                return;
            }

            OnPropertyChanged(nameof(HasSearch));
            ApplyFilter();
        }
    }

    public bool HasSearch => !string.IsNullOrWhiteSpace(_searchText);

    /// <summary>All / Enabled / Disabled — 요약 카드를 눌러 바꾼다.</summary>
    public string StateFilter => _stateFilter;

    /// <summary>All / High / Medium / Low — 영향도 칩으로 바꾼다.</summary>
    public string ImpactFilter => _impactFilter;

    public int HighCount => Items.Count(i => i.Impact == StartupImpact.High);

    public int MediumCount => Items.Count(i => i.Impact == StartupImpact.Medium);

    public int LowCount => Items.Count(i => i.Impact == StartupImpact.Low);

    public int UnknownCount => Items.Count(i => i.Impact == StartupImpact.Unknown);

    public string ImpactChipAllText => "영향도 전체";

    public string ImpactChipHighText => $"높음 {HighCount}";

    public string ImpactChipMediumText => $"보통 {MediumCount}";

    public string ImpactChipLowText => $"낮음 {LowCount}";

    public string ImpactChipUnknownText => $"확인 불가 {UnknownCount}";

    public bool IsFiltered => _stateFilter != "All" || _impactFilter != "All" || HasSearch;

    public string VisibleCountText
    {
        get
        {
            var visible = Items.Count(Matches);

            return IsFiltered
                ? $"{visible} / {TotalCount}개 표시"
                : $"{TotalCount}개";
        }
    }

    public bool HasVisibleItems => Items.Any(Matches);

    public ICommand RefreshCommand { get; }
    public ICommand ToggleCommand { get; }
    public ICommand DisableSelectedCommand { get; }
    public ICommand SelectAllCommand { get; }
    public ICommand ClearSelectionCommand { get; }
    public ICommand SelectHighImpactCommand { get; }
    public ICommand SetStateFilterCommand { get; }
    public ICommand SetImpactFilterCommand { get; }
    public ICommand OpenLocationCommand { get; }
    public ICommand ClearSearchCommand { get; }

    private bool Matches(StartupItemViewModel item)
    {
        if (_stateFilter == "Enabled" && !item.IsEnabled)
        {
            return false;
        }

        if (_stateFilter == "Disabled" && item.IsEnabled)
        {
            return false;
        }

        if (_impactFilter != "All")
        {
            var wanted = _impactFilter switch
            {
                "High" => StartupImpact.High,
                "Medium" => StartupImpact.Medium,
                "Low" => StartupImpact.Low,
                "Unknown" => StartupImpact.Unknown,
                _ => (StartupImpact?)null
            };

            if (wanted is not null && item.Impact != wanted)
            {
                return false;
            }
        }

        if (!HasSearch)
        {
            return true;
        }

        var query = _searchText.Trim();

        return item.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)
               || item.Command.Contains(query, StringComparison.CurrentCultureIgnoreCase)
               || item.LocationLabel.Contains(query, StringComparison.CurrentCultureIgnoreCase);
    }

    private void SetStateFilter(string key)
    {
        _stateFilter = key;
        OnPropertyChanged(nameof(StateFilter));
        ApplyFilter();
    }

    private void SetImpactFilter(string key)
    {
        _impactFilter = key;
        OnPropertyChanged(nameof(ImpactFilter));
        ApplyFilter();
    }

    private void OpenLocation(StartupItemViewModel item)
    {
        var path = item.ExecutablePath;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            StatusMessage = $"'{item.Name}' 실행 파일 위치를 찾지 못했습니다.";
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"")
            {
                UseShellExecute = true
            });
            StatusMessage = $"{item.Name}: 탐색기에서 파일 위치를 열었습니다.";
        }
        catch (Exception ex)
        {
            Log.Warn($"파일 위치 열기 실패: {ex.Message}");
            StatusMessage = $"파일 위치를 열지 못했습니다: {ex.Message}";
        }
    }

    private void ApplyFilter()
    {
        OnPropertyChanged(nameof(IsFiltered));
        OnPropertyChanged(nameof(VisibleCountText));
        OnPropertyChanged(nameof(HasVisibleItems));
        ItemsView.Refresh();
    }

    public async Task ActivateAsync()
    {
        if (_activated || IsBusy)
        {
            return;
        }

        _activated = await RefreshAsync();
    }

    private async Task<bool> RefreshAsync()
    {
        IsBusy = true;

        try
        {
            var entries = await Task.Run(_manager.GetEntries);

            Items.Clear();
            foreach (var entry in entries)
            {
                var item = new StartupItemViewModel(entry);
                item.PropertyChanged += OnItemPropertyChanged;
                Items.Add(item);
            }

            RaiseCounts();
            RaiseSelection();
            ApplyFilter();

            StatusMessage = TotalCount == 0
                ? "등록된 시작프로그램이 없습니다."
                : "끄면 다음 로그인부터 실행되지 않으며, 언제든 다시 켤 수 있습니다.";

            await Task.WhenAll(Items.Select(i => i.LoadDetailsAsync()));

            await ApplyImpactsAsync(entries);
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("시작프로그램 조회 실패", ex);
            StatusMessage = $"목록을 불러오지 못했습니다: {ex.Message}";
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>부팅 영향도를 계산해 각 항목에 붙인다. 실패해도 목록은 그대로 쓴다.</summary>
    private async Task ApplyImpactsAsync(IReadOnlyList<StartupEntry> entries)
    {
        try
        {
            var analyzer = new StartupImpactAnalyzer();
            var impacts = await analyzer.AnalyzeAsync(
                entries,
                entry => StartupAppInfo.ResolveExecutable(entry.Command));

            foreach (var item in Items)
            {
                if (impacts.TryGetValue(item.Entry.Id, out var impact))
                {
                    item.SetImpact(impact);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"시작프로그램 영향도 계산 실패: {ex.Message}");
        }

        OnPropertyChanged(nameof(ImpactSummaryText));
        RaiseImpactCounts();

        if (!IsElevated)
        {
            StatusMessage += "\n영향도는 실행 파일 기준 추정값입니다.";
        }
        else if (Items.All(i => !i.IsImpactMeasured))
        {
            StatusMessage += "\n부팅 진단 기록이 없어 영향도는 추정값입니다.";
        }
    }

    private async Task ToggleAsync(StartupItemViewModel item)
    {
        if (item.RequiresAdmin && !IsElevated)
        {
            StatusMessage = $"'{item.Name}'은(는) 모든 사용자 항목이라 관리자 권한이 필요합니다.";
            return;
        }

        item.IsBusy = true;
        var target = !item.IsEnabled;

        try
        {
            var (success, message) = await Task.Run(() =>
                _manager.SetEnabled(item.Entry, target));

            if (success)
            {
                item.IsEnabled = target;
                StatusMessage = $"{item.Name}: {message}";
            }
            else
            {
                StatusMessage = $"{item.Name}: {message}";
                MessageBoxSafe($"{item.Name}\n\n{message}", "변경 실패");
            }

            RaiseCounts();
        }
        catch (Exception ex)
        {
            Log.Error($"{item.Name} 시작프로그램 변경 실패", ex);
            StatusMessage = $"{item.Name}: {ex.Message}";
        }
        finally
        {
            item.IsBusy = false;
        }
    }

    private async Task DisableSelectedAsync()
    {
        var targets = Items.Where(i => i.IsSelected && i.IsEnabled).ToList();
        if (targets.Count == 0)
        {
            StatusMessage = "사용 중인 항목을 선택하세요. (이미 사용 안 함인 항목은 제외됩니다)";
            return;
        }

        var blocked = targets.Count(t => t.RequiresAdmin && !IsElevated);
        var message = $"{targets.Count}개 항목을 사용 안 함으로 바꿉니다.\n삭제되지 않으며 언제든 다시 켤 수 있습니다.";
        if (blocked > 0)
        {
            message += $"\n\n관리자 권한이 필요한 {blocked}개 항목은 건너뜁니다.";
        }

        message += "\n\n계속할까요?";

        if (!ConfirmSafe(message, "시작프로그램 일괄 끄기"))
        {
            return;
        }

        IsBusy = true;
        var changed = 0;
        var failures = new List<string>();

        try
        {
            foreach (var item in targets)
            {
                if (item.RequiresAdmin && !IsElevated)
                {
                    failures.Add($"{item.Name}: 관리자 권한 필요");
                    continue;
                }

                item.IsBusy = true;
                var (success, resultMessage) = await Task.Run(() =>
                    _manager.SetEnabled(item.Entry, false));
                item.IsBusy = false;

                if (success)
                {
                    item.IsEnabled = false;
                    changed++;
                }
                else
                {
                    failures.Add($"{item.Name}: {resultMessage}");
                }
            }

            RaiseCounts();
            StatusMessage = failures.Count == 0
                ? $"{changed}개 항목을 사용 안 함으로 변경했습니다."
                : $"{changed}개 변경 · {failures.Count}개 실패 ({failures[0]})";

            foreach (var failure in failures)
            {
                Log.Warn($"시작프로그램 일괄 끄기 실패 → {failure}");
            }
        }
        catch (Exception ex)
        {
            Log.Error("시작프로그램 일괄 끄기 실패", ex);
            StatusMessage = $"일괄 끄기 중 오류: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void SelectHighImpact()
    {
        foreach (var item in Items)
        {
            item.IsSelected = item.IsEnabled && item.Impact == StartupImpact.High;
        }

        RaiseSelection();
        StatusMessage = HighCount == 0
            ? "영향도 '높음'인 사용 중 항목이 없습니다."
            : $"영향도 '높음'인 사용 중 항목 {SelectedCount}개를 선택했습니다.";
    }

    private void SelectAll()
    {
        foreach (var item in Items)
        {
            item.IsSelected = true;
        }

        RaiseSelection();
    }

    private void ClearSelection()
    {
        foreach (var item in Items)
        {
            item.IsSelected = false;
        }

        RaiseSelection();
    }

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(StartupItemViewModel.IsEnabled))
        {
            ApplyFilter();
        }

        if (e.PropertyName is nameof(StartupItemViewModel.IsSelected) or nameof(StartupItemViewModel.IsEnabled))
        {
            RaiseSelection();
        }
    }

    private void RaiseSelection()
    {
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(SelectedEnabledCount));
        OnPropertyChanged(nameof(DisableSelectedText));
        OnPropertyChanged(nameof(CanDisableSelected));
        CommandManager.InvalidateRequerySuggested();
    }

    private void RaiseCounts()
    {
        OnPropertyChanged(nameof(EnabledCount));
        OnPropertyChanged(nameof(DisabledCount));
        OnPropertyChanged(nameof(TotalCount));
        OnPropertyChanged(nameof(SummaryText));
        RaiseImpactCounts();
    }

    private void RaiseImpactCounts()
    {
        OnPropertyChanged(nameof(HighCount));
        OnPropertyChanged(nameof(MediumCount));
        OnPropertyChanged(nameof(LowCount));
        OnPropertyChanged(nameof(UnknownCount));
        OnPropertyChanged(nameof(ImpactChipHighText));
        OnPropertyChanged(nameof(ImpactChipMediumText));
        OnPropertyChanged(nameof(ImpactChipLowText));
        OnPropertyChanged(nameof(ImpactChipUnknownText));
    }

    private static bool ConfirmSafe(string message, string title) =>
        System.Windows.MessageBox.Show(message, title,
            System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question,
            System.Windows.MessageBoxResult.No) ==
        System.Windows.MessageBoxResult.Yes;

    private static void MessageBoxSafe(string message, string title) =>
        System.Windows.MessageBox.Show(message, title,
            System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
}
