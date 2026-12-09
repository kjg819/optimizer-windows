using Microsoft.Win32;

namespace Optimizer.Core.Infrastructure;

public sealed record SystemProfile(
    string OsName,
    string CpuName,
    string GpuName,
    string MachineName,
    string UptimeText);

/// <summary>레지스트리 기반 시스템 정보 조회 (WMI 의존성 없음).</summary>
public static class SystemInfoProvider
{
    private const string CurrentVersionKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
    private const string CpuKey = @"HARDWARE\DESCRIPTION\System\CentralProcessor\0";
    private const string GpuClassKey = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";

    public static SystemProfile Read()
    {
        return new SystemProfile(
            ReadOsName(),
            ReadString(Registry.LocalMachine, CpuKey, "ProcessorNameString")?.Trim() ?? "알 수 없음",
            ReadGpuName(),
            Environment.MachineName,
            FormatUptime(TimeSpan.FromMilliseconds(Environment.TickCount64)));
    }

    private static string ReadOsName()
    {
        var product = ReadString(Registry.LocalMachine, CurrentVersionKey, "ProductName") ?? "Windows";
        var display = ReadString(Registry.LocalMachine, CurrentVersionKey, "DisplayVersion");
        var build = ReadString(Registry.LocalMachine, CurrentVersionKey, "CurrentBuild");
        var ubr = ReadInt(Registry.LocalMachine, CurrentVersionKey, "UBR");

        // 빌드 22000 이상이면 Windows 11인데 ProductName은 "Windows 10 ..."으로 남아 있다.
        if (int.TryParse(build, out var buildNumber) && buildNumber >= 22000)
        {
            product = product.Replace("Windows 10", "Windows 11");
        }

        var version = string.IsNullOrWhiteSpace(display) ? string.Empty : $" {display}";
        var buildText = string.IsNullOrWhiteSpace(build)
            ? string.Empty
            : ubr is > 0 ? $" (빌드 {build}.{ubr})" : $" (빌드 {build})";

        return $"{product}{version}{buildText}".Trim();
    }

    private static string ReadGpuName()
    {
        try
        {
            using var classKey = Registry.LocalMachine.OpenSubKey(GpuClassKey);
            if (classKey is null)
            {
                return "알 수 없음";
            }

            foreach (var subName in classKey.GetSubKeyNames())
            {
                if (!int.TryParse(subName, out _))
                {
                    continue;
                }

                using var sub = classKey.OpenSubKey(subName);
                var name = sub?.GetValue("DriverDesc") as string;
                if (!string.IsNullOrWhiteSpace(name))
                {
                    return name;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"GPU 정보 조회 실패: {ex.Message}");
        }

        return "알 수 없음";
    }

    public static string FormatUptime(TimeSpan uptime)
    {
        if (uptime.TotalDays >= 1)
        {
            return $"{(int)uptime.TotalDays}일 {uptime.Hours}시간";
        }

        return uptime.TotalHours >= 1
            ? $"{(int)uptime.TotalHours}시간 {uptime.Minutes}분"
            : $"{Math.Max(1, uptime.Minutes)}분";
    }

    private static string? ReadString(RegistryKey root, string path, string name)
    {
        try
        {
            using var key = root.OpenSubKey(path);
            return key?.GetValue(name) as string;
        }
        catch
        {
            return null;
        }
    }

    private static int? ReadInt(RegistryKey root, string path, string name)
    {
        try
        {
            using var key = root.OpenSubKey(path);
            return key?.GetValue(name) as int?;
        }
        catch
        {
            return null;
        }
    }
}
