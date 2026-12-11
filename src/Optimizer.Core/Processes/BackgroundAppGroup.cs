namespace Optimizer.Core.Processes;/// <summary>같은 앱 이름의 프로세스를 묶은 것. 브라우저처럼 여러 프로세스를 쓰는 앱을 한 줄로 보여준다.</summary>
public sealed record BackgroundAppGroup(string Name, IReadOnlyList<BackgroundProcess> Processes)
{
    public int Count => Processes.Count;

    public long WorkingSetBytes => Processes.Sum(process => process.WorkingSetBytes);

    public TimeSpan CpuTime => TimeSpan.FromTicks(Processes.Sum(process => process.CpuTime.Ticks));

    public string? Path => Processes
        .Select(process => process.Path)
        .FirstOrDefault(path => !string.IsNullOrWhiteSpace(path));
}

public static class BackgroundAppGrouper
{
    /// <summary>이름으로 묶고 메모리 합계 순으로 정렬한다.</summary>
    public static IReadOnlyList<BackgroundAppGroup> Group(
        IEnumerable<BackgroundProcess> processes,
        int max = 40)
    {
        return processes
            .GroupBy(
                process => BackgroundProcessService.NormalizeName(process.Name),
                StringComparer.OrdinalIgnoreCase)
            .Select(group => new BackgroundAppGroup(
                group.First().Name,
                group.OrderByDescending(process => process.WorkingSetBytes).ToList()))
            .OrderByDescending(group => group.WorkingSetBytes)
            .ThenBy(group => group.Name, StringComparer.OrdinalIgnoreCase)
            .Take(Math.Clamp(max, 1, 200))
            .ToList();
    }
}
