using System.Windows.Media;
using Optimizer.Core.Startup;
using Optimizer.Infrastructure;

namespace Optimizer.ViewModels;

public sealed class StartupItemViewModel : ObservableObject
{
    private bool _isEnabled;
    private bool _isBusy;
    private bool _isSelected;
    private ImageSource? _icon;
    private string? _description;
    private string? _publisher;
    private string? _executablePath;
    private string? _suspicion;
    private StartupImpactResult _impact = StartupImpactResult.Unknown("영향도를 계산하는 중입니다.");

    public StartupItemViewModel(StartupEntry entry)
    {
        Entry = entry;
        _isEnabled = entry.IsEnabled;
        _suspicion = StartupSuspicion.Describe(entry.Command);
    }

    public StartupEntry Entry { get; }

    public string Name => Entry.Name;

    /// <summary>앱을 구분하기 어려울 때 첫 글자 대체 아이콘으로 쓴다.</summary>
    public string Initial => string.IsNullOrEmpty(Name) ? "?" : Name[..1].ToUpperInvariant();

    public string Command => Entry.Command;

    public string LocationLabel => Entry.LocationLabel;

    public bool RequiresAdmin => Entry.RequiresAdmin;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (!SetProperty(ref _isEnabled, value))
            {
                return;
            }

            OnPropertyChanged(nameof(StateText));
            OnPropertyChanged(nameof(ActionText));
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        set
        {
            if (!SetProperty(ref _isBusy, value))
            {
                return;
            }

            OnPropertyChanged(nameof(CanToggle));
            OnPropertyChanged(nameof(StateText));
        }
    }

    public bool CanToggle => !_isBusy;

    /// <summary>부팅 영향도.</summary>
    public StartupImpact Impact => _impact.Impact;

    public bool IsImpactMeasured => _impact.Measured;

    public string ImpactLabel => _impact.Impact switch
    {
        StartupImpact.Low => "낮음",
        StartupImpact.Medium => "보통",
        StartupImpact.High => "높음",
        _ => "확인 불가"
    };

    /// <summary>XAML 색상 트리거용 키 (Low/Medium/High/Unknown).</summary>
    public string ImpactKey => _impact.Impact switch
    {
        StartupImpact.Low => "Low",
        StartupImpact.Medium => "Medium",
        StartupImpact.High => "High",
        _ => "Unknown"
    };

    public bool HasImpact => _impact.Impact != StartupImpact.Unknown;

    /// <summary>측정값이면 Windows 부팅 진단 로그, 아니면 실행 파일 기반 추정임을 밝힌다.</summary>
    public string ImpactToolTip => (_impact.Measured ? "측정값 · " : "추정값 · ") + _impact.Reason;

    public void SetImpact(StartupImpactResult result)
    {
        _impact = result;

        OnPropertyChanged(nameof(Impact));
        OnPropertyChanged(nameof(IsImpactMeasured));
        OnPropertyChanged(nameof(ImpactLabel));
        OnPropertyChanged(nameof(ImpactKey));
        OnPropertyChanged(nameof(HasImpact));
        OnPropertyChanged(nameof(ImpactToolTip));
    }

    public string StateText => _isBusy ? "처리 중…" : _isEnabled ? "사용" : "사용 안 함";

    public string ActionText => _isEnabled ? "사용 안 함" : "사용";

    /// <summary>실행 파일 아이콘. 없으면 null.</summary>
    public ImageSource? Icon => _icon;

    public bool HasIcon => _icon is not null;

    /// <summary>해석된 실행 파일 경로 (탐색기에서 위치 열기용).</summary>
    public string? ExecutablePath => _executablePath;

    /// <summary>예: "Realtek Audio Console · Realtek Semiconductor Corp."</summary>
    public string InfoText
    {
        get
        {
            var parts = new List<string>();

            if (!string.IsNullOrWhiteSpace(_description) &&
                !string.Equals(_description, Name, StringComparison.OrdinalIgnoreCase))
            {
                parts.Add(_description);
            }

            if (!string.IsNullOrWhiteSpace(_publisher))
            {
                parts.Add(_publisher);
            }

            return string.Join(" · ", parts);
        }
    }

    public bool HasInfo => InfoText.Length > 0;

    /// <summary>임시·다운로드 폴더 실행 등 흔한 위험 신호가 있는지.</summary>
    public bool HasSuspicion => _suspicion is not null;

    public string SuspicionText => _suspicion ?? string.Empty;

    public string ToolTipText
    {
        get
        {
            var lines = new List<string> { Command };

            if (!string.IsNullOrWhiteSpace(_suspicion))
            {
                lines.Add($"주의: {_suspicion}");
            }

            if (!string.IsNullOrWhiteSpace(_executablePath))
            {
                lines.Add($"실행 파일: {_executablePath}");
            }

            if (!string.IsNullOrWhiteSpace(_publisher))
            {
                lines.Add($"제조사: {_publisher}");
            }

            return string.Join(Environment.NewLine, lines);
        }
    }

    /// <summary>아이콘·설명을 백그라운드에서 읽어 채운다.</summary>
    public async Task LoadDetailsAsync()
    {
        StartupAppInfo.Details details;
        try
        {
            details = await Task.Run(() => StartupAppInfo.Load(Entry));
        }
        catch
        {
            return;
        }

        _icon = details.Icon;
        _description = details.Description;
        _publisher = details.Publisher;
        _executablePath = details.ExecutablePath;
        _suspicion = StartupSuspicion.Describe(Entry.Command, details.ExecutablePath);

        OnPropertyChanged(nameof(Icon));
        OnPropertyChanged(nameof(HasIcon));
        OnPropertyChanged(nameof(ExecutablePath));
        OnPropertyChanged(nameof(InfoText));
        OnPropertyChanged(nameof(HasInfo));
        OnPropertyChanged(nameof(HasSuspicion));
        OnPropertyChanged(nameof(SuspicionText));
        OnPropertyChanged(nameof(ToolTipText));
    }
}
