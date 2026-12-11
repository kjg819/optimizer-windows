using Optimizer.Core.Processes;
using Optimizer.Views;

namespace Optimizer.App.Tests;

public sealed class BackgroundAppRowTests
{
    private static BackgroundAppRow Row(string name, string path = @"C:\Apps\app.exe")
    {
        var group = new BackgroundAppGroup(name, new[]
        {
            new BackgroundProcess(1, name, path, 1024, TimeSpan.Zero, null, true)
        });

        return new BackgroundAppRow(group);
    }

    [Fact]
    public void Search_MatchesNamePathAndCategory()
    {
        var row = Row("chrome", @"C:\Program Files\Google\Chrome\chrome.exe");

        Assert.True(row.Matches("chrome"));
        Assert.True(row.Matches("Google"));
        Assert.True(row.Matches("브라우저"));
        Assert.False(row.Matches("discord"));
    }

    [Fact]
    public void Search_Empty_MatchesEverything()
    {
        Assert.True(Row("app").Matches(string.Empty));
        Assert.True(Row("app").Matches("  "));
    }

    [Fact]
    public void Recommended_OnlyUpdater()
    {
        Assert.True(Row("GoogleUpdate").IsRecommended);
        Assert.False(Row("chrome").IsRecommended);
        Assert.False(Row("OneDrive").IsRecommended);
    }
}
