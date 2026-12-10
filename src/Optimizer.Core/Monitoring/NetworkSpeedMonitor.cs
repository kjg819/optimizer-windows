using System.Diagnostics;
using System.Net.NetworkInformation;

namespace Optimizer.Core.Monitoring;

/// <summary>네트워크 송/수신 속도 한 샘플 (bytes/sec).</summary>
public readonly record struct NetworkSpeedSample(double DownBytesPerSecond, double UpBytesPerSecond);

/// <summary>
/// 활성 네트워크 인터페이스의 누적 바이트를 비교해 초당 속도를 계산한다.
/// 첫 호출은 기준값만 잡고 0을 반환한다.
/// </summary>
public sealed class NetworkSpeedMonitor
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private long _prevReceived;
    private long _prevSent;
    private TimeSpan _prevTime;
    private bool _primed;

    public NetworkSpeedSample Sample()
    {
        var (received, sent) = ReadTotals();
        var now = _clock.Elapsed;

        if (!_primed)
        {
            _primed = true;
            _prevReceived = received;
            _prevSent = sent;
            _prevTime = now;
            return new NetworkSpeedSample(0, 0);
        }

        var elapsed = (now - _prevTime).TotalSeconds;
        var down = 0.0;
        var up = 0.0;

        if (elapsed > 0.05)
        {
            down = Math.Max(0, (received - _prevReceived) / elapsed);
            up = Math.Max(0, (sent - _prevSent) / elapsed);
        }

        _prevReceived = received;
        _prevSent = sent;
        _prevTime = now;

        return new NetworkSpeedSample(down, up);
    }

    private static (long Received, long Sent) ReadTotals()
    {
        long received = 0;
        long sent = 0;

        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up)
                {
                    continue;
                }

                if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                {
                    continue;
                }

                // 호스트의 가상 스위치 어댑터는 같은 트래픽을 중복 집계한다.
                if (nic.Name.StartsWith("vEthernet", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var stats = nic.GetIPStatistics();
                received += stats.BytesReceived;
                sent += stats.BytesSent;
            }
        }
        catch
        {
            // 네트워크 정보를 읽지 못하면 0으로 둔다.
        }

        return (received, sent);
    }
}
