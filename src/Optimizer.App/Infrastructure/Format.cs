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

        return unit >= 3
            ? $"{bytes:0.0} {Units[unit]}"
            : $"{bytes:0} {Units[unit]}";
    }

    public static string Percent(double value) => $"{Math.Clamp(value, 0, 100):0}%";
}
