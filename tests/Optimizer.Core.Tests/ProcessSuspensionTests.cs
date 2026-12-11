using System.IO;
using Optimizer.Core.Processes;

namespace Optimizer.Core.Tests;

public sealed class ProcessSuspensionTests
{
    private static string TempPath() =>
        Path.Combine(Path.GetTempPath(), $"opt-paused-{Guid.NewGuid():N}.json");

    [Fact]
    public void Store_RoundTripsAndClears()
    {
        var path = TempPath();

        try
        {
            var store = new PausedProcessStore(path);
            store.Save(new[] { new PausedProcess(100, "discord", @"C:\Discord.exe") });

            var loaded = store.Load();
            Assert.Single(loaded);
            Assert.Equal(100, loaded[0].Id);

            store.Save(Array.Empty<PausedProcess>());
            Assert.Empty(store.Load());
            Assert.False(File.Exists(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void CorruptStore_LoadsEmpty()
    {
        var path = TempPath();

        try
        {
            File.WriteAllText(path, "{ not json");
            Assert.Empty(new PausedProcessStore(path).Load());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ResumePending_WithoutFile_IsNoOp()
    {
        var path = TempPath();
        var store = new PausedProcessStore(path);

        var (resumed, failed) = ProcessSuspension.ResumePending(store);

        Assert.Equal(0, resumed);
        Assert.Equal(0, failed);
    }
}
