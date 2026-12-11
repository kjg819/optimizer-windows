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

/// <summary>
/// 시스템 검사 카탈로그. 검사 자체는 값을 바꾸지 않고 상태만 판정한다.
/// <see cref="SystemCheck.Fix"/>가 있는 항목은 사용자가 버튼을 눌렀을 때만 값을 바꾸고 저널에 기록한다.
/// </summary>
public static class SystemCheckCatalog
{
    private const string ExplorerVisualFx = @"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects";
    private const string PendingRenameKey = @"SYSTEM\CurrentControlSet\Control\Session Manager";
    private const string PendingCbsKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending";
    private const string PendingWuKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired";
    private const string FirewallPolicy = @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy";
    private const string GpuClass = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
    private const string MaintenanceKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Schedule\Maintenance";

    public static IReadOnlyList<SystemCheck> CreateAll() => new[]
    {
        // ===== Windows · 업데이트 (7) =====
        new SystemCheck("os.build", "Windows 버전", CheckCategory.Os,
            "Windows 11 이상인지 확인합니다. Windows 10은 지원이 종료되었습니다.",
            _ =>
            {
                var version = Environment.OSVersion.Version;
                var name = SystemInfoProvider.Read().OsName;

                return version.Build >= 22000
                    ? Task.FromResult(CheckResult.Pass(name))
                    : Task.FromResult(CheckResult.Warn(name,
                        "Windows 11로 업그레이드하거나 보안 업데이트를 계속 받을 수 있는지 확인하세요."));
            }),

        new SystemCheck("os.activation", "Windows 정품 인증", CheckCategory.Os,
            "Windows 라이선스가 정품 인증되었는지 확인합니다.",
            async ct =>
            {
                var result = await PsAsync(
                    "(Get-CimInstance SoftwareLicensingProduct -Filter \"PartialProductKey IS NOT NULL AND ApplicationID='55c92734-d682-4d71-983e-d6ec3f16059f'\" | Select-Object -First 1).LicenseStatus",
                    25000, ct);

                if (!int.TryParse(result.Output.Trim(), out var status))
                {
                    return CheckResult.Unavailable("정품 인증 상태를 읽지 못했습니다.");
                }

                return status == 1
                    ? CheckResult.Pass("정품 인증됨")
                    : CheckResult.Warn($"정품 인증되지 않음 (상태 코드 {status})",
                        "설정 > 시스템 > 정품 인증에서 상태를 확인하세요.");
            }),

        new SystemCheck("os.update.pending", "재부팅 대기", CheckCategory.Os,
            "업데이트·드라이버 설치 후 재부팅이 필요한 상태인지 확인합니다.",
            _ =>
            {
                var pending = KeyExists(RegistryHive.LocalMachine, PendingCbsKey)
                    || KeyExists(RegistryHive.LocalMachine, PendingWuKey);

                var renames = Read(RegistryHive.LocalMachine, PendingRenameKey, "PendingFileRenameOperations");
                if (renames is string[] { Length: > 0 })
                {
                    pending = true;
                }

                return Task.FromResult(pending
                    ? CheckResult.Warn("재부팅 대기 중인 변경 사항이 있습니다.", "가능한 빨리 재부팅하세요.")
                    : CheckResult.Pass("재부팅 대기 없음"));
            }),

        new SystemCheck("os.update.service", "Windows Update 서비스", CheckCategory.Os,
            "업데이트 서비스가 사용 안 함으로 꺼져 있지 않은지 확인합니다.",
            _ =>
            {
                var start = ReadInt(RegistryHive.LocalMachine,
                    @"SYSTEM\CurrentControlSet\Services\wuauserv", "Start");

                return start == 4
                    ? Task.FromResult(CheckResult.Warn("Windows Update 서비스가 사용 안 함입니다.",
                        "보안 업데이트를 받으려면 서비스를 자동 또는 수동으로 되돌리세요."))
                    : Task.FromResult(CheckResult.Pass("Windows Update 서비스 사용 중"));
            }),

        new SystemCheck("os.hotfix", "최근 업데이트 설치", CheckCategory.Os,
            "최근 90일 안에 Windows 업데이트가 설치되었는지 확인합니다.",
            async ct =>
            {
                var result = await PsAsync(
                    "(Get-HotFix | Sort-Object InstalledOn -Descending | Select-Object -First 1).InstalledOn.ToString('yyyy-MM-dd')",
                    25000, ct);

                var text = result.Output.Trim();

                if (!DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var installed))
                {
                    return CheckResult.Unavailable("업데이트 설치 기록을 읽지 못했습니다.");
                }

                var days = (DateTime.Today - installed).Days;

                return days > 90
                    ? CheckResult.Warn($"{installed:yyyy-MM-dd} ({days}일 전)", "Windows Update를 실행해 최신 보안 업데이트를 설치하세요.")
                    : CheckResult.Pass($"{installed:yyyy-MM-dd} ({days}일 전)");
            }),

        new SystemCheck("os.uptime", "가동 시간", CheckCategory.Os,
            "7일 이상 재부팅하지 않으면 메모리 단편화와 드라이버 누수가 쌓일 수 있습니다.",
            _ =>
            {
                var uptime = TimeSpan.FromMilliseconds(Environment.TickCount64);

                var text = $"가동 {uptime.Days}일 {uptime.Hours}시간";

                return uptime.TotalDays >= 7
                    ? Task.FromResult(CheckResult.Warn(text, "게임 전 재부팅을 권장합니다."))
                    : Task.FromResult(CheckResult.Pass(text));
            }),

        new SystemCheck("os.restore", "시스템 복원", CheckCategory.Os,
            "설정 변경 전 시스템 복원 지점을 만들 수 있는지 확인합니다.",
            _ =>
            {
                var disabled = ReadInt(RegistryHive.LocalMachine,
                    @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore", "DisableSR");

                return disabled == 1
                    ? Task.FromResult(CheckResult.Warn("시스템 복원이 꺼져 있습니다.",
                        "설정 > 시스템 > 정보 > 고급 시스템 설정에서 시스템 보호를 켜면 되돌리기가 쉬워집니다."))
                    : Task.FromResult(CheckResult.Pass("시스템 복원 사용 가능"));
            }),

        new SystemCheck("os.windowsold", "이전 Windows 설치", CheckCategory.Os,
            "업그레이드 후 남은 Windows.old 폴더가 공간을 차지하는지 확인합니다.",
            _ =>
            {
                var systemDrive = Path.GetPathRoot(Environment.GetFolderPath(
                    Environment.SpecialFolder.Windows)) ?? "C:\\";
                var path = Path.Combine(systemDrive, "Windows.old");

                return Directory.Exists(path)
                    ? Task.FromResult(CheckResult.Warn("Windows.old 폴더가 남아 있습니다.",
                        "파일 정리에서 제거하면 수 GB를 확보할 수 있습니다."))
                    : Task.FromResult(CheckResult.Pass("남은 이전 설치 없음"));
            }),

        new SystemCheck("os.dism", "구성 요소 저장소 (DISM)", CheckCategory.Os,
            "Windows 시스템 파일 저장소의 손상 여부를 빠르게 점검합니다.",
            async ct =>
            {
                if (!AdminGuard.IsElevated)
                {
                    return CheckResult.Unavailable("관리자 권한으로 검사하면 확인할 수 있습니다.");
                }

                var result = await Task.Run(() => ProcessRunner.Run(
                    "dism.exe", "/Online /Cleanup-Image /CheckHealth", 180000, ct), ct);

                return result.IsSuccess || result.ExitCode == 3010
                    ? CheckResult.Pass("손상이 검출되지 않았습니다.")
                    : CheckResult.Warn("저장소 점검에 실패했습니다.",
                        "관리자 명령 프롬프트에서 'DISM /Online /Cleanup-Image /RestoreHealth'를 실행하세요.");
            }),

        new SystemCheck("os.maintenance", "자동 유지 관리", CheckCategory.Os,
            "Windows가 유휴 시간에 스스로 수행하는 정리·점검이 켜져 있는지 확인합니다.",
            _ =>
            {
                var disabled = ReadInt(RegistryHive.LocalMachine, MaintenanceKey, "MaintenanceDisabled");

                return disabled == 1
                    ? Task.FromResult(CheckResult.Fail("자동 유지 관리가 꺼져 있습니다.",
                        "이 기능은 끄지 마세요. Windows가 일반 프로그램으로는 접근할 수 없는 시스템 데이터를 정리합니다. 아래 버튼으로 다시 켤 수 있습니다."))
                    : Task.FromResult(CheckResult.Pass("자동 유지 관리 켜짐 · 끄지 마세요"));
            },
            CheckFixes.Maintenance()),

        // ===== 보안 (20) =====
        new SystemCheck("sec.defender.realtime", "Defender 실시간 보호", CheckCategory.Security,
            "Microsoft Defender 실시간 감시가 켜져 있는지 확인합니다.",
            async ct =>
            {
                var result = await PsAsync("(Get-MpComputerStatus).RealTimeProtectionEnabled", 25000, ct);
                var text = result.Output.Trim();

                if (!bool.TryParse(text, out var enabled))
                {
                    return CheckResult.Unavailable("Defender 상태를 읽지 못했습니다.");
                }

                return enabled
                    ? CheckResult.Pass("실시간 보호 켜짐")
                    : CheckResult.Fail("실시간 보호 꺼짐", "Windows 보안 > 바이러스 및 위협 방지에서 실시간 보호를 켜세요.");
            }),

        new SystemCheck("sec.defender.signature", "Defender 서명 최신", CheckCategory.Security,
            "바이러스 정의가 7일 이내로 갱신되었는지 확인합니다.",
            async ct =>
            {
                var result = await PsAsync("(Get-MpComputerStatus).AntivirusSignatureAge", 25000, ct);

                if (!int.TryParse(result.Output.Trim(), out var age))
                {
                    return CheckResult.Unavailable("서명 날짜를 읽지 못했습니다.");
                }

                return age > 7
                    ? CheckResult.Warn($"정의가 {age}일 지났습니다.", "Windows 보안에서 업데이트 확인을 실행하세요.")
                    : CheckResult.Pass($"정의가 {age}일 전에 갱신됨");
            }),

        Firewall("sec.firewall.domain", "방화벽 (도메인)", "DomainProfile"),
        Firewall("sec.firewall.private", "방화벽 (개인)", "StandardProfile"),
        Firewall("sec.firewall.public", "방화벽 (공용)", "PublicProfile"),

        new SystemCheck("sec.uac", "사용자 계정 컨트롤 (UAC)", CheckCategory.Security,
            "권한 상승 확인 창이 켜져 있는지 확인합니다.",
            _ =>
            {
                var enableLua = ReadInt(RegistryHive.LocalMachine,
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA");

                return enableLua == 0
                    ? Task.FromResult(CheckResult.Fail("UAC가 꺼져 있습니다.", "무단 권한 상승 위험이 있습니다. UAC를 다시 켜세요."))
                    : Task.FromResult(CheckResult.Pass("UAC 켜짐"));
            }),

        new SystemCheck("sec.secureboot", "보안 부팅 (Secure Boot)", CheckCategory.Security,
            "UEFI 보안 부팅이 활성화되어 있는지 확인합니다.",
            _ =>
            {
                var enabled = ReadInt(RegistryHive.LocalMachine,
                    @"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled");

                return enabled switch
                {
                    1 => Task.FromResult(CheckResult.Pass("보안 부팅 켜짐")),
                    0 => Task.FromResult(CheckResult.Warn("보안 부팅 꺼짐",
                        "일부 안티치트 게임은 보안 부팅이 필요합니다. BIOS/UEFI에서 켜세요.")),
                    _ => Task.FromResult(CheckResult.Unavailable("보안 부팅 상태를 읽지 못했습니다 (Legacy BIOS 가능)."))
                };
            }),

        new SystemCheck("sec.tpm", "TPM", CheckCategory.Security,
            "TPM 칩이 활성화되어 있는지 확인합니다. Windows 11 필수 조건입니다.",
            async ct =>
            {
                var result = await PsAsync(
                    "$t = Get-CimInstance -Namespace root/cimv2/security/microsofttpm -ClassName Win32_Tpm -ErrorAction SilentlyContinue; if ($t) { \"$($t.IsEnabled_InitialValue)|$($t.SpecVersion)\" }",
                    25000, ct);

                var parts = result.Output.Trim().Split('|');

                if (parts.Length < 2)
                {
                    // Win32_Tpm은 관리자 권한이 필요하므로, TPM 서비스 프로비전 기록으로 대체 판정한다.
                    return KeyExists(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\TPM\ProvisionInfo")
                        ? CheckResult.Pass("TPM 사용 중 (세부 정보는 관리자 권한 필요)")
                        : CheckResult.Unavailable("TPM을 찾지 못했습니다.");
                }

                var subject = parts[1].Split(',')[0].Trim();
                return parts[0].Trim() == "True"
                    ? CheckResult.Pass($"TPM {subject} 활성화")
                    : CheckResult.Warn($"TPM {subject} 비활성화", "BIOS/UEFI에서 TPM(PTT/fTPM)을 활성화하세요.");
            }),

        new SystemCheck("sec.bitlocker", "BitLocker", CheckCategory.Security,
            "시스템 드라이브 암호화 상태를 확인합니다.",
            async ct =>
            {
                var result = await PsAsync(
                    "(Get-BitLockerVolume -MountPoint $env:SystemDrive -ErrorAction Stop).ProtectionStatus",
                    25000, ct);

                var text = result.Output.Trim();

                return text switch
                {
                    "On" => CheckResult.Pass("시스템 드라이브 암호화됨"),
                    "Off" => CheckResult.Warn("시스템 드라이브가 암호화되지 않았습니다.",
                        "분실·도난 시 데이터 보호를 위해 BitLocker를 고려하세요. 게임 성능 영향은 거의 없습니다."),
                    _ => CheckResult.Unavailable("관리자 권한으로 검사하면 확인할 수 있습니다.")
                };
            }),

        new SystemCheck("sec.smartscreen", "SmartScreen", CheckCategory.Security,
            "앱·웹 콘텐츠 평판 검사가 켜져 있는지 확인합니다.",
            _ =>
            {
                var enabled = ReadInt(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\AppHost", "EnableWebContentEvaluation");

                return enabled == 0
                    ? Task.FromResult(CheckResult.Warn("SmartScreen이 꺼져 있습니다.", "설정 > 개인 정보 및 보안 > Windows 보안에서 켜세요."))
                    : Task.FromResult(CheckResult.Pass("SmartScreen 켜짐"));
            }),

        new SystemCheck("sec.smb1", "SMBv1 비활성", CheckCategory.Security,
            "구형 랜섬웨어가 악용하는 SMBv1 프로토콜이 꺼져 있는지 확인합니다.",
            _ =>
            {
                var smb1 = ReadInt(RegistryHive.LocalMachine,
                    @"SYSTEM\CurrentControlSet\Services\LanmanServer\Parameters", "SMB1");

                return smb1 == 1
                    ? Task.FromResult(CheckResult.Warn("SMBv1이 켜져 있습니다.", "Windows 기능에서 SMBv1을 제거하세요."))
                    : Task.FromResult(CheckResult.Pass("SMBv1 꺼짐"));
            }),

        new SystemCheck("sec.eventlog", "최근 시스템 오류", CheckCategory.Security,
            "지난 7일간 시스템 로그의 오류·치명 이벤트 수를 확인합니다.",
            async ct =>
            {
                var result = await PsAsync(
                    "(Get-WinEvent -FilterHashtable @{LogName='System'; Level=1,2; StartTime=(Get-Date).AddDays(-7)} -MaxEvents 300 -ErrorAction SilentlyContinue | Measure-Object).Count",
                    30000, ct);

                if (!int.TryParse(result.Output.Trim(), out var count))
                {
                    return CheckResult.Unavailable("이벤트 로그를 읽지 못했습니다.");
                }

                var text = count >= 300 ? "오류 이벤트 300건 이상 (7일)" : $"오류 이벤트 {count}건 (7일)";

                return count > 30
                    ? CheckResult.Warn(text, "이벤트 뷰어 > Windows 로그 > 시스템에서 원인을 확인하세요.")
                    : CheckResult.Pass(text);
            }),

        new SystemCheck("sec.whea", "하드웨어 오류 (WHEA)", CheckCategory.Security,
            "CPU·메모리·PCIe 하드웨어 오류 기록이 있는지 확인합니다.",
            async ct =>
            {
                var result = await PsAsync(
                    "(Get-WinEvent -FilterHashtable @{LogName='System'; ProviderName='Microsoft-Windows-WHEA-Logger'; StartTime=(Get-Date).AddDays(-30)} -MaxEvents 50 -ErrorAction SilentlyContinue | Measure-Object).Count",
                    30000, ct);

                if (!int.TryParse(result.Output.Trim(), out var count))
                {
                    return CheckResult.Unavailable("WHEA 로그를 읽지 못했습니다.");
                }

                return count > 0
                    ? CheckResult.Warn($"하드웨어 오류 {count}건 (30일)", "오버클럭·XMP·GPU 드라이버를 점검하세요.")
                    : CheckResult.Pass("하드웨어 오류 없음 (30일)");
            }),

        new SystemCheck("sec.driver.blocklist", "취약 드라이버 차단 목록", CheckCategory.Security,
            "알려진 취약 드라이버가 로드되지 않도록 차단 목록이 켜져 있는지 확인합니다.",
            _ =>
            {
                var value = ReadInt(RegistryHive.LocalMachine,
                    @"SYSTEM\CurrentControlSet\Control\CI\Config", "VulnerableDriverBlocklistEnable");

                return value switch
                {
                    1 => Task.FromResult(CheckResult.Pass("차단 목록 켜짐")),
                    0 => Task.FromResult(CheckResult.Warn("차단 목록이 꺼져 있습니다.",
                        "Windows 보안 > 장치 보안 > 코어 격리에서 켜세요.")),
                    _ => Task.FromResult(CheckResult.Info("설정 값 없음 (Windows 기본값 사용)"))
                };
            }),

        new SystemCheck("sec.memory.integrity", "메모리 무결성 (HVCI)", CheckCategory.Security,
            "커널 코드 무결성 검사가 켜져 있고 실제로 동작 중인지 확인합니다.",
            async ct =>
            {
                var value = ReadInt(RegistryHive.LocalMachine,
                    @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled");

                if (value == 0)
                {
                    return CheckResult.Warn("메모리 무결성이 꺼져 있습니다.",
                        "일부 안티치트 게임은 메모리 무결성을 요구합니다. Windows 보안 > 장치 보안에서 켜세요.");
                }

                // 설정 값과 실제 동작 상태는 다르다. 켠 직후에는 재부팅 전까지 동작하지 않는다.
                var running = await PsAsync(
                    "(Get-CimInstance -Namespace root/Microsoft/Windows/DeviceGuard -ClassName Win32_DeviceGuard).SecurityServicesRunning -contains 2",
                    15000, ct);

                var text = running.Output.Trim();

                if (string.Equals(text, "True", StringComparison.OrdinalIgnoreCase))
                {
                    return CheckResult.Pass("메모리 무결성 동작 중");
                }

                if (value == 1 && string.Equals(text, "False", StringComparison.OrdinalIgnoreCase))
                {
                    return CheckResult.Warn("설정은 켜짐 · 아직 동작하지 않음",
                        "재부팅해야 메모리 무결성이 실제로 켜집니다. 재부팅 후 다시 검사하세요.");
                }

                return value == 1
                    ? CheckResult.Pass("메모리 무결성 켜짐")
                    : CheckResult.Info("설정 값 없음 (Windows 기본값 사용)");
            }),

        new SystemCheck("sec.lsa.ppl", "LSA 보호", CheckCategory.Security,
            "자격 증명을 다루는 LSA 프로세스가 보호되는지 확인합니다.",
            _ =>
            {
                var value = ReadInt(RegistryHive.LocalMachine,
                    @"SYSTEM\CurrentControlSet\Control\Lsa", "RunAsPPL");

                return value is >= 1
                    ? Task.FromResult(CheckResult.Pass("LSA 보호 켜짐"))
                    : Task.FromResult(CheckResult.Warn("LSA 보호가 꺼져 있습니다.",
                        "자격 증명 탈취 공격에 노출될 수 있습니다. Windows 보안 > 장치 보안 > 코어 격리에서 켜세요."));
            }),

        new SystemCheck("sec.rdp", "원격 데스크톱", CheckCategory.Security,
            "원격 데스크톱 연결이 허용되어 있는지 확인합니다.",
            _ =>
            {
                var deny = ReadInt(RegistryHive.LocalMachine,
                    @"SYSTEM\CurrentControlSet\Control\Terminal Server", "fDenyTSConnections");

                return deny switch
                {
                    1 => Task.FromResult(CheckResult.Pass("원격 데스크톱 꺼짐")),
                    0 => Task.FromResult(CheckResult.Warn("원격 데스크톱이 켜져 있습니다.",
                        "사용하지 않는다면 설정 > 시스템 > 원격 데스크톱에서 끄세요.")),
                    _ => Task.FromResult(CheckResult.Info("원격 데스크톱 설정 값 없음"))
                };
            }),

        new SystemCheck("sec.autoplay", "자동 실행 차단", CheckCategory.Security,
            "USB·이동식 드라이브의 자동 실행이 차단되어 있는지 확인합니다.",
            _ =>
            {
                var value = ReadInt(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer", "NoDriveTypeAutoRun")
                    ?? ReadInt(RegistryHive.LocalMachine,
                        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer", "NoDriveTypeAutoRun");

                return value switch
                {
                    null => Task.FromResult(CheckResult.Info("정책 값 없음 (Windows 기본값 사용)")),
                    >= 0x91 => Task.FromResult(CheckResult.Pass("자동 실행 차단됨")),
                    _ => Task.FromResult(CheckResult.Warn("자동 실행이 허용되어 있습니다.",
                        "USB를 통한 악성코드 실행을 막으려면 자동 실행을 끄세요."))
                };
            }),

        new SystemCheck("sec.blank.password", "빈 암호 원격 로그온 차단", CheckCategory.Security,
            "암호가 없는 계정의 네트워크 로그온이 차단되어 있는지 확인합니다.",
            _ =>
            {
                var value = ReadInt(RegistryHive.LocalMachine,
                    @"SYSTEM\CurrentControlSet\Control\Lsa", "LimitBlankPasswordUse");

                return value == 0
                    ? Task.FromResult(CheckResult.Warn("빈 암호 계정의 원격 로그온이 허용됩니다.",
                        "계정에 암호를 설정하거나 정책을 켜세요."))
                    : Task.FromResult(CheckResult.Pass("차단됨"));
            }),

        new SystemCheck("sec.defender.tamper", "Defender 변조 방지", CheckCategory.Security,
            "백신 설정이 임의로 꺼지지 않도록 변조 방지가 켜져 있는지 확인합니다.",
            async ct =>
            {
                var result = await PsAsync("(Get-MpComputerStatus).IsTamperProtected", 25000, ct);

                return result.Output.Trim() switch
                {
                    "True" => CheckResult.Pass("변조 방지 켜짐"),
                    "False" => CheckResult.Warn("변조 방지가 꺼져 있습니다.",
                        "Windows 보안 > 바이러스 및 위협 방지 > 설정 관리에서 켜세요."),
                    _ => CheckResult.Unavailable("Defender 상태를 읽지 못했습니다.")
                };
            }),

        // ===== 저장장치 (8) =====
        new SystemCheck("storage.disk.free", "시스템 드라이브 여유", CheckCategory.Storage,
            "C: 드라이브 여유 공간을 확인합니다. 15% 미만이면 성능이 떨어질 수 있습니다.",
            _ =>
            {
                var metrics = new SystemMonitor().Sample();
                var free = metrics.DiskFreePercent;

                return free switch
                {
                    < 7 => Task.FromResult(CheckResult.Fail($"{free:0.#}% 여유", "파일 정리로 공간을 확보하세요.")),
                    < 15 => Task.FromResult(CheckResult.Warn($"{free:0.#}% 여유", "파일 정리에서 캐시·임시 파일을 정리하세요.")),
                    _ => Task.FromResult(CheckResult.Pass($"{free:0.#}% 여유"))
                };
            }),

        new SystemCheck("storage.disk.health", "디스크 상태", CheckCategory.Storage,
            "물리 디스크의 상태와 예측 실패 여부를 확인합니다.",
            async ct =>
            {
                var result = await PsAsync(
                    "Get-PhysicalDisk | ForEach-Object { \"$($_.FriendlyName)|$($_.HealthStatus)|$($_.OperationalStatus)\" }",
                    25000, ct);

                var lines = result.Output
                    .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

                if (lines.Length == 0)
                {
                    return CheckResult.Unavailable("디스크 정보를 읽지 못했습니다.");
                }

                var bad = lines
                    .Where(l => !l.EndsWith("Healthy|OK", StringComparison.OrdinalIgnoreCase))
                    .ToList();

                return bad.Count == 0
                    ? CheckResult.Pass($"{lines.Length}개 디스크 모두 정상")
                    : CheckResult.Warn($"{bad.Count}개 디스크에 경고: {string.Join(", ", bad.Select(b => b.Split('|')[0]))}",
                        "중요 데이터를 백업하고 디스크 교체를 준비하세요.");
            }),

        new SystemCheck("storage.trim", "TRIM 활성화", CheckCategory.Storage,
            "SSD 삭제 공간 정리(TRIM)가 켜져 있는지 확인합니다.",
            async ct =>
            {
                var result = await PsAsync("fsutil behavior query DisableDeleteNotify", 15000, ct);

                return CheckSignals.TrimEnabled(result.Output) switch
                {
                    true => CheckResult.Pass("TRIM 켜짐"),
                    false => CheckResult.Warn("TRIM이 꺼져 있습니다.",
                        "SSD 수명과 쓰기 성능을 위해 TRIM을 켜세요. 아래 버튼으로 바로 켤 수 있습니다."),
                    null => CheckResult.Unavailable("TRIM 상태를 읽지 못했습니다.")
                };
            },
            CheckFixes.Trim()),

        new SystemCheck("storage.temp", "임시 파일", CheckCategory.Storage,
            "%TEMP% 폴더가 비정상적으로 커지지 않았는지 확인합니다.",
            async ct =>
            {
                var target = CleanupCatalog.CreateAll().FirstOrDefault(t => t.Id == "temp.user");
                if (target is null || !target.IsAvailable)
                {
                    return CheckResult.Unavailable("임시 폴더를 찾지 못했습니다.");
                }

                var scan = await new CleanupEngine().ScanAsync(target, ct);

                return scan.TotalBytes > 5L * 1024 * 1024 * 1024
                    ? CheckResult.Warn($"{FormatBytes(scan.TotalBytes)} ({scan.FileCount:N0}개)",
                        "파일 정리에서 사용자 임시 파일을 정리하세요.")
                    : CheckResult.Pass($"{FormatBytes(scan.TotalBytes)} ({scan.FileCount:N0}개)");
            }),

        new SystemCheck("storage.recycle", "휴지통", CheckCategory.Storage,
            "휴지통이 차지하는 공간을 확인합니다.",
            async ct =>
            {
                var target = CleanupCatalog.CreateAll().FirstOrDefault(t => t.Id == "recycle.bin");
                if (target is null)
                {
                    return CheckResult.Unavailable("휴지통 정보를 찾지 못했습니다.");
                }

                var scan = await new CleanupEngine().ScanAsync(target, ct);

                return scan.TotalBytes > 5L * 1024 * 1024 * 1024
                    ? CheckResult.Warn($"{FormatBytes(scan.TotalBytes)} ({scan.FileCount:N0}개)",
                        "파일 정리에서 휴지통을 비우세요.")
                    : CheckResult.Pass($"{FormatBytes(scan.TotalBytes)} ({scan.FileCount:N0}개)");
            }),

        new SystemCheck("storage.pagefile", "페이지 파일", CheckCategory.Storage,
            "가상 메모리(페이지 파일)의 크기와 설정 방식을 확인합니다.",
            _ =>
            {
                var files = Read(RegistryHive.LocalMachine,
                    @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", "PagingFiles") as string[];
                var automatic = ReadInt(RegistryHive.LocalMachine,
                    @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", "AutomaticManagedPagefile") == 1;

                var entries = PageFileInfo.Parse(files);

                if (entries.Count == 0)
                {
                    return Task.FromResult(automatic
                        ? CheckResult.Pass("시스템 관리")
                        : CheckResult.Warn("페이지 파일이 없습니다.",
                            "일부 게임·프로그램이 메모리 부족으로 종료될 수 있습니다. 시스템 관리 크기로 설정하세요."));
                }

                if (automatic)
                {
                    return Task.FromResult(CheckResult.Pass($"시스템 관리 · {PageFileInfo.DriveList(entries)}"));
                }

                var summary = PageFileInfo.Describe(entries);

                return Task.FromResult(PageFileInfo.IsTooSmall(entries)
                    ? CheckResult.Warn(summary,
                        "페이지 파일이 너무 작습니다. 고정 크기보다 시스템 관리 크기를 권장합니다.")
                    : CheckResult.Pass(summary));
            }),

        new SystemCheck("storage.disk.type", "시스템 디스크 종류", CheckCategory.Storage,
            "시스템 드라이브가 SSD인지 확인합니다. HDD는 게임 로딩과 부팅이 느립니다.",
            async ct =>
            {
                var letter = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").TrimEnd(':');
                var result = await PsAsync(
                    $"$d = Get-Partition -DriveLetter {letter} | Get-Disk; \"$($d.FriendlyName)|$($d.MediaType)|$($d.BusType)\"",
                    25000, ct);

                var parts = result.Output.Trim().Split('|');
                if (parts.Length < 3)
                {
                    return CheckResult.Unavailable("디스크 종류를 읽지 못했습니다.");
                }

                var name = parts[0].Trim();
                var media = parts[1].Trim();
                var bus = parts[2].Trim();

                if (media.Equals("SSD", StringComparison.OrdinalIgnoreCase) ||
                    bus.Equals("NVMe", StringComparison.OrdinalIgnoreCase))
                {
                    return CheckResult.Pass($"{name} · SSD ({bus})");
                }

                return media.Equals("HDD", StringComparison.OrdinalIgnoreCase)
                    ? CheckResult.Warn($"{name} · HDD ({bus})",
                        "게임과 Windows를 SSD로 옮기면 로딩과 부팅이 크게 빨라집니다.")
                    : CheckResult.Info($"{name} · {bus}");
            }),

        new SystemCheck("storage.hibernate", "최대 절전 모드", CheckCategory.Storage,
            "hiberfil.sys가 디스크 공간을 차지하고 있는지 확인합니다.",
            _ =>
            {
                var value = ReadInt(RegistryHive.LocalMachine,
                    @"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled");

                if (value == 1)
                {
                    return Task.FromResult(CheckResult.Info("켜짐 · hiberfil.sys가 공간을 사용합니다."));
                }

                if (value == 0)
                {
                    return Task.FromResult(CheckResult.Pass("꺼짐"));
                }

                var systemDrive = Path.GetPathRoot(Environment.GetFolderPath(
                    Environment.SpecialFolder.Windows)) ?? "C:\\";

                return Task.FromResult(File.Exists(Path.Combine(systemDrive, "hiberfil.sys"))
                    ? CheckResult.Info("켜짐 · hiberfil.sys가 공간을 사용합니다.")
                    : CheckResult.Pass("꺼짐"));
            }),

        // ===== 성능 (8) =====
        new SystemCheck("perf.power", "전원 관리 옵션", CheckCategory.Performance,
            "활성 전원 옵션이 고성능인지 확인합니다.",
            async ct =>
            {
                var result = await PsAsync("powercfg /getactivescheme", 10000, ct);
                var match = Regex.Match(result.Output,
                    "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");

                if (!match.Success)
                {
                    return CheckResult.Unavailable("전원 옵션을 읽지 못했습니다.");
                }

                var guid = match.Value.ToLowerInvariant();

                return guid switch
                {
                    "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c" => CheckResult.Pass("고성능"),
                    "381b4222-f694-41f0-9685-ff5bb260df2e" => CheckResult.Info("균형 조정"),
                    "a1841308-3541-4fab-bc81-f71556f20b4a" => CheckResult.Warn("절전", "게임 중에는 고성능 또는 균형을 권장합니다."),
                    _ => CheckResult.Info("사용자 지정/제조사 옵션")
                };
            }),

        new SystemCheck("perf.visualfx", "시각 효과", CheckCategory.Performance,
            "애니메이션·그림자 등 시각 효과가 최소화되어 있는지 확인합니다.",
            _ =>
            {
                var vfx = ReadInt(RegistryHive.CurrentUser, ExplorerVisualFx, "VisualFXSetting");

                return vfx == 2
                    ? Task.FromResult(CheckResult.Pass("시각 효과 최소화"))
                    : Task.FromResult(CheckResult.Info("시각 효과 기본값"));
            }),

        new SystemCheck("perf.startup", "시작프로그램 수", CheckCategory.Performance,
            "로그인 시 자동 실행되는 항목 수를 확인합니다.",
            _ =>
            {
                var enabled = new StartupManager().GetEntries().Count(e => e.IsEnabled);

                return enabled > 15
                    ? Task.FromResult(CheckResult.Warn($"{enabled}개 사용 중", "시작프로그램에서 불필요한 항목을 끄세요."))
                    : Task.FromResult(CheckResult.Pass($"{enabled}개 사용 중"));
            }),

        new SystemCheck("perf.gamedvr", "게임 DVR", CheckCategory.Performance,
            "백그라운드 게임 녹화가 꺼져 있는지 확인합니다.",
            _ =>
            {
                var value = ReadInt(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled");

                return value == 0
                    ? Task.FromResult(CheckResult.Pass("게임 DVR 꺼짐"))
                    : Task.FromResult(CheckResult.Info("게임 DVR 켜짐"));
            }),

        new SystemCheck("perf.gamemode", "게임 모드", CheckCategory.Performance,
            "게임 모드가 켜져 있는지 확인합니다.",
            _ =>
            {
                var value = ReadInt(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled");

                return value switch
                {
                    1 => Task.FromResult(CheckResult.Pass("게임 모드 켜짐")),
                    0 => Task.FromResult(CheckResult.Warn("게임 모드 꺼짐",
                        "설정 > 게임 > 게임 모드에서 켜세요.")),
                    _ => Task.FromResult(CheckResult.Info("설정 값 없음 (Windows 기본값 사용)"))
                };
            }),

        new SystemCheck("perf.memory", "메모리 사용률", CheckCategory.Performance,
            "현재 메모리 사용률을 확인합니다.",
            _ =>
            {
                var metrics = new SystemMonitor().Sample();

                return metrics.MemoryPercent > 90
                    ? Task.FromResult(CheckResult.Warn($"{metrics.MemoryPercent:0.#}% 사용", "백그라운드 프로그램을 종료하거나 메모리를 증설하세요."))
                    : Task.FromResult(CheckResult.Pass($"{metrics.MemoryPercent:0.#}% 사용"));
            }),

        new SystemCheck("perf.memory.size", "메모리 용량", CheckCategory.Performance,
            "게임과 백그라운드 프로그램을 함께 실행하기에 충분한 메모리인지 확인합니다.",
            _ =>
            {
                var total = new SystemMonitor().Sample().MemoryTotalBytes;
                var gb = total / (1024.0 * 1024 * 1024);

                return gb < 16
                    ? Task.FromResult(CheckResult.Warn($"{gb:0.#} GB", "16 GB 이상을 권장합니다. 부족하면 디스크 스왑으로 끊김이 생깁니다."))
                    : Task.FromResult(CheckResult.Pass($"{gb:0.#} GB"));
            }),

        new SystemCheck("perf.process.count", "실행 중인 프로세스", CheckCategory.Performance,
            "백그라운드 프로세스가 과도하게 많은지 확인합니다.",
            _ =>
            {
                var count = System.Diagnostics.Process.GetProcesses().Length;

                return count > 220
                    ? Task.FromResult(CheckResult.Warn($"{count}개 실행 중", "사용하지 않는 백그라운드 프로그램을 정리하세요."))
                    : Task.FromResult(CheckResult.Pass($"{count}개 실행 중"));
            }),

        new SystemCheck("perf.memory.channel", "메모리 채널", CheckCategory.Performance,
            "메모리가 듀얼 채널로 동작하는지 확인합니다. 싱글 채널이면 게임 성능이 크게 떨어집니다.",
            async ct =>
            {
                var layout = await ReadMemoryLayoutAsync(ct);

                if (layout is null || layout.Value.Modules <= 0)
                {
                    return CheckResult.Unavailable("메모리 구성 정보를 읽지 못했습니다.");
                }

                var (modules, slots) = layout.Value;
                var summary = CheckSignals.MemoryChannelSummary(modules, slots);

                return CheckSignals.IsSingleChannel(modules)
                    ? CheckResult.Warn($"{summary} · 싱글 채널",
                        "메모리를 한 개 더 장착해 듀얼 채널로 구성하면 게임 성능이 크게 향상됩니다.")
                    : CheckResult.Pass($"{summary} · 듀얼 채널 이상");
            }),

        new SystemCheck("perf.memory.speed", "메모리 속도 (XMP/EXPO)", CheckCategory.Performance,
            "메모리가 XMP/EXPO 프로파일 속도로 동작하는지 확인합니다. BIOS 설정은 앱에서 바꾸지 않습니다.",
            async ct =>
            {
                var result = await PsAsync(
                    "Get-CimInstance Win32_PhysicalMemory | ForEach-Object { \"$($_.ConfiguredClockSpeed)|$($_.Speed)\" }",
                    20000,
                    ct);

                var modules = result.Output
                    .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                    .Select(line => line.Trim().Split('|'))
                    .Where(parts => parts.Length == 2 &&
                                    int.TryParse(parts[0], out _) &&
                                    int.TryParse(parts[1], out _))
                    .Select(parts => (Configured: int.Parse(parts[0]), Rated: int.Parse(parts[1])))
                    .ToList();

                if (modules.Count == 0)
                {
                    return CheckResult.Unavailable("메모리 속도를 읽지 못했습니다.");
                }

                var configured = modules.Max(m => m.Configured);
                var rated = modules.Max(m => m.Rated);

                if (rated <= 0)
                {
                    return CheckResult.Info($"설정 {configured}MHz");
                }

                if (configured < rated)
                {
                    return CheckResult.Warn(
                        $"설정 {configured}MHz / SPD {rated}MHz",
                        "XMP/EXPO가 꺼져 있을 수 있습니다. BIOS에서 메모리 프로파일을 확인하세요.");
                }

                return configured > rated
                    ? CheckResult.Info($"설정 {configured}MHz / SPD {rated}MHz — XMP/EXPO 적용으로 보임")
                    : CheckResult.Info($"설정 {configured}MHz / SPD {rated}MHz — BIOS에서 XMP/EXPO를 확인하세요");
            }),

        new SystemCheck("perf.filterkeys", "필터 키", CheckCategory.Performance,
            "키 입력을 늦게 인식시키는 접근성 기능이 켜져 있는지 확인합니다.",
            _ =>
            {
                var flags = FilterKeys.Read();

                if (flags is null)
                {
                    return Task.FromResult(CheckResult.Unavailable("필터 키 상태를 읽지 못했습니다."));
                }

                return CheckSignals.FilterKeysEnabled((int)flags.Value)
                    ? Task.FromResult(CheckResult.Warn("필터 키 켜짐",
                        "모든 키 입력이 늦게 인식됩니다. '키보드가 안 먹는다'의 흔한 원인입니다. 아래 버튼으로 끌 수 있습니다."))
                    : Task.FromResult(CheckResult.Pass("필터 키 꺼짐"));
            },
            CheckFixes.FilterKeysOff()),

        // ===== 그래픽 (5) =====
        new SystemCheck("display.refresh", "모니터 주사율", CheckCategory.Graphics,
            "현재 화면 주사율을 확인합니다. 모니터가 지원하는 최대 주사율로 설정되어 있는지 직접 비교하세요.",
            async ct =>
            {
                var result = await PsAsync(
                    "Get-CimInstance Win32_VideoController | Where-Object { $_.CurrentRefreshRate -gt 0 } | " +
                    "ForEach-Object { \"$($_.Name)|$($_.CurrentRefreshRate)|$($_.MaxRefreshRate)|$($_.CurrentHorizontalResolution)|$($_.CurrentVerticalResolution)\" }",
                    20000,
                    ct);

                var displays = result.Output
                    .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                    .Select(line => line.Trim().Split('|'))
                    .Where(parts => parts.Length >= 5 &&
                                    int.TryParse(parts[^4], out _) &&
                                    int.TryParse(parts[^3], out _) &&
                                    int.TryParse(parts[^2], out _) &&
                                    int.TryParse(parts[^1], out _))
                    .Select(parts => (
                        Name: string.Join("|", parts[..^4]),
                        Current: int.Parse(parts[^4]),
                        Max: int.Parse(parts[^3]),
                        Width: int.Parse(parts[^2]),
                        Height: int.Parse(parts[^1])))
                    .ToList();

                if (displays.Count == 0)
                {
                    return CheckResult.Unavailable("현재 주사율을 읽지 못했습니다.");
                }

                var low = displays.FirstOrDefault(d => d.Max > d.Current + 1);
                if (low.Name is not null)
                {
                    return CheckResult.Warn(
                        $"{low.Current}Hz / 최대 {low.Max}Hz",
                        "디스플레이 설정에서 주사율을 모니터가 지원하는 최대치로 변경하세요.");
                }

                var first = displays[0];
                return CheckResult.Info($"{first.Current}Hz · {first.Width}×{first.Height} (최대 확인: {first.Max}Hz)");
            }),

        new SystemCheck("gpu.driver", "GPU 드라이버", CheckCategory.Graphics,
            "그래픽 드라이버가 1년 이내로 갱신되었는지 확인합니다.",
            _ =>
            {
                var info = FindGpuDriver();

                if (info is null)
                {
                    return Task.FromResult(CheckResult.Unavailable("GPU 드라이버 정보를 읽지 못했습니다."));
                }

                var (provider, date) = info.Value;
                var days = (DateTime.Today - date).Days;

                return days > 365
                    ? Task.FromResult(CheckResult.Warn($"{provider} · {date:yyyy-MM-dd} ({days}일 전)",
                        "제조사 사이트에서 최신 드라이버를 설치하세요."))
                    : Task.FromResult(CheckResult.Pass($"{provider} · {date:yyyy-MM-dd} ({days}일 전)"));
            }),

        new SystemCheck("gpu.hags", "HAGS (하드웨어 GPU 스케줄링)", CheckCategory.Graphics,
            "하드웨어 GPU 스케줄링이 켜져 있는지 확인합니다.",
            _ =>
            {
                var mode = ReadInt(RegistryHive.LocalMachine,
                    @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode");

                return mode == 2
                    ? Task.FromResult(CheckResult.Pass("HAGS 켜짐"))
                    : Task.FromResult(CheckResult.Info("HAGS 꺼짐"));
            }),

        new SystemCheck("gpu.vram", "GPU 메모리", CheckCategory.Graphics,
            "그래픽 메모리 용량이 게임 권장 사양에 충분한지 확인합니다.",
            _ =>
            {
                var gpu = ReadGpuMemory();

                if (gpu is null)
                {
                    return Task.FromResult(CheckResult.Unavailable("GPU 메모리 정보를 읽지 못했습니다."));
                }

                var (name, bytes) = gpu.Value;
                var gb = bytes / (1024.0 * 1024 * 1024);

                return gb < 6
                    ? Task.FromResult(CheckResult.Warn($"{name} · {gb:0.#} GB",
                        "최신 게임은 8 GB 이상을 권장합니다. 텍스처 품질을 낮춰 사용하세요."))
                    : Task.FromResult(CheckResult.Pass($"{name} · {gb:0.#} GB"));
            }),

        new SystemCheck("gpu.devices", "드라이버 오류 장치", CheckCategory.Graphics,
            "장치 관리자에서 오류 코드가 있는 장치가 있는지 확인합니다.",
            async ct =>
            {
                var result = await PsAsync(
                    "(Get-CimInstance Win32_PnPEntity -Filter 'ConfigManagerErrorCode <> 0' | ForEach-Object { '{0}|{1}' -f $_.Name, $_.ConfigManagerErrorCode }) -join ';'",
                    25000, ct);

                var text = result.Output.Trim();
                if (text.Length == 0)
                {
                    return CheckResult.Pass("오류 장치 없음");
                }

                var devices = text
                    .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(d => d.Split('|')[0])
                    .Take(3)
                    .ToList();

                return CheckResult.Warn($"오류 장치 {devices.Count}개: {string.Join(", ", devices)}",
                    "사용하는 장치라면 드라이버를 다시 설치하세요. 가상 오디오 장치는 무시해도 됩니다.");
            }),

        // ===== 네트워크 (5) =====
        new SystemCheck("net.gateway", "네트워크 연결", CheckCategory.Network,
            "활성 인터페이스에 기본 게이트웨이가 있는지 확인합니다.",
            _ =>
            {
                try
                {
                    var active = NetworkInterface.GetAllNetworkInterfaces()
                        .Where(n => n.OperationalStatus == OperationalStatus.Up)
                        .Where(n => n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                        .Select(n => n.GetIPProperties())
                        .Where(p => p.GatewayAddresses.Any(g => g.Address.ToString() != "0.0.0.0"))
                        .ToList();

                    return active.Count > 0
                        ? Task.FromResult(CheckResult.Pass($"연결된 인터페이스 {active.Count}개"))
                        : Task.FromResult(CheckResult.Warn("기본 게이트웨이가 없습니다.", "랜선·Wi-Fi 연결을 확인하세요."));
                }
                catch (Exception ex)
                {
                    return Task.FromResult(CheckResult.Unavailable($"네트워크 상태 확인 실패: {ex.Message}"));
                }
            }),

        new SystemCheck("net.dns", "DNS 서버", CheckCategory.Network,
            "DNS 서버가 지정되어 있는지 확인합니다.",
            _ =>
            {
                var dns = Read(RegistryHive.LocalMachine,
                    @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters", "NameServer") as string;

                if (string.IsNullOrWhiteSpace(dns))
                {
                    dns = Read(RegistryHive.LocalMachine,
                        @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters", "DhcpNameServer") as string;
                }

                return string.IsNullOrWhiteSpace(dns)
                    ? Task.FromResult(CheckResult.Info("DNS 서버가 자동/미지정입니다."))
                    : Task.FromResult(CheckResult.Pass($"DNS: {dns.Trim()}"));
            }),

        new SystemCheck("net.nagle", "Nagle 알고리즘", CheckCategory.Network,
            "TCP 지연 관련 설정이 적용되어 있는지 확인합니다.",
            _ =>
            {
                var interfaces = ReadTcpipInterfaces();
                var applied = interfaces.Count(i => i.TcpNoDelay == 1);

                return applied > 0
                    ? Task.FromResult(CheckResult.Info($"TCPNoDelay 적용된 인터페이스 {applied}개"))
                    : Task.FromResult(CheckResult.Info("Windows 기본값 사용 중"));
            }),

        new SystemCheck("net.adapter.speed", "네트워크 링크 속도", CheckCategory.Network,
            "활성 어댑터의 링크 속도를 확인합니다.",
            _ =>
            {
                try
                {
                    var speed = NetworkInterface.GetAllNetworkInterfaces()
                        .Where(n => n.OperationalStatus == OperationalStatus.Up)
                        .Where(n => n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
                        .Select(n => n.Speed)
                        .DefaultIfEmpty(0)
                        .Max();

                    if (speed <= 0)
                    {
                        return Task.FromResult(CheckResult.Unavailable("링크 속도를 읽지 못했습니다."));
                    }

                    var mbps = speed / 1_000_000;

                    return mbps > 0 && mbps < 100
                        ? Task.FromResult(CheckResult.Warn($"{mbps:0} Mbps",
                            "케이블·공유기 포트가 100 Mbps로 연결되어 있을 수 있습니다. 기가비트 포트인지 확인하세요."))
                        : Task.FromResult(CheckResult.Pass(mbps >= 1000 ? $"{mbps / 1000:0.#} Gbps" : $"{mbps:0} Mbps"));
                }
                catch (Exception ex)
                {
                    return Task.FromResult(CheckResult.Unavailable($"네트워크 상태 확인 실패: {ex.Message}"));
                }
            }),

        new SystemCheck("net.proxy", "프록시 설정", CheckCategory.Network,
            "시스템 프록시가 설정되어 있는지 확인합니다. 게임 지연의 원인이 될 수 있습니다.",
            _ =>
            {
                var enabled = ReadInt(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\Internet Settings", "ProxyEnable");
                var server = Read(RegistryHive.CurrentUser,
                    @"Software\Microsoft\Windows\CurrentVersion\Internet Settings", "ProxyServer") as string;

                return enabled == 1
                    ? Task.FromResult(CheckResult.Warn($"프록시 사용 중: {server}",
                        "프록시를 사용하지 않는다면 설정 > 네트워크 > 프록시에서 끄세요."))
                    : Task.FromResult(CheckResult.Pass("프록시 사용 안 함"));
            })

    };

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

                var bytes = raw switch
                {
                    long l => l,
                    int i => i,
                    byte[] { Length: 8 } b => BitConverter.ToInt64(b, 0),
                    _ => 0L
                };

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

    private static (string Provider, DateTime Date)? FindGpuDriver()
    {
        try
        {
            using var baseKey = RegistryValueCodec.OpenBase(RegistryHive.LocalMachine);
            using var classKey = baseKey.OpenSubKey(GpuClass, writable: false);

            if (classKey is null)
            {
                return null;
            }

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

                var provider = gpu.GetValue("ProviderName") as string;
                var date = gpu.GetValue("DriverDate") as string;

                if (string.IsNullOrWhiteSpace(provider) || string.IsNullOrWhiteSpace(date))
                {
                    continue;
                }

                if (provider.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
                    provider.Contains("Advanced Micro", StringComparison.OrdinalIgnoreCase) ||
                    provider.Contains("AMD", StringComparison.OrdinalIgnoreCase) ||
                    provider.Contains("Intel", StringComparison.OrdinalIgnoreCase))
                {
                    if (DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                    {
                        return (provider, parsed);
                    }
                }
            }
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
