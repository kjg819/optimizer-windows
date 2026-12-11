using System.Globalization;

namespace Optimizer.Core.Checks;

/// <summary>
/// 페이지 파일(PagingFiles) 레지스트리 값 해석. 표시 문구와 경고 판단만 담당해 테스트할 수 있게 분리한다.
/// 값 형식: `C:\pagefile.sys <초기 MB> <최대 MB>`. 0/0은 Windows가 크기를 관리한다는 뜻이다.
/// </summary>
public static class PageFileInfo
{
    /// <summary>1GB 미만이면 "너무 작음"으로 본다. 고정 크기를 권하지 않고 시스템 관리만 안내한다.</summary>
    public const int SmallThresholdMb = 1024;

    public sealed record Entry(string Path, int InitialMb, int MaximumMb)
    {
        public bool IsSystemManaged => InitialMb == 0 && MaximumMb == 0;

        /// <summary>`C:` 형태의 드라이브 표기.</summary>
        public string Drive =>
            (System.IO.Path.GetPathRoot(Path) ?? Path)
                .TrimEnd(System.IO.Path.DirectorySeparatorChar)
                .ToUpperInvariant();
    }

    public static IReadOnlyList<Entry> Parse(string[]? values)
    {
        if (values is null || values.Length == 0)
        {
            return Array.Empty<Entry>();
        }

        var entries = new List<Entry>(values.Length);
        foreach (var raw in values)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            var parts = raw.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 3 &&
                int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var initial) &&
                int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var maximum))
            {
                entries.Add(new Entry(parts[0], initial, maximum));
            }
        }

        return entries;
    }

    /// <summary>`C: 시스템 관리`, `C: 사용자 지정 4,096–8,192 MB`처럼 표시한다.</summary>
    public static string Describe(IReadOnlyList<Entry> entries)
    {
        if (entries.Count == 0)
        {
            return "없음";
        }

        return string.Join(" / ", entries.Select(e => e.IsSystemManaged
            ? $"{e.Drive} 시스템 관리"
            : e.InitialMb == e.MaximumMb
                ? $"{e.Drive} 사용자 지정 {Mb(e.MaximumMb)} MB"
                : $"{e.Drive} 사용자 지정 {Mb(e.InitialMb)}–{Mb(e.MaximumMb)} MB"));
    }

    public static string DriveList(IReadOnlyList<Entry> entries) =>
        string.Join(" / ", entries.Select(e => e.Drive));

    /// <summary>
    /// 모든 항목이 사용자 지정인데 최대 크기 합이 <see cref="SmallThresholdMb"/> 미만이면 너무 작다고 본다.
    /// 시스템 관리 항목이 하나라도 있으면 Windows가 늘릴 수 있으므로 경고하지 않는다.
    /// </summary>
    public static bool IsTooSmall(IReadOnlyList<Entry> entries) =>
        entries.Count > 0 &&
        entries.All(e => !e.IsSystemManaged) &&
        entries.Sum(e => (long)e.MaximumMb) < SmallThresholdMb;

    private static string Mb(int value) => value.ToString("N0", CultureInfo.InvariantCulture);
}
