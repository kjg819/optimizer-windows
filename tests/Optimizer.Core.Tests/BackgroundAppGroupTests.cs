using Optimizer.Core.Processes;

namespace Optimizer.Core.Tests;

public sealed class BackgroundAppGroupTests
{
    private static BackgroundProcess Process(string name, long bytes, string? path = null) =>
        new(1, name, path, bytes, TimeSpan.Zero, null, true);

    [Fact]
    public void GroupsSameAppAndSumsMemory()
    {
        var groups = BackgroundAppGrouper.Group(new[]
        {
            Process("chrome", 100, @"C:\Chrome\chrome.exe"),
            Process("Chrome.exe", 200, @"C:\Chrome\chrome.exe"),
            Process("steam", 50)
        });

        Assert.Equal(2, groups.Count);
        Assert.Equal("chrome", groups[0].Name);
        Assert.Equal(2, groups[0].Count);
        Assert.Equal(300, groups[0].WorkingSetBytes);
    }

    [Fact]
    public void OrdersByTotalMemory()
    {
        var groups = BackgroundAppGrouper.Group(new[]
        {
            Process("a", 100),
            Process("b", 90),
            Process("b", 90)
        });

        Assert.Equal("b", groups[0].Name);
        Assert.Equal(180, groups[0].WorkingSetBytes);
    }

    [Fact]
    public void LimitsGroupCount()
    {
        var processes = Enumerable.Range(0, 60)
            .Select(index => Process($"app{index}", index));

        Assert.Equal(10, BackgroundAppGrouper.Group(processes, 10).Count);
    }
}
