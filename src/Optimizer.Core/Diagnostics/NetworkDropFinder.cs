using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using Optimizer.Core.Infrastructure;

namespace Optimizer.Core.Diagnostics;

/// <summary>핑 대상.</summary>
public sealed record DropTarget(string Key, string Name, string Address);

/// <summary>게이트웨이 후보. InterfaceIndex는 기본 경로 판정에 쓴다.</summary>
public sealed record GatewayCandidate(int InterfaceIndex, string Address);

/// <summary>한 번의 핑 결과. RttMs가 null이면 응답 없음.</summary>
public sealed record DropProbe(string Key, int? RttMs);

/// <summary>1초 동안 세 대상의 결과.</summary>
public sealed record DropRound(DateTimeOffset At, bool RouterOk, bool KoreaOk, bool CloudflareOk);

/// <summary>끊김 원인 추정.</summary>
public sealed record DropVerdict(string Title, string Detail);

public sealed record NetworkDropProgress(int Completed, int Total, IReadOnlyList<DropProbe> Probes);

/// <summary>끊김 측정 결과. 로그 파일 경로를 함께 돌려준다.</summary>
public sealed record NetworkDropReport(
    DropVerdict Verdict,
    IReadOnlyList<DropRound> Rounds,
    IReadOnlyList<DropTarget> Targets,
    TimeSpan Duration,
    string LogPath,
    DateTimeOffset StartedAt,
    DateTimeOffset EndedAt,
    bool Completed)
{
    public int TotalRounds => Rounds.Count;

    public int LostRounds => Rounds.Count(round =>
        !round.RouterOk || !round.KoreaOk || !round.CloudflareOk);
}

/// <summary>
/// 공유기·국내 DNS·Cloudflare에 동시에 핑을 보내 끊긴 시각을 기록한다.
/// 읽기 전용이며 네트워크 설정을 바꾸지 않는다. 사용자가 누를 때만 측정한다.
/// </summary>
public static class NetworkDropAnalyzer
{
    public static DropVerdict Analyze(IReadOnlyList<DropRound> rounds, bool hasRouter)
    {
        if (rounds.Count == 0)
        {
            return new DropVerdict("측정값 없음", "핑을 한 번도 보내지 못했습니다.");
        }

        var failed = rounds.Where(round => HasFailure(round, hasRouter)).ToList();

        if (failed.Count == 0)
        {
            return new DropVerdict("끊김 없음",
                $"{rounds.Count}회 측정 동안 모든 대상이 응답했습니다.");
        }

        var allDown = hasRouter
            ? rounds.Count(round => !round.RouterOk && !round.KoreaOk && !round.CloudflareOk)
            : 0;

        var allExternalDown = rounds.Count(round => !round.KoreaOk && !round.CloudflareOk);

        var internetDown = hasRouter
            ? rounds.Count(round => round.RouterOk && !round.KoreaOk && !round.CloudflareOk)
            : 0;

        var routerOnlyDown = hasRouter
            ? rounds.Count(round => !round.RouterOk && round.KoreaOk && round.CloudflareOk)
            : 0;

        var koreaOnlyDown = rounds.Count(round =>
            (hasRouter ? round.RouterOk : true) && !round.KoreaOk && round.CloudflareOk);

        var cloudflareOnlyDown = rounds.Count(round =>
            (hasRouter ? round.RouterOk : true) && round.KoreaOk && !round.CloudflareOk);

        var first = failed[0].At.LocalDateTime.ToString("HH:mm:ss");

        if (allDown > 0)
        {
            return new DropVerdict("PC·공유기 구간 문제 가능",
                $"{first}에 공유기와 외부 서버가 함께 끊겼습니다 ({allDown}회). " +
                "PC의 Wi-Fi·랜선·공유기 전원을 먼저 확인하세요.");
        }

        if (!hasRouter && allExternalDown > 0)
        {
            return new DropVerdict("통신사·PC 네트워크 문제 가능성",
                $"{first}에 외부 서버 두 곳이 동시에 끊겼습니다 ({allExternalDown}회). " +
                "공유기 주소를 찾지 못해 구간을 더 나누지 못했습니다. PC 네트워크와 통신사 회선을 확인하세요.");
        }

        if (internetDown > 0)
        {
            return new DropVerdict("통신사 구간 문제 가능성",
                $"{first}에 공유기는 정상인데 국내·Cloudflare가 동시에 끊겼습니다 ({internetDown}회). " +
                "통신사 AS에 이 로그를 보여 주세요.");
        }

        if (routerOnlyDown > 0)
        {
            return new DropVerdict("공유기 응답 없음 · 인터넷은 정상",
                $"{first}에 공유기만 응답하지 않았습니다 ({routerOnlyDown}회). " +
                "공유기가 핑 응답을 막는 설정일 수 있습니다. 끊김이 계속되면 공유기를 재부팅하세요.");
        }

        if (koreaOnlyDown > 0 || cloudflareOnlyDown > 0)
        {
            var target = koreaOnlyDown > 0 ? "국내(KT DNS)" : "Cloudflare";
            return new DropVerdict("특정 서버 구간 손실",
                $"{first}에 {target}만 응답하지 않았습니다. 해당 서버나 경로 문제일 수 있습니다.");
        }

        return new DropVerdict("간헐적 손실 (구간 혼합)",
            $"{first}부터 여러 구간에서 간헐적으로 응답이 끊겼습니다. 아래 기록을 확인하세요.");
    }

    private static bool HasFailure(DropRound round, bool hasRouter) =>
        (hasRouter && !round.RouterOk) || !round.KoreaOk || !round.CloudflareOk;
}

/// <summary>공유기·국내 DNS·Cloudflare 동시 핑 측정기.</summary>
public sealed class NetworkDropFinder
{
    public const string RouterKey = "router";
    public const string KoreaKey = "korea";
    public const string CloudflareKey = "cloudflare";

    private const int PingTimeoutMs = 1000;

    public static IReadOnlyList<DropTarget> CreateTargets()
    {
        var targets = new List<DropTarget>();
        var gateway = TryGetGateway();

        if (!string.IsNullOrWhiteSpace(gateway))
        {
            targets.Add(new DropTarget(RouterKey, "공유기", gateway));
        }

        targets.Add(new DropTarget(KoreaKey, "국내 (KT DNS)", "168.126.63.1"));
        targets.Add(new DropTarget(CloudflareKey, "Cloudflare", "1.1.1.1"));
        return targets;
    }

    /// <summary>지정 시간 동안 1초 간격으로 측정한다. 10초~300초로 제한한다.</summary>
    public async Task<NetworkDropReport> RunAsync(
        TimeSpan duration,
        IProgress<NetworkDropProgress>? progress = null,
        CancellationToken ct = default)
    {
        var seconds = Math.Clamp((int)Math.Round(duration.TotalSeconds), 10, 300);
        duration = TimeSpan.FromSeconds(seconds);

        var targets = CreateTargets();
        var hasRouter = targets.Any(target => target.Key == RouterKey);
        var rounds = new List<DropRound>();
        var startedAt = DateTimeOffset.Now;
        var stopwatch = Stopwatch.StartNew();
        var completed = false;

        try
        {
            while (stopwatch.Elapsed < duration)
            {
                ct.ThrowIfCancellationRequested();

                var probes = await ProbeAsync(targets, ct).ConfigureAwait(false);
                var at = DateTimeOffset.Now;

                rounds.Add(new DropRound(
                    at,
                    Ok(probes, RouterKey, hasRouter),
                    Ok(probes, KoreaKey, hasRouter),
                    Ok(probes, CloudflareKey, hasRouter)));

                progress?.Report(new NetworkDropProgress(rounds.Count, seconds, probes));

                var remaining = duration - stopwatch.Elapsed;
                if (remaining <= TimeSpan.Zero)
                {
                    break;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(1000, remaining.TotalMilliseconds)), ct)
                    .ConfigureAwait(false);
            }

            completed = true;
        }
        catch (OperationCanceledException)
        {
            // 중지해도 그때까지의 기록은 남긴다.
        }

        var verdict = NetworkDropAnalyzer.Analyze(rounds, hasRouter);
        if (!completed)
        {
            verdict = new DropVerdict($"측정 중지 — {verdict.Title}",
                $"{rounds.Count}회 측정 후 중지했습니다. {verdict.Detail}");
        }

        var endedAt = DateTimeOffset.Now;
        var logPath = TryWriteLog(verdict, rounds, targets, duration, startedAt, endedAt, completed, hasRouter);

        return new NetworkDropReport(
            verdict, rounds, targets, duration, logPath, startedAt, endedAt, completed);
    }

    private static async Task<IReadOnlyList<DropProbe>> ProbeAsync(
        IReadOnlyList<DropTarget> targets,
        CancellationToken ct)
    {
        var tasks = targets.Select(target => ProbeOneAsync(target, ct)).ToArray();
        return await Task.WhenAll(tasks).ConfigureAwait(false);
    }

    private static async Task<DropProbe> ProbeOneAsync(DropTarget target, CancellationToken ct)
    {
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(target.Address, PingTimeoutMs).ConfigureAwait(false);

            ct.ThrowIfCancellationRequested();

            return new DropProbe(
                target.Key,
                reply.Status == IPStatus.Success ? (int)reply.RoundtripTime : null);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // 네트워크가 완전히 끊기면 Ping이 예외를 던진다.
            return new DropProbe(target.Key, null);
        }
    }

    private static bool Ok(IReadOnlyList<DropProbe> probes, string key, bool hasRouter)
    {
        if (key == RouterKey && !hasRouter)
        {
            return true;
        }

        return probes.FirstOrDefault(probe => probe.Key == key)?.RttMs is not null;
    }

    /// <summary>
    /// 기본 경로(1.1.1.1로 나가는 어댑터)의 게이트웨이를 우선 사용한다.
    /// VPN·가상 어댑터가 기본 경로면 공유기 핑은 생략한다. (엉뚱한 주소를 공유기로 표시하지 않음)
    /// </summary>
    private static string TryGetGateway()
    {
        try
        {
            var bestIndex = TryGetBestInterfaceIndex();
            var entries = new List<(NetworkInterface Adapter, int Index, string Address)>();

            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up ||
                    adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                {
                    continue;
                }

                var properties = adapter.GetIPProperties();
                int index;

                try
                {
                    index = properties.GetIPv4Properties()?.Index ?? -1;
                }
                catch
                {
                    continue;
                }

                if (index < 0)
                {
                    continue;
                }

                var gateway = properties.GatewayAddresses
                    .FirstOrDefault(item =>
                        item.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork &&
                        !item.Address.Equals(IPAddress.Any));

                if (gateway is null)
                {
                    continue;
                }

                if (IsTunnelOrVirtual(adapter.Description))
                {
                    // 기본 경로가 VPN이면 아래에서 빈 값을 돌려 공유기 핑을 생략한다.
                    continue;
                }

                entries.Add((adapter, index, gateway.Address.ToString()));
            }

            if (bestIndex > 0)
            {
                return SelectGateway(
                    entries.Select(entry => new GatewayCandidate(entry.Index, entry.Address)).ToList(),
                    bestIndex);
            }

            return entries
                .OrderBy(entry => Priority(entry.Adapter.NetworkInterfaceType))
                .Select(entry => entry.Address)
                .FirstOrDefault() ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>기본 경로 어댑터의 게이트웨이를 고른다. 기본 경로가 목록에 없으면 빈 값을 돌려준다.</summary>
    public static string SelectGateway(IReadOnlyList<GatewayCandidate> candidates, int bestIndex)
    {
        if (bestIndex > 0)
        {
            return candidates
                .FirstOrDefault(candidate => candidate.InterfaceIndex == bestIndex)
                ?.Address ?? string.Empty;
        }

        return candidates.FirstOrDefault()?.Address ?? string.Empty;
    }

    private static int TryGetBestInterfaceIndex()
    {
        try
        {
            var target = IPAddress.Parse("1.1.1.1");
            var address = BitConverter.ToUInt32(target.GetAddressBytes(), 0);
            return GetBestInterface(address, out var index) == 0 ? (int)index : 0;
        }
        catch
        {
            return 0;
        }
    }

    private static bool IsTunnelOrVirtual(string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return false;
        }

        return description.Contains("VPN", StringComparison.OrdinalIgnoreCase) ||
               description.Contains("TAP-", StringComparison.OrdinalIgnoreCase) ||
               description.Contains("WireGuard", StringComparison.OrdinalIgnoreCase) ||
               description.Contains("OpenVPN", StringComparison.OrdinalIgnoreCase) ||
               description.Contains("Tailscale", StringComparison.OrdinalIgnoreCase) ||
               description.Contains("ZeroTier", StringComparison.OrdinalIgnoreCase) ||
               description.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase) ||
               description.Contains("Virtual", StringComparison.OrdinalIgnoreCase) ||
               description.Contains("VMware", StringComparison.OrdinalIgnoreCase) ||
               description.Contains("Loopback", StringComparison.OrdinalIgnoreCase);
    }

    private static int Priority(NetworkInterfaceType type) => type switch
    {
        NetworkInterfaceType.Ethernet => 0,
        NetworkInterfaceType.Wireless80211 => 1,
        _ => 2
    };

    [DllImport("iphlpapi.dll")]
    private static extern int GetBestInterface(uint destinationAddress, out uint bestInterfaceIndex);

    private static string TryWriteLog(
        DropVerdict verdict,
        IReadOnlyList<DropRound> rounds,
        IReadOnlyList<DropTarget> targets,
        TimeSpan duration,
        DateTimeOffset startedAt,
        DateTimeOffset endedAt,
        bool completed,
        bool hasRouter)
    {
        try
        {
            AppPaths.EnsureCreated();
            Directory.CreateDirectory(AppPaths.Logs);

            var path = Path.Combine(AppPaths.Logs,
                $"network-drop-{startedAt.LocalDateTime:yyyyMMdd-HHmmss}.txt");

            var text = BuildLog(verdict, rounds, targets, duration, startedAt, endedAt, completed, hasRouter);
            File.WriteAllText(path, text, new UTF8Encoding(false));
            return path;
        }
        catch (Exception ex)
        {
            Log.Warn($"네트워크 끊김 로그 저장 실패: {ex.Message}");
            return string.Empty;
        }
    }

    private static string BuildLog(
        DropVerdict verdict,
        IReadOnlyList<DropRound> rounds,
        IReadOnlyList<DropTarget> targets,
        TimeSpan duration,
        DateTimeOffset startedAt,
        DateTimeOffset endedAt,
        bool completed,
        bool hasRouter)
    {
        var builder = new StringBuilder();
        builder.AppendLine("Optimizer 네트워크 끊김 기록");
        builder.AppendLine($"시작: {startedAt.LocalDateTime:yyyy-MM-dd HH:mm:ss}");
        builder.AppendLine($"종료: {endedAt.LocalDateTime:yyyy-MM-dd HH:mm:ss} ({(completed ? "완료" : "중지")})");
        builder.AppendLine($"측정: {duration.TotalSeconds:0}초 · 1초 간격 · {rounds.Count}회");
        builder.AppendLine("대상: " + string.Join(", ", targets.Select(t => $"{t.Name} {t.Address}")));
        builder.AppendLine();
        builder.AppendLine($"요약: {verdict.Title}");
        builder.AppendLine($"      {verdict.Detail}");
        builder.AppendLine();

        foreach (var round in rounds.Where(round => HasFailure(round, hasRouter)))
        {
            var failures = new List<string>();

            if (hasRouter && !round.RouterOk)
            {
                failures.Add("공유기");
            }

            if (!round.KoreaOk)
            {
                failures.Add("국내(KT DNS)");
            }

            if (!round.CloudflareOk)
            {
                failures.Add("Cloudflare");
            }

            builder.AppendLine($"[{round.At.LocalDateTime:HH:mm:ss}] 응답 없음: {string.Join(", ", failures)}");
        }

        builder.AppendLine();
        builder.AppendLine("대상별 손실");

        foreach (var target in targets)
        {
            var lost = rounds.Count(round => target.Key switch
            {
                RouterKey => hasRouter && !round.RouterOk,
                KoreaKey => !round.KoreaOk,
                CloudflareKey => !round.CloudflareOk,
                _ => false
            });

            builder.AppendLine($"- {target.Name} ({target.Address}): {lost}/{rounds.Count}");
        }

        builder.AppendLine();
        builder.AppendLine("이 파일은 통신사·공유기 점검용 기록입니다. Optimizer는 네트워크 설정을 바꾸지 않았습니다.");
        return builder.ToString();
    }

    private static bool HasFailure(DropRound round, bool hasRouter) =>
        (hasRouter && !round.RouterOk) || !round.KoreaOk || !round.CloudflareOk;
}
