using System.IO;
using Optimizer.Core.Cleanup;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

public sealed class CleanupAgeTests
{
    [Fact]
    public void Execute_SkipsFilesNewerThanMinimumAge()
    {
        var directory = Path.Combine(Path.GetTempPath(), "optimizer-age-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var oldFile = Path.Combine(directory, "old.tmp");
        var newFile = Path.Combine(directory, "new.tmp");

        try
        {
            File.WriteAllBytes(oldFile, new byte[128]);
            File.WriteAllBytes(newFile, new byte[128]);
            File.SetLastWriteTimeUtc(oldFile, DateTime.UtcNow.AddHours(-48));

            var target = new CleanupTarget(
                "age.test",
                "나이 테스트",
                "테스트",
                CleanupKind.DirectoryFiles,
                RiskLevel.Low,
                requiresAdmin: false,
                defaultEnabled: true,
                resolvePaths: () => new[] { directory },
                pattern: "*.tmp",
                recursive: false,
                minimumAge: TimeSpan.FromHours(24));

            var result = new CleanupEngine().Execute(target);

            Assert.Equal(1, result.DeletedFiles);
            Assert.False(File.Exists(oldFile));
            Assert.True(File.Exists(newFile));
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch
            {
                // 테스트 정리 실패는 무시한다.
            }
        }
    }
}
