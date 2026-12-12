using Optimizer.Core.Infrastructure;

namespace Optimizer.Core.Tests;

public sealed class LogTests
{
    [Fact]
    public void Flush_WritesQueuedLines()
    {
        var directory = Path.Combine(
            Path.GetTempPath(), "optimizer-log-" + Guid.NewGuid().ToString("N"));
        var previous = Log.DirectoryOverride;

        try
        {
            Log.DirectoryOverride = directory;
            Log.Info("buffer-test");
            Log.Flush();

            var file = Path.Combine(directory, $"{DateTime.Now:yyyy-MM-dd}.log");
            Assert.True(File.Exists(file));
            Assert.Contains("buffer-test", File.ReadAllText(file));
        }
        finally
        {
            Log.Flush();
            Log.DirectoryOverride = previous;

            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch
            {
                // 무시
            }
        }
    }
}
