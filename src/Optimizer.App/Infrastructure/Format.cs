namespace Optimizer.Infrastructure;

public static class Format
{
    private static readonly string[] Units = { "B", "KB", "MB", "GB", "TB" };

    public static string Bytes(double bytes)
    {
        if (bytes <= 0)
        {
            return "0 B";
        }

        var unit = 0;
        while (bytes >= 1024 && unit < Units.Length - 1)
        {
            bytes /= 1024;
            unit++;
        }

        return unit switch
        {
            0 or 1 => $"{bytes:0} {Units[unit]}",
            2 => bytes == Math.Truncate(bytes)
                ? $"{bytes:0} {Units[unit]}"
                : $"{bytes:0.0} {Units[unit]}",
            _ => $"{bytes:0.0} {Units[unit]}"
        };
    }

    public static string Percent(double value) => $"{Math.Clamp(value, 0, 100):0}%";

    /// <summary>초당 바이트를 네트워크 표기(bit/s)로 바꾼다.</summary>
    public static string BitRate(double bytesPerSecond)
    {
        if (bytesPerSecond <= 0)
        {
            return "0 bps";
        }

        var bits = bytesPerSecond * 8;

        if (bits >= 1_000_000_000)
        {
            return $"{bits / 1_000_000_000:0.0} Gbps";
        }

        if (bits >= 1_000_000)
        {
            return $"{bits / 1_000_000:0.0} Mbps";
        }

        if (bits >= 1_000)
        {
            return $"{bits / 1_000:0} Kbps";
        }

        return $"{bits:0} bps";
    }
}
