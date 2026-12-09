using Optimizer.Core.Infrastructure;
using Optimizer.Core.Journal;

namespace Optimizer.Core.Tests;

public sealed class JournalStoreTests
{
    [Fact]
    public void Load_CorruptFile_MarksFailedAndKeepsBackup()
    {
        var directory = Path.Combine(Path.GetTempPath(), "optimizer-journal-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "journal.json");
        File.WriteAllText(path, "{ this is not valid json ");

        var previousLogDirectory = Log.DirectoryOverride;
        Log.DirectoryOverride = Path.Combine(directory, "logs");

        try
        {
            var store = new JournalStore(directory);

            Assert.True(store.LoadFailed, "손상된 저널은 LoadFailed로 표시되어야 한다.");
            Assert.Empty(store.Entries);
            Assert.True(File.Exists(path + ".corrupt"), "손상된 파일은 .corrupt로 보존되어야 한다.");

            // 백업 후에는 새 인스턴스가 정상(빈 목록)으로 시작한다.
            var second = new JournalStore(directory);
            Assert.False(second.LoadFailed);
            Assert.Empty(second.Entries);
        }
        finally
        {
            Log.DirectoryOverride = previousLogDirectory;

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

    [Fact]
    public void Load_MissingFile_IsNotAFailure()
    {
        var directory = Path.Combine(Path.GetTempPath(), "optimizer-journal-" + Guid.NewGuid().ToString("N"));

        try
        {
            var store = new JournalStore(directory);

            Assert.False(store.LoadFailed);
            Assert.Empty(store.Entries);
        }
        finally
        {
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
