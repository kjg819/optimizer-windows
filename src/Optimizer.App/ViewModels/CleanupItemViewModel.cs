using System.Windows.Media;
using Optimizer.Core.Cleanup;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Tweaks;
using Optimizer.Infrastructure;

namespace Optimizer.ViewModels;

public sealed class CleanupItemViewModel : ObservableObject
{
    private bool _isSelected;
    private bool _isBusy;
    private bool _isAvailable;
    private long _bytes;
    private int _files;
    private bool _isScanned;
    private string? _message;
    private bool _canSelect = true;
    private ImageSource? _icon;

    public CleanupItemViewModel(CleanupTarget target)
    {
        Target = target;
        _isSelected = target.DefaultEnabled;
        // 실제 경로 확인은 CleanupViewModel이 백그라운드에서 수행한다.
        // (첫 진입·'이 PC에 있는 항목만' 토글 때 UI가 멈추지 않도록)
        _isAvailable = true;
    }

    public CleanupTarget Target { get; }

    /// <summary>
    /// 경로 존재 여부. 스캔할 때마다 다시 확인한다.
    /// (앱을 켠 뒤 설치·실행된 프로그램의 캐시도 이번 스캔에서 목록에 나타나도록)
    /// </summary>
    public bool IsAvailable
    {
        get => _isAvailable;
        private set
        {
            if (SetProperty(ref _isAvailable, value))
            {
                OnPropertyChanged(nameof(SizeText));
            }
        }
    }

    /// <summary>경로 존재 여부를 다시 확인한다. 값이 바뀌면 true.</summary>
    public bool RefreshAvailability()
    {
        var next = Target.IsAvailable;
        if (next == _isAvailable)
        {
            return false;
        }

        IsAvailable = next;
        return true;
    }

    /// <summary>백그라운드에서 확인한 경로 존재 여부를 반영한다. 값이 바뀌면 true.</summary>
    public bool SetAvailable(bool available)
    {
        if (available == _isAvailable)
        {
            return false;
        }

        IsAvailable = available;
        return true;
    }

    public string Name => Target.Name;

    public string Initial => string.IsNullOrEmpty(Name) ? "?" : Name[..1];

    /// <summary>아이콘이 없을 때 표시할 글리프. 없으면 첫 글자를 쓴다.</summary>
    public string AvatarText => CleanupGlyphs.For(Target.Id) ?? Initial;

    /// <summary>글리프는 전용 아이콘 글꼴로, 글자는 본문 글꼴로 그린다.</summary>
    public string AvatarFontFamily => CleanupGlyphs.For(Target.Id) is null
        ? "Segoe UI Variable Text, Segoe UI, Malgun Gothic"
        : "Segoe Fluent Icons, Segoe MDL2 Assets";

    public ImageSource? Icon => _icon;

    public bool HasIcon => _icon is not null;

    /// <summary>앱/폴더 아이콘을 백그라운드에서 읽는다. 실패하면 글자 아바타로 남는다.</summary>
    public async Task LoadIconAsync()
    {
        ImageSource? icon;

        try
        {
            switch (Target.Id)
            {
                case "recycle.bin":
                    icon = await Task.Run(ShellIcons.LoadRecycleBin);
                    break;
                case "wu.download":
                case "deliveryopt.cache":
                    icon = GlyphIcons.CreateWindowsUpdate();
                    break;
                case "temp.windows":
                case "logs.cbs":
                case "windows.old":
                case "upgrade.leftovers":
                    icon = GlyphIcons.CreateWindowsLogo();
                    break;
                default:
                    var path = CleanupIcons.Resolve(Target);

                    // 1) 설치된 앱의 실제 아이콘  2) 내장 브랜드 로고  3) 첫 글자 아바타
                    icon = path is not null
                        ? await Task.Run(() => ShellIcons.Load(path))
                        : BrandIcons.Create(Target.Id);
                    break;
            }

            // 아이콘을 얻지 못하면 화면은 첫 글자 아바타를 보여준다.
            if (icon is null)
            {
                return;
            }

            _icon = icon;
            OnPropertyChanged(nameof(Icon));
            OnPropertyChanged(nameof(HasIcon));
        }
        catch (Exception ex)
        {
            // 아이콘은 장식이다. 실패해도 항목 자체는 정상 동작해야 한다.
            Log.Warn($"아이콘 로드 실패({Target.Id}): {ex.Message}");
        }
    }

    public string Description => Target.Description;

    /// <summary>글자 아바타 색상을 고르는 키 (Temp / Cache / Recycle).</summary>
    public string CategoryKey => Target.Category switch
    {
        CleanupCategory.Temp => "Temp",
        CleanupCategory.RecycleBin => "Recycle",
        _ => "Cache"
    };
    public string RiskLabel => TweakLabels.Risk(Target.Risk);

    public RiskLevel Risk => Target.Risk;

    public CleanupCategory Category => Target.Category;

    /// <summary>휴지통은 파일 목록 대신 안내를 표시하므로 세부 정보 버튼을 숨긴다.
    /// 정리 실패 상세가 있으면 이유를 보여줘야 하므로 표시한다.</summary>
    public bool CanShowDetails => Target.Kind != CleanupKind.RecycleBin || HasFailureDetails;

    public bool RequiresAdmin => Target.RequiresAdmin;

    public string? EffectNote => Target.EffectNote;

    public bool HasEffectNote => !string.IsNullOrWhiteSpace(Target.EffectNote);

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public bool CanSelect
    {
        get => _canSelect;
        set => SetProperty(ref _canSelect, value);
    }

    public bool IsBusy => _isBusy;

    public bool IsScanned => _isScanned;

    public long Bytes => _bytes;

    public int FileCount => _files;

    /// <summary>스캔 전·취소로 확인하지 못한 항목은 '미확인'으로 표시한다.</summary>
    public string SizeText => _isScanned
        ? Format.Bytes(_bytes)
        : IsAvailable ? "미확인" : "—";

    public string FileCountText => _isScanned ? $"{_files:N0}개" : string.Empty;

    public string? Message
    {
        get => _message;
        private set => SetProperty(ref _message, value);
    }

    private IReadOnlyList<CleanupFailure> _failures = Array.Empty<CleanupFailure>();
    private int _failureTotal;
    private int _inUseCount;
    private int _deniedCount;
    private long _skippedBytes;
    private int _errorCount;
    private bool _failureDetailsTruncated;

    /// <summary>마지막 정리에서 지우지 못한 파일 목록 (엔진이 수집한 범위).</summary>
    public IReadOnlyList<CleanupFailure> Failures => _failures;

    /// <summary>마지막 정리에서 건너뛴 전체 파일 수.</summary>
    public int FailureTotal => _failureTotal;

    public int InUseCount => _inUseCount;

    public int DeniedCount => _deniedCount;

    /// <summary>건너뛴 파일의 총 용량.</summary>
    public long SkippedBytes => _skippedBytes;

    /// <summary>정리 중 발생한 오류 수.</summary>
    public int ErrorCount => _errorCount;

    /// <summary>Windows 보호 등 나머지 이유로 건너뛴 수.</summary>
    public int ProtectedCount => Math.Max(0, _failureTotal - _inUseCount - _deniedCount);

    public bool HasFailureDetails => _failureTotal > 0;

    public bool FailureDetailsTruncated => _failureDetailsTruncated;

    /// <summary>마지막 정리 결과의 실패 상세를 저장한다.</summary>
    public void SetCleanupResult(CleanupExecuteResult result)
    {
        _failures = result.FailedFiles;
        _failureTotal = result.SkippedFiles;
        _inUseCount = result.InUseFiles;
        _deniedCount = result.DeniedFiles;
        _skippedBytes = result.SkippedBytes;
        _errorCount = result.Errors.Count;
        _failureDetailsTruncated = result.FailureDetailsTruncated;

        // 삭제된 만큼 남은 용량을 줄여, 취소·성공 직후에도 항목 수치가 실제와 맞게 한다.
        var bytes = Math.Max(0, _bytes - result.FreedBytes);
        if (bytes != _bytes)
        {
            _bytes = bytes;
            OnPropertyChanged(nameof(Bytes));
            OnPropertyChanged(nameof(SizeText));
        }

        var files = Math.Max(0, _files - result.DeletedFiles);
        if (files != _files)
        {
            _files = files;
            OnPropertyChanged(nameof(FileCount));
            OnPropertyChanged(nameof(FileCountText));
        }

        NotifyFailureState();
    }

    /// <summary>관리자 권한이 없어 대상 전체를 건너뛴 상태를 기록한다.</summary>
    public void SetAdminSkipped()
    {
        SetCleanupResult(new CleanupExecuteResult(
            Target.Id,
            FreedBytes: 0,
            DeletedFiles: 0,
            SkippedFiles: FileCount,
            Errors: Array.Empty<string>(),
            SkippedBytes: Bytes,
            InUseFiles: 0,
            DeniedFiles: FileCount));
    }

    /// <summary>새 스캔을 시작할 때 이전 정리 실패 상세를 지운다.</summary>
    public void ClearFailureDetails()
    {
        if (_failureTotal == 0 && _failures.Count == 0)
        {
            return;
        }

        _failures = Array.Empty<CleanupFailure>();
        _failureTotal = 0;
        _inUseCount = 0;
        _deniedCount = 0;
        _skippedBytes = 0;
        _errorCount = 0;
        _failureDetailsTruncated = false;
        NotifyFailureState();
    }

    private void NotifyFailureState()
    {
        OnPropertyChanged(nameof(Failures));
        OnPropertyChanged(nameof(FailureTotal));
        OnPropertyChanged(nameof(InUseCount));
        OnPropertyChanged(nameof(DeniedCount));
        OnPropertyChanged(nameof(SkippedBytes));
        OnPropertyChanged(nameof(ErrorCount));
        OnPropertyChanged(nameof(ProtectedCount));
        OnPropertyChanged(nameof(HasFailureDetails));
        OnPropertyChanged(nameof(FailureDetailsTruncated));
        OnPropertyChanged(nameof(CanShowDetails));
    }

    public void SetScanResult(long bytes, int files)
    {
        _bytes = bytes;
        _files = files;
        _isScanned = true;

        OnPropertyChanged(nameof(Bytes));
        OnPropertyChanged(nameof(FileCount));
        OnPropertyChanged(nameof(SizeText));
        OnPropertyChanged(nameof(FileCountText));
        OnPropertyChanged(nameof(IsScanned));
    }

    public void ResetScan()
    {
        _bytes = 0;
        _files = 0;
        _isScanned = false;
        ClearFailureDetails();

        OnPropertyChanged(nameof(Bytes));
        OnPropertyChanged(nameof(FileCount));
        OnPropertyChanged(nameof(SizeText));
        OnPropertyChanged(nameof(FileCountText));
        OnPropertyChanged(nameof(IsScanned));
    }

    public void SetBusy(bool busy) => SetProperty(ref _isBusy, busy, nameof(IsBusy));

    public void Report(string? message) => Message = message;
}
