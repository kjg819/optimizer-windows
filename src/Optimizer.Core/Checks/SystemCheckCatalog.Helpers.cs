using System.Globalization;
using System.Net.NetworkInformation;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Optimizer.Core.Cleanup;
using Optimizer.Core.Infrastructure;
using Optimizer.Core.Monitoring;
using Optimizer.Core.Startup;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Checks;

/// <summary>시스템 검사 카탈로그의 조회·판정 도우미. 등록 데이터와 분리해 둔다.</summary>
public static partial class SystemCheckCatalog
{
    private static SystemCheck Firewall(string id, string title, string profile) => new(
        id, title, CheckCategory.Security, "Windows 방화벽이 켜져 있는지 확인합니다.",
        _ =>
        {
            var enabled = ReadInt(RegistryHive.LocalMachine, $@"{FirewallPolicy}\{profile}", "EnableFirewall");

            return enabled == 0
                ? Task.FromResult(CheckResult.Fail("방화벽 꺼짐", "Windows 보안 > 방화벽 및 네트워크 보호에서 켜세요."))
                : Task.FromResult(CheckResult.Pass("방화벽 켜짐"));
        });

    private static async Task<ProcessOutput> PsAsync(
        string script,
        int timeoutMs,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        return await Task.Run(() => ProcessRunner.RunPowerShell(
            script,
            timeoutMs,
            ct), ct);
    }

    /// <summary>설치된 메모리 모듈 수와 슬롯 수를 읽는다. 슬롯 수를 모르면 0.</summary>
    private static async Task<(int Modules, int Slots)?> ReadMemoryLayoutAsync(CancellationToken ct)
    {
        var result = await PsAsync(
            "$m=@(Get-CimInstance Win32_PhysicalMemory).Count; $s=[int](Get-CimInstance Win32_PhysicalMemoryArray).MemoryDevices; '{0}|{1}' -f $m,$s",
            20000,
            ct);

        var match = Regex.Match(result.Output, @"^\s*(\d+)\|(\d+)\s*$", RegexOptions.Multiline);

        return match.Success
            ? (int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
               int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture))
            : null;
    }

    private static object? Read(RegistryHive hive, string path, string name)
    {
        try
        {
            using var baseKey = RegistryValueCodec.OpenBase(hive);
            using var key = baseKey.OpenSubKey(path, writable: false);
            return key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        }
        catch
        {
            return null;
        }
    }

    private static int? ReadInt(RegistryHive hive, string path, string name) =>
        Read(hive, path, name) is int value ? value : null;

    private static bool KeyExists(RegistryHive hive, string path)
    {
        try
        {
            using var baseKey = RegistryValueCodec.OpenBase(hive);
            using var key = baseKey.OpenSubKey(path, writable: false);
            return key is not null;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>가장 큰 전용 메모리를 가진 GPU(외장)를 고른다.</summary>
    private static (string Name, long Bytes)? ReadGpuMemory()
    {
        try
        {
            using var baseKey = RegistryValueCodec.OpenBase(RegistryHive.LocalMachine);
            using var classKey = baseKey.OpenSubKey(GpuClass, writable: false);

            if (classKey is null)
            {
                return null;
            }

            (string Name, long Bytes)? best = null;

            foreach (var subName in classKey.GetSubKeyNames().OrderBy(n => n))
            {
                if (!int.TryParse(subName, out _))
                {
                    continue;
                }

                using var gpu = classKey.OpenSubKey(subName, writable: false);
                if (gpu is null)
                {
                    continue;
                }

                var name = gpu.GetValue("DriverDesc") as string;
                var raw = gpu.GetValue("HardwareInformation.qwMemorySize");

                var bytes = ReadGpuMemoryBytes(raw);

                if (bytes <= 0 || string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                if (best is null || bytes > best.Value.Bytes)
                {
                    best = (name, bytes);
                }
            }

            return best;
        }
        catch (Exception ex)
        {
            Log.Warn($"GPU 메모리 조회 실패: {ex.Message}");
            return null;
        }
    }

    /// <summary>레지스트리의 전용 메모리 값(정수 또는 8바이트)을 바이트로 바꾼다.</summary>
    private static long ReadGpuMemoryBytes(object? raw) => raw switch
    {
        long l => l,
        int i => i,
        byte[] { Length: 8 } b => BitConverter.ToInt64(b, 0),
        _ => 0L
    };

    /// <summary>
    /// 표시할 GPU 드라이버 정보를 읽는다. 외장(NVIDIA·AMD)을 내장 Intel보다 우선한다.
    /// </summary>
    private static GpuDriverInfo? FindGpuDriver()
    {
        try
        {
            using var baseKey = RegistryValueCodec.OpenBase(RegistryHive.LocalMachine);
            using var classKey = baseKey.OpenSubKey(GpuClass, writable: false);

            if (classKey is null)
            {
                return null;
            }

            var candidates = new List<GpuDriverInfo>();

            foreach (var subName in classKey.GetSubKeyNames())
            {
                if (!int.TryParse(subName, out _))
                {
                    continue;
                }

                using var gpu = classKey.OpenSubKey(subName, writable: false);
                if (gpu is null)
                {
                    continue;
                }

                var info = GpuDriverVersion.Create(
                    gpu.GetValue("DriverDesc") as string,
                    gpu.GetValue("ProviderName") as string,
                    gpu.GetValue("DriverVersion") as string,
                    gpu.GetValue("DriverDate") as string,
                    ReadGpuMemoryBytes(gpu.GetValue("HardwareInformation.qwMemorySize")));

                if (info is not null)
                {
                    candidates.Add(info);
                }
            }

            return GpuDriverVersion.Preferred(candidates);
        }
        catch (Exception ex)
        {
            Log.Warn($"GPU 드라이버 정보 조회 실패: {ex.Message}");
        }

        return null;
    }

    private static List<(string Id, int? TcpNoDelay)> ReadTcpipInterfaces()
    {
        var result = new List<(string, int?)>();

        try
        {
            using var baseKey = RegistryValueCodec.OpenBase(RegistryHive.LocalMachine);
            using var interfaces = baseKey.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces", writable: false);

            if (interfaces is null)
            {
                return result;
            }

            foreach (var name in interfaces.GetSubKeyNames())
            {
                using var nic = interfaces.OpenSubKey(name, writable: false);
                if (nic is null)
                {
                    continue;
                }

                var noDelay = nic.GetValue("TCPNoDelay") is int value ? value : (int?)null;
                result.Add((name, noDelay));
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"네트워크 인터페이스 조회 실패: {ex.Message}");
        }

        return result;
    }

    private static string FormatBytes(long bytes)
    {
        double value = bytes;
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        var unit = 0;

        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return $"{value:0.#} {units[unit]}";
    }
}
