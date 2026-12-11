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

    [Fact]
    public void Execute_SkipsExcludedDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "optimizer-exclude-" + Guid.NewGuid().ToString("N"));
        var excluded = Path.Combine(directory, ".net");
        Directory.CreateDirectory(excluded);
        var rootFile = Path.Combine(directory, "root.tmp");
        var nestedFile = Path.Combine(excluded, "nested.tmp");

        try
        {
            File.WriteAllBytes(rootFile, new byte[128]);
            File.WriteAllBytes(nestedFile, new byte[128]);

            var target = new CleanupTarget(
                "temp.user",
                "사용자 임시 파일",
                "테스트",
                CleanupKind.DirectoryFiles,
                RiskLevel.Low,
                requiresAdmin: false,
                defaultEnabled: true,
                resolvePaths: () => new[] { directory },
                pattern: "*.tmp",
                recursive: true,
                excludedDirectoryNames: new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".net" });

            var result = new CleanupEngine().Execute(target);

            Assert.Equal(1, result.DeletedFiles);
            Assert.False(File.Exists(rootFile));
            Assert.True(File.Exists(nestedFile));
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
