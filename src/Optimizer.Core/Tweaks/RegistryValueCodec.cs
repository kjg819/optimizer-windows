using System.Globalization;
using Microsoft.Win32;

namespace Optimizer.Core.Tweaks;

/// <summary>레지스트리 값 타입 변환/표기 유틸.</summary>
public static class RegistryValueCodec
{
    public static string KindName(RegistryValueKind kind) => kind switch
    {
        RegistryValueKind.DWord => "REG_DWORD",
        RegistryValueKind.QWord => "REG_QWORD",
        RegistryValueKind.String => "REG_SZ",
        RegistryValueKind.ExpandString => "REG_EXPAND_SZ",
        RegistryValueKind.Binary => "REG_BINARY",
        RegistryValueKind.MultiString => "REG_MULTI_SZ",
        _ => "REG_NONE"
    };

    public static RegistryValueKind KindFromName(string? name) => name switch
    {
        "REG_DWORD" => RegistryValueKind.DWord,
        "REG_QWORD" => RegistryValueKind.QWord,
        "REG_SZ" => RegistryValueKind.String,
        "REG_EXPAND_SZ" => RegistryValueKind.ExpandString,
        "REG_BINARY" => RegistryValueKind.Binary,
        "REG_MULTI_SZ" => RegistryValueKind.MultiString,
        _ => RegistryValueKind.String
    };

    public static string Text(object? value) => value switch
    {
        null => "(없음)",
        int i => i.ToString(CultureInfo.InvariantCulture),
        long l => l.ToString(CultureInfo.InvariantCulture),
        string s => s.Length == 0 ? "(빈 값)" : s,
        string[] arr => string.Join(", ", arr),
        byte[] bytes => $"{bytes.Length} bytes",
        _ => value.ToString() ?? "(없음)"
    };

    public static string? Raw(object? value) => value switch
    {
        null => null,
        int i => i.ToString(CultureInfo.InvariantCulture),
        long l => l.ToString(CultureInfo.InvariantCulture),
        string s => s,
        string[] arr => string.Join("\u0001", arr),
        byte[] bytes => Convert.ToBase64String(bytes),
        _ => value.ToString()
    };

    public static object Decode(string? type, string? raw)
    {
        if (raw is null)
        {
            return string.Empty;
        }

        return type switch
        {
            "REG_DWORD" => int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i : 0,
            "REG_QWORD" => long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var l) ? l : 0L,
            "REG_BINARY" => Convert.FromBase64String(raw),
            "REG_MULTI_SZ" => raw.Length == 0 ? Array.Empty<string>() : raw.Split('\u0001'),
            _ => raw
        };
    }

    public static string HiveName(RegistryHive hive) => hive switch
    {
        RegistryHive.LocalMachine => "HKLM",
        RegistryHive.CurrentUser => "HKCU",
        RegistryHive.ClassesRoot => "HKCR",
        RegistryHive.Users => "HKU",
        _ => hive.ToString()
    };

    public static bool AreEqual(object? current, object? desired) =>
        string.Equals(Raw(current), Raw(desired), StringComparison.OrdinalIgnoreCase);

    public static RegistryKey OpenBase(RegistryHive hive) =>
        RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
}
