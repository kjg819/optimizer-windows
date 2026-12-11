using Optimizer.Core.Infrastructure;
using Optimizer.Core.Journal;
using Optimizer.Core.Tweaks;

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

    [Fact]
    public void Load_LockedFile_KeepsFileAndDoesNotBackup()
    {
        var directory = Path.Combine(Path.GetTempPath(), "optimizer-journal-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "journal.json");
        File.WriteAllText(path, "[]");

        try
        {
            using var lockStream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            var store = new JournalStore(directory);

            Assert.True(store.LoadFailed);
            Assert.True(File.Exists(path));
            Assert.False(File.Exists(path + ".corrupt"));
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

    [Fact]
    public void Reload_Failure_KeepsExistingEntries()
    {
        var directory = Path.Combine(Path.GetTempPath(), "optimizer-journal-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "journal.json");

        try
        {
            var store = new JournalStore(directory);
            var entry = new JournalEntry
            {
                TweakId = "test",
                Adapter = "registry",
                Target = "HKCU\\Test",
                OriginalValue = "1"
            };

            store.Record(entry);
            Assert.True(store.Save());

            File.WriteAllText(path, "{ broken json");

            store.Reload();

            Assert.True(store.LoadFailed);
            Assert.Single(store.Entries);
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

    [Fact]
    public void TryRecord_WhenSaveFails_DoesNotKeepEntry()
    {
        var directory = Path.Combine(Path.GetTempPath(), "optimizer-journal-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(directory, "journal.json"));

        try
        {
            var store = new JournalStore(directory);
            var context = new TweakContext(store);

            var recorded = context.TryRecord(new JournalEntry
            {
                TweakId = "test",
                Adapter = "registry",
                Target = "HKCU\\Test",
                OriginalValue = "1"
            });

            Assert.False(recorded);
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

    [Fact]
    public void ConcurrentRecordAndSave_KeepsAllEntries()
    {
        var directory = Path.Combine(Path.GetTempPath(), "optimizer-journal-" + Guid.NewGuid().ToString("N"));

        try
        {
            var store = new JournalStore(directory);

            Parallel.For(0, 100, i =>
            {
                store.Record(new JournalEntry
                {
                    TweakId = $"test.{i}",
                    Adapter = "registry",
                    Target = $@"HKCU\Test\{i}",
                    OriginalValue = "1"
                });

                if (i % 10 == 0)
                {
                    store.Save();
                }
            });

            Assert.True(store.Save());

            var reloaded = new JournalStore(directory);
            Assert.Equal(100, reloaded.Count);
            Assert.Equal(100, reloaded.Entries.Select(e => e.Key).Distinct().Count());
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

    [Fact]
    public void Shared_ReturnsSameInstance()
    {
        Assert.Same(JournalStore.Shared, JournalStore.Shared);
    }
}
