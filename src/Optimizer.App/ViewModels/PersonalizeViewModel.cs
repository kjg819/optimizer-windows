using System.Collections.ObjectModel;
using System.Windows.Input;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Journal;
using Optimizer.Core.Settings;
using Optimizer.Core.Tweaks;
using Optimizer.Infrastructure;

namespace Optimizer.ViewModels;

public sealed class PersonalizeViewModel : ObservableObject, IRunningWorkSource
{
    private readonly JournalStore _journal;
    private readonly TweakContext _context;
    private readonly IReadOnlyList<ITweak> _settings;
    private bool _isBusy;
    private bool _initialized;
    private string _statusMessage = "항목 상태를 확인하는 중…";

    public PersonalizeViewModel() : this(SettingsCatalog.CreateAll(), JournalStore.Shared)
    {
    }

    internal PersonalizeViewModel(IReadOnlyList<ITweak> settings, JournalStore journal)
    {
        _journal = journal;
        _context = new TweakContext(_journal);
        _settings = settings;
        Items = new ObservableCollection<TweakItemViewModel>(
            _settings
                .Where(t => !SettingsCatalog.HiddenIds.Contains(t.Id))
                .Select(t => new TweakItemViewModel(t)));

        RefreshCommand = new AsyncRelayCommand(() => RefreshStatesAsync(true), () => !IsBusy);
        ToggleCommand = new AsyncRelayCommand<TweakItemViewModel>(ToggleAsync, item => item.CanToggle && !IsBusy);
        ResetAllCommand = new AsyncRelayCommand(() => ResetAllAsync(), () => !IsBusy);
    }

    public ObservableCollection<TweakItemViewModel> Items { get; }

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
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public bool CanInteract => !IsBusy;

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public string AppliedText => $"{Items.Count(i => i.IsApplied)} / {Items.Count} 적용";

    public ICommand RefreshCommand { get; }
    public ICommand ToggleCommand { get; }
    public ICommand ResetAllCommand { get; }

    public async Task ActivateAsync()
    {
        if (_initialized)
        {
            await RefreshStatesAsync(announce: false);
            return;
        }

        _initialized = true;
        await RefreshStatesAsync(announce: false);
    }

    private async Task RefreshStatesAsync(bool announce)
    {
        IsBusy = true;

        try
        {
            var started = DateTime.UtcNow;
            await TweakStateLoader.LoadAsync(Items);

            RaiseCounts();
            StatusMessage = announce
                ? $"상태를 새로 고쳤습니다. {AppliedText}."
                : "항목을 켜면 즉시 적용되고, 다시 누르면 원래 값으로 돌아갑니다.";

            var elapsed = (int)(DateTime.UtcNow - started).TotalMilliseconds;
            Log.Info($"Windows 설정 상태 확인 완료: {Items.Count}개, {elapsed}ms");
        }
        catch (Exception ex)
        {
            Log.Error("Windows 설정 상태 확인 실패", ex);
            StatusMessage = $"상태 확인 중 오류: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ToggleAsync(TweakItemViewModel item)
    {
        if (item.RequiresAdmin && !IsElevated)
        {
            StatusMessage = $"'{item.Title}'은(는) 관리자 권한이 필요합니다.";
            return;
        }

        item.SetBusy(true);

        try
        {
            var result = item.IsApplied
                ? await Task.Run(() => item.Tweak.RevertAsync(_context))
                : await Task.Run(() => item.Tweak.ApplyAsync(_context));

            item.Report(result.Message);
            StatusMessage = $"{item.Title}: {result.Message}";

            item.SetState(await Task.Run(() => item.Tweak.CheckAsync()));
            RaiseCounts();
        }
        catch (Exception ex)
        {
            Log.Error($"{item.Title} 처리 실패", ex);
            StatusMessage = $"{item.Title}: {ex.Message}";
        }
        finally
        {
            item.SetBusy(false);
        }
    }

    public async Task ResetAllAsync() => await ResetAllAsync(confirm: true);

    internal async Task ResetAllAsync(bool confirm)
    {
        if (confirm)
        {
            var answer = System.Windows.MessageBox.Show(
                "모든 Windows 설정 항목을 Windows 기본값으로 되돌립니다.\n이 앱으로 바꾼 값은 기록된 원래 값으로 복원됩니다.\n\n계속할까요?",
                "Windows 기본값으로 초기화",
                System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question,
                System.Windows.MessageBoxResult.No);

            if (answer != System.Windows.MessageBoxResult.Yes)
            {
                return;
            }
        }

        IsBusy = true;
        var failed = 0;

        try
        {
            foreach (var item in Items)
            {
                if (item.RequiresAdmin && !IsElevated)
                {
                    continue;
                }

                item.SetBusy(true);
                try
                {
                    var result = await Task.Run(() => item.Tweak.RevertAsync(_context));
                    item.Report(result.Message);

                    if (!result.IsSuccess)
                    {
                        failed++;
                    }

                    item.SetState(await Task.Run(() => item.Tweak.CheckAsync()));
                }
                catch (Exception ex)
                {
                    failed++;
                    item.Report(ex.Message);
                    Log.Warn($"{item.Title} 초기화 예외: {ex.Message}");
                }
                finally
                {
                    item.SetBusy(false);
                }
            }

            // 숨긴 중복 항목도 저널 기록이 있으면 함께 되돌린다.
            foreach (var tweak in _settings.Where(t => SettingsCatalog.HiddenIds.Contains(t.Id)))
            {
                if (tweak.RequiresAdmin && !IsElevated)
                {
                    continue;
                }

                var result = await Task.Run(() => tweak.RevertAsync(_context));
                if (!result.IsSuccess)
                {
                    failed++;
                }
            }

            RaiseCounts();
            StatusMessage = failed == 0
                ? "모든 설정을 Windows 기본값으로 되돌렸습니다."
                : $"일부 항목을 되돌리지 못했습니다({failed}개). 로그를 확인하세요.";
        }
        catch (Exception ex)
        {
            Log.Error("Windows 설정 초기화 실패", ex);
            StatusMessage = $"초기화 중 오류: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void RaiseCounts()
    {
        OnPropertyChanged(nameof(AppliedText));
        CommandManager.InvalidateRequerySuggested();
    }
}
