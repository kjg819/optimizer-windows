using Optimizer.Core.Infrastructure;

namespace Optimizer.Core.Tests;

public sealed class LogCleanupTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(), "optimizer-log-tests", Guid.NewGuid().ToString("N"));

    public LogCleanupTests()
    {
        Directory.CreateDirectory(_root);
    }

    [Fact]
    public void CleanupDirectory_RemovesOldDailyAndSelfTestLogs()
    {
        var oldDaily = CreateDailyLog(DateTime.Today.AddDays(-10));
        var recentDaily = CreateDailyLog(DateTime.Today.AddDays(-1));
        var oldSelfTest = CreateLog("self-test-old.log", DateTime.Now.AddDays(-10));
        var recentSelfTest = CreateLog("self-test-new.log", DateTime.Now);

        Log.CleanupDirectory(_root, keepDays: 7, maxBytes: 5 * 1024 * 1024);

        Assert.False(File.Exists(oldDaily));
        Assert.False(File.Exists(oldSelfTest));
        Assert.True(File.Exists(recentDaily));
        Assert.True(File.Exists(recentSelfTest));
    }

    [Fact]
    public void CleanupDirectory_TrimsOldestLogs_WhenOverSizeLimit()
    {
        var oldest = CreateDailyLog(DateTime.Today.AddDays(-3), 1000);
        var older = CreateDailyLog(DateTime.Today.AddDays(-2), 1000);
        var recent = CreateDailyLog(DateTime.Today.AddDays(-1), 1000);
        var today = CreateDailyLog(DateTime.Today, 1000);

        Log.CleanupDirectory(_root, keepDays: 7, maxBytes: 2500);

        Assert.False(File.Exists(oldest));
        Assert.False(File.Exists(older));
        Assert.True(File.Exists(recent));
        Assert.True(File.Exists(today));
    }

    [Fact]
    public void CleanupDirectory_MissingFolder_DoesNotThrow()
    {
        Log.CleanupDirectory(Path.Combine(_root, "missing"));
    }

    private string CreateDailyLog(DateTime date, int bytes = 100) =>
        CreateLog($"{date:yyyy-MM-dd}.log", date, bytes);

    private string CreateLog(string name, DateTime lastWrite, int bytes = 100)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllText(path, new string('x', bytes));
        File.SetLastWriteTime(path, lastWrite);
        return path;
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch
        {
            // 무시
        }
    }
}
