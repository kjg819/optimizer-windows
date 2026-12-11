using System.Text.Json;
using Optimizer.Core.Infrastructure;

namespace Optimizer.Core.Checks;

/// <summary>네트워크 공유 진단 한 줄.</summary>
public sealed record ShareDiagnostic(
    string Id,
    string Title,
    string Status,
    string Detail,
    string? SettingsUri = null)
{
    public bool IsProblem => Status is "문제" or "주의";
}

/// <summary>네트워크 공유 진단 결과.</summary>
public sealed record ShareDiagnosticReport(
    IReadOnlyList<ShareDiagnostic> Items,
    string? Error = null)
{
    public bool HasProblems => Items.Any(item => item.IsProblem);
    public bool IsEmpty => Items.Count == 0;
}

/// <summary>
/// "프린터·폴더 공유가 안 된다" 상황을 읽기 전용으로 진단한다.
/// 서비스를 켜거나 설정을 바꾸지 않고, 원인 후보와 설정 경로만 알려준다.
/// </summary>
public static class ShareDiagnostics
{
    private const string SettingsPrinters = "ms-settings:printers";
    private const string SettingsNetwork = "ms-settings:network-status";
    private const string SettingsSharing = "ms-settings:network-sharing";

    public static async Task<ShareDiagnosticReport> RunAsync(CancellationToken ct = default)
    {
        var output = await Task.Run(() => ProcessRunner.RunPowerShell(Script, 20000, ct), ct)
            .ConfigureAwait(false);

        if (output.TimedOut)
        {
            return new ShareDiagnosticReport(Array.Empty<ShareDiagnostic>(),
                "진단이 시간 초과되었습니다. 잠시 후 다시 시도하세요.");
        }

        if (string.IsNullOrWhiteSpace(output.Output))
        {
            return new ShareDiagnosticReport(Array.Empty<ShareDiagnostic>(),
                "진단 정보를 읽지 못했습니다. 관리자 권한으로 다시 시도해 보세요.");
        }

        try
        {
            return Parse(output.Output);
        }
        catch (Exception ex)
        {
            Log.Warn($"네트워크 공유 진단 파싱 실패: {ex.Message}");
            return new ShareDiagnosticReport(Array.Empty<ShareDiagnostic>(),
                "진단 결과를 해석하지 못했습니다.");
        }
    }

    /// <summary>PowerShell 결과(JSON)를 화면 항목으로 바꾼다.</summary>
    public static ShareDiagnosticReport Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        var services = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (root.TryGetProperty("services", out var serviceArray) && serviceArray.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in serviceArray.EnumerateArray())
            {
                var name = item.TryGetProperty("name", out var nameElement) ? nameElement.GetString() : null;
                var status = item.TryGetProperty("status", out var statusElement) ? statusElement.GetString() : null;

                if (!string.IsNullOrWhiteSpace(name))
                {
                    services[name] = status ?? "Unknown";
                }
            }
        }

        var guest = -2;
        if (root.TryGetProperty("guest", out var guestElement) && guestElement.ValueKind == JsonValueKind.Number)
        {
            guest = guestElement.GetInt32();
        }

        var firewall = -2;
        if (root.TryGetProperty("firewall", out var firewallElement) && firewallElement.ValueKind == JsonValueKind.Number)
        {
            firewall = firewallElement.GetInt32();
        }

        var items = new List<ShareDiagnostic>
        {
            Service(services, "LanmanServer", "파일 공유 서버", "서버 서비스를 켜세요.", SettingsSharing),
            Service(services, "LanmanWorkstation", "워크스테이션 서비스", "워크스테이션 서비스를 켜세요.", SettingsSharing),
            Service(services, "Spooler", "인쇄 스풀러", "프린터 공유에는 인쇄 스풀러가 필요합니다.", SettingsPrinters),
            Service(services, "fdPHost", "네트워크 검색(호스트)", "네트워크 검색을 켜세요.", SettingsSharing),
            Service(services, "FDResPub", "네트워크 검색(게시)", "네트워크 검색을 켜세요.", SettingsSharing)
        };

        items.Add(guest switch
        {
            1 => new ShareDiagnostic("smb.guest", "SMB 손님 로그온", "주의",
                "손님 로그온이 허용되어 있습니다. 보안상 끄는 것이 좋습니다.", SettingsSharing),
            0 => new ShareDiagnostic("smb.guest", "SMB 손님 로그온", "정상",
                "손님 로그온이 꺼져 있습니다.", SettingsSharing),
            _ => new ShareDiagnostic("smb.guest", "SMB 손님 로그온", "확인 불가",
                "손님 로그온 상태를 읽지 못했습니다.", SettingsSharing)
        });

        items.Add(firewall switch
        {
            > 0 => new ShareDiagnostic("fw.sharing", "파일 및 프린터 공유 방화벽", "정상",
                $"공유 허용 규칙 {firewall}개가 켜져 있습니다.", SettingsNetwork),
            0 => new ShareDiagnostic("fw.sharing", "파일 및 프린터 공유 방화벽", "문제",
                "공유 허용 규칙이 꺼져 있습니다. 방화벽에서 파일 및 프린터 공유를 허용하세요.", SettingsNetwork),
            _ => new ShareDiagnostic("fw.sharing", "파일 및 프린터 공유 방화벽", "확인 불가",
                "방화벽 규칙을 읽지 못했습니다. 관리자 권한으로 다시 시도해 보세요.", SettingsNetwork)
        });

        return new ShareDiagnosticReport(items);
    }

    private static ShareDiagnostic Service(
        IReadOnlyDictionary<string, string> services,
        string name,
        string title,
        string advice,
        string settingsUri)
    {
        if (!services.TryGetValue(name, out var status) ||
            status.Equals("Missing", StringComparison.OrdinalIgnoreCase))
        {
            return new ShareDiagnostic(name, title, "확인 불가", "서비스를 찾지 못했습니다.", settingsUri);
        }

        return status.Equals("Running", StringComparison.OrdinalIgnoreCase)
            ? new ShareDiagnostic(name, title, "정상", "실행 중입니다.", settingsUri)
            : new ShareDiagnostic(name, title, "문제", $"중지됨({status}). {advice}", settingsUri);
    }

    /// <summary>
    /// 서비스 상태·손님 로그온·공유 방화벽 규칙을 한 번에 읽는다.
    /// 값은 바꾸지 않는다.
    /// </summary>
    private const string Script = """
        $names = 'LanmanServer','LanmanWorkstation','Spooler','fdPHost','FDResPub'
        $services = foreach ($n in $names) {
            $s = Get-Service -Name $n -ErrorAction SilentlyContinue
            [pscustomobject]@{
                name = $n
                status = if ($s) { $s.Status.ToString() } else { 'Missing' }
            }
        }
        $guest = 0
        try {
            $parameters = Get-ItemProperty -Path 'HKLM:\SYSTEM\CurrentControlSet\Services\LanmanWorkstation\Parameters' -ErrorAction Stop
            if ($null -ne $parameters.AllowInsecureGuestAuth) { $guest = [int]$parameters.AllowInsecureGuestAuth }
        } catch { $guest = -1 }
        $firewall = 0
        try {
            $firewall = @(Get-NetFirewallRule -Group '@FirewallAPI.dll,-28502' -ErrorAction Stop |
                Where-Object { $_.Enabled -eq 'True' }).Count
        } catch { $firewall = -1 }
        [pscustomobject]@{ services = @($services); guest = $guest; firewall = $firewall } | ConvertTo-Json -Compress -Depth 4
        """;
}
