using Microsoft.Win32;
using Optimizer.Core.Journal;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

public sealed class RegistryTweakTests : IDisposable
{
    private readonly string _keyPath = $@"Software\Optimizer\Tests\{Guid.NewGuid():N}";
    private readonly string _journalDir = Path.Combine(Path.GetTempPath(), "optimizer-tests", Guid.NewGuid().ToString("N"));

    private RegistryTweak CreateTweak(int desired = 0, int? windowsDefault = 1) =>
        new("test.registry", "테스트 항목", "테스트 설명",
            RegistryHive.CurrentUser, _keyPath, "Value",
            RegistryValueKind.DWord, desired, windowsDefault);

    [Fact]
    public async Task Apply_CreatesValue_And_Revert_DeletesIt()
    {
        var tweak = CreateTweak();
        var journal = new JournalStore(_journalDir);
        var context = new TweakContext(journal);

        Assert.Equal(TweakState.NotApplied, await tweak.CheckAsync());

        var applyResult = await tweak.ApplyAsync(context);
        Assert.True(applyResult.IsSuccess);
        Assert.Equal(0, ReadValue());
        Assert.Equal(TweakState.Applied, await tweak.CheckAsync());

        var entry = Assert.Single(journal.Entries);
        Assert.False(entry.ExistedBefore);
        Assert.Equal("test.registry", entry.TweakId);

        var revertResult = await tweak.RevertAsync(context);
        Assert.True(revertResult.IsSuccess);
        Assert.Null(ReadValue());
        using (var baseKey = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64))
        {
            // 적용하면서 만든 빈 키도 남기지 않는다.
            using var key = baseKey.OpenSubKey(_keyPath);
            Assert.Null(key);
        }

        Assert.Empty(journal.Entries);
        Assert.Equal(TweakState.NotApplied, await tweak.CheckAsync());
    }

    [Fact]
    public async Task Apply_PreservesOriginalValue_EvenWhenAppliedTwice()
    {
        WriteValue(1);

        var tweak = CreateTweak();
        var journal = new JournalStore(_journalDir);
        var context = new TweakContext(journal);

        await tweak.ApplyAsync(context);
        WriteValue(0);
        await tweak.ApplyAsync(context);
        await tweak.ApplyAsync(context);

        var entry = Assert.Single(journal.Entries);
        Assert.True(entry.ExistedBefore);
        Assert.Equal("1", entry.OriginalValue);

        await tweak.RevertAsync(context);
        Assert.Equal(1, ReadValue());
    }

    [Fact]
    public async Task Journal_SurvivesReload_And_Restores()
    {
        var tweak = CreateTweak();
        var first = new JournalStore(_journalDir);
        await tweak.ApplyAsync(new TweakContext(first));

        var reloaded = new JournalStore(_journalDir);
        Assert.Single(reloaded.Entries);

        await tweak.RevertAsync(new TweakContext(reloaded));
        Assert.Null(ReadValue());
        Assert.Empty(new JournalStore(_journalDir).Entries);
    }

    [Fact]
    public async Task Preview_ShowsCurrentAndTarget()
    {
        WriteValue(1);
        var tweak = CreateTweak();

        var changes = await tweak.PreviewAsync();

        var change = Assert.Single(changes);
        Assert.Equal("1", change.CurrentText);
        Assert.Equal("0", change.NewText);
    }

    [Fact]
    public async Task Revert_WithoutJournal_UsesWindowsDefault()
    {
        WriteValue(0);
        var tweak = CreateTweak(windowsDefault: 1);
        var journal = new JournalStore(_journalDir);

        await tweak.RevertAsync(new TweakContext(journal));

        Assert.Equal(1, ReadValue());
    }

    [Fact]
    public void Decode_EmptyMultiString_ReturnsEmptyArray()
    {
        var value = RegistryValueCodec.Decode("REG_MULTI_SZ", string.Empty);

        var array = Assert.IsType<string[]>(value);
        Assert.Empty(array);
    }

    [Fact]
    public async Task FromJournalEntry_RestoresOriginalValue()
    {
        WriteValue(5);

        var journal = new JournalStore(_journalDir);
        var entry = new JournalEntry
        {
            TweakId = "test.registry",
            Adapter = "registry",
            Target = $@"HKCU\{_keyPath}\Value",
            ExistedBefore = true,
            ValueType = "REG_DWORD",
            OriginalValue = "5"
        };
        journal.Record(entry);

        WriteValue(0);
        Assert.Equal(0, ReadValue());

        var tweak = RegistryTweak.FromJournalEntry(entry);
        Assert.NotNull(tweak);

        var result = await tweak!.RevertAsync(new TweakContext(journal));

        Assert.True(result.IsSuccess);
        Assert.Equal(5, ReadValue());
        Assert.Empty(journal.Entries);
    }

    private object? ReadValue()
    {
        using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        using var key = baseKey.OpenSubKey(_keyPath);
        return key?.GetValue("Value");
    }

    private void WriteValue(int value)
    {
        using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        using var key = baseKey.CreateSubKey(_keyPath, writable: true);
        key.SetValue("Value", value, RegistryValueKind.DWord);
    }

    public void Dispose()
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
            baseKey.DeleteSubKeyTree(_keyPath, throwOnMissingSubKey: false);
        }
        catch
        {
            // 무시
        }

        try
        {
            if (Directory.Exists(_journalDir))
            {
                Directory.Delete(_journalDir, recursive: true);
            }
        }
        catch
        {
            // 무시
        }
    }
}
