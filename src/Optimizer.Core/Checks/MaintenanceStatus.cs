using Microsoft.Win32;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Checks;

/// <summary>
/// Windows 자동 유지 관리 상태. 검사·수정·대시보드가 같은 판정을 쓰도록 한 곳에 모은다.
/// </summary>
public static class MaintenanceStatus
{
    public const string KeyPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Schedule\Maintenance";
    public const string ValueName = "MaintenanceDisabled";

    /// <summary>
    /// true = 켜짐, false = 꺼짐, null = 읽지 못함.
    /// 값이 없으면 Windows 기본값(켜짐)으로 본다.
    /// </summary>
    public static bool? IsEnabled() => TryRead(out var value) ? value is null or 0 : null;

    /// <summary>레지스트리 원시 값을 읽는다. 값이 없으면 <paramref name="value"/>가 null.</summary>
    public static bool TryRead(out int? value)
    {
        value = null;

        try
        {
            using var baseKey = RegistryValueCodec.OpenBase(RegistryHive.LocalMachine);
            using var key = baseKey.OpenSubKey(KeyPath, writable: false);

            if (key?.GetValue(ValueName) is int raw)
            {
                value = raw;
            }

            return true;
        }
        catch (Exception ex)
        {
            Log.Warn($"자동 유지 관리 설정 읽기 실패: {ex.Message}");
            return false;
        }
    }
}
