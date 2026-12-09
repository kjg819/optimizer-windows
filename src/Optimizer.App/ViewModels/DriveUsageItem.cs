using Optimizer.Infrastructure;

namespace Optimizer.ViewModels;

/// <summary>파일 정리 화면에 표시할 드라이브 사용량.</summary>
public sealed class DriveUsageItem : ObservableObject
{
    private string _recycleText = "휴지통 확인 중…";

    public DriveUsageItem(
        string name,
        bool isSystem,
        double usedPercent,
        long freeBytes,
        long totalBytes)
    {
        Name = name;
        IsSystem = isSystem;
        UsedPercent = usedPercent;
        FreeText = $"{Format.Bytes(freeBytes)} 여유";
        CapacityText = $"전체 {Format.Bytes(totalBytes)}";
    }

    public string Name { get; }

    public bool IsSystem { get; }

    public double UsedPercent { get; }

    public string FreeText { get; }

    public string CapacityText { get; }

    public string UsedText => $"{UsedPercent:0}% 사용";

    /// <summary>예: "휴지통 1.2 GB".</summary>
    public string RecycleText
    {
        get => _recycleText;
        set => SetProperty(ref _recycleText, value);
    }
}
