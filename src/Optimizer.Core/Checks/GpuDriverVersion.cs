using System.Globalization;

namespace Optimizer.Core.Checks;

/// <summary>GPU 한 개의 드라이버 정보.</summary>
public sealed record GpuDriverInfo(
    string Name,
    string Vendor,
    string RawVersion,
    string DisplayVersion,
    DateTime Date,
    long MemoryBytes = 0)
{
    /// <summary>
    /// 외장 GPU를 먼저 고르기 위한 순위. 내장 Intel보다 NVIDIA·AMD를 앞세운다.
    /// </summary>
    public int VendorRank => Vendor switch
    {
        "NVIDIA" => 0,
        "AMD" => 0,
        "Intel" => 1,
        _ => 2
    };
}

/// <summary>
/// 벤더별 드라이버 버전 표기. Windows가 주는 <c>DriverVersion</c>은 벤더마다 의미가 다르다.
/// NVIDIA는 공개 버전으로 변환할 수 있지만, AMD·Intel은 변환 규칙이 없어 Windows 표기를 그대로 쓴다.
/// </summary>
public static class GpuDriverVersion
{
    private const string Nvidia = "NVIDIA";
    private const string Amd = "AMD";
    private const string Intel = "Intel";

    /// <summary>레지스트리 값으로 표시용 드라이버 정보를 만든다. GPU가 아니면 null.</summary>
    public static GpuDriverInfo? Create(
        string? name,
        string? provider,
        string? rawVersion,
        string? date,
        long memoryBytes = 0)
    {
        var vendor = DetectVendor(provider);
        if (vendor is null || string.IsNullOrWhiteSpace(rawVersion))
        {
            return null;
        }

        if (!DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return null;
        }

        // AMD의 Adrenalin 표기(예: 26.9.1)는 Windows 버전과 체계가 달라 공개된 변환 규칙이 없다.
        // 레지스트리에 남는 CNVersion도 내부 빌드 번호여서 사용자가 부르는 버전과 다르다.
        // 그래서 NVIDIA만 변환하고 나머지는 장치 관리자와 같은 Windows 표기를 그대로 쓴다.
        var display = vendor == Nvidia
            ? NvidiaMarketingVersion(rawVersion) ?? rawVersion.Trim()
            : rawVersion.Trim();

        return new GpuDriverInfo(
            string.IsNullOrWhiteSpace(name) ? vendor : name.Trim(),
            vendor,
            rawVersion.Trim(),
            display,
            parsed,
            memoryBytes);
    }

    /// <summary>
    /// NVIDIA Windows 버전(예: <c>32.0.15.8194</c>)을 공개 버전(<c>581.94</c>)으로 바꾼다.
    /// 규칙: 숫자만 남긴 뒤 마지막 5자리를 세 자리·두 자리로 나눈다.
    /// </summary>
    public static string? NvidiaMarketingVersion(string? rawVersion)
    {
        if (string.IsNullOrWhiteSpace(rawVersion))
        {
            return null;
        }

        var digits = new string(rawVersion.Where(char.IsDigit).ToArray());
        if (digits.Length < 5)
        {
            return null;
        }

        var tail = digits[^5..];
        return $"{tail[..3]}.{tail[3..]}";
    }

    /// <summary>제조사 이름에서 벤더를 판별한다. Microsoft 기본 표시 어댑터 등은 null.</summary>
    public static string? DetectVendor(string? provider)
    {
        if (string.IsNullOrWhiteSpace(provider))
        {
            return null;
        }

        if (provider.Contains(Nvidia, StringComparison.OrdinalIgnoreCase))
        {
            return Nvidia;
        }

        if (provider.Contains("Advanced Micro", StringComparison.OrdinalIgnoreCase) ||
            provider.Contains(Amd, StringComparison.OrdinalIgnoreCase))
        {
            return Amd;
        }

        return provider.Contains(Intel, StringComparison.OrdinalIgnoreCase) ? Intel : null;
    }

    /// <summary>
    /// 여러 GPU 중 표시할 하나를 고른다.
    /// 전용 메모리가 큰 순 → 외장 우선 → 이름 순. (노트북·내장 그래픽이 있는 데스크톱에서
    /// 알파벳 순으로 먼저 잡히던 내장 GPU를 고르지 않게 한다)
    /// </summary>
    public static GpuDriverInfo? Preferred(IEnumerable<GpuDriverInfo> candidates) =>
        candidates
            .OrderByDescending(c => c.MemoryBytes)
            .ThenBy(c => c.VendorRank)
            .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
}
