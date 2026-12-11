using Microsoft.Win32;
using Optimizer.Core.Journal;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>키 생성/삭제 방식(클래식 우클릭 메뉴, 셸 명령 등록) 항목 검증.</summary>
public sealed class RegistryKeyTweakTests : IDisposable
{
    private readonly string _root = $@"Optimizer\Tests\{Guid.NewGuid():N}";
    private readonly string _journalDir = Path.Combine(Path.GetTempPath(), "optimizer-tests", Guid.NewGuid().ToString("N"));

    /// <summary>ShellCommandTweak은 HKCU\Software\Classes 아래에 키를 만든다.</summary>
    private string ShellRoot => $@"Software\Classes\{_root}";

    private RegistryKeyTweak CreateKeyTweak() =>
        new("test.key", "테스트 키", "설명", RegistryHive.CurrentUser, _root, string.Empty);

    private ShellCommandTweak CreateShellTweak() =>
        new("test.shell", "테스트 메뉴", "설명", "OptimizerTestVerb",
            new[]
            {
                new ShellVerbTarget($@"{_root}\Dir\shell", "%1"),
                new ShellVerbTarget($@"{_root}\Background\shell", "%V")
            },
            new[]
            {
                new KeyValuePair<string, string>("MUIVerb", "테스트"),
                new KeyValuePair<string, string>("Icon", "shell32.dll,1")
            },
            "cmd.exe /c echo {0}");

    [Fact]
    public async Task KeyTweak_ApplyCreatesKey_AndRevertDeletesIt()
    {
        var tweak = CreateKeyTweak();
        var context = new TweakContext(new JournalStore(_journalDir));

        Assert.Equal(TweakState.NotApplied, await tweak.CheckAsync());

        Assert.True((await tweak.ApplyAsync(context)).IsSuccess);
        Assert.Equal(TweakState.Applied, await tweak.CheckAsync());

        var entry = Assert.Single(context.Journal.Entries);
        Assert.False(entry.ExistedBefore);
        Assert.Equal("registry-key", entry.Adapter);

        Assert.True((await tweak.RevertAsync(context)).IsSuccess);
        Assert.Null(OpenSubKey(_root));
        Assert.Empty(context.Journal.Entries);
        Assert.Equal(TweakState.NotApplied, await tweak.CheckAsync());
    }

    [Fact]
    public async Task KeyTweak_Revert_KeepsKeyThatExistedBefore()
    {
        using (var key = CreateBaseKey().CreateSubKey(_root, writable: true))
        {
            key!.SetValue("Marker", 1, RegistryValueKind.DWord);
        }

        var tweak = CreateKeyTweak();
        var context = new TweakContext(new JournalStore(_journalDir));

        await tweak.ApplyAsync(context);
        var result = await tweak.RevertAsync(context);

        Assert.Equal(TweakOutcome.Success, result.Outcome);
        using var restored = OpenSubKey(_root);
        Assert.NotNull(restored);
        Assert.Null(restored!.GetValue(string.Empty));
        Assert.Equal(1, restored.GetValue("Marker"));
    }

    [Fact]
    public async Task ShellTweak_RegistersBothLocations_AndRevertRemovesThem()
    {
        var tweak = CreateShellTweak();
        var context = new TweakContext(new JournalStore(_journalDir));

        Assert.Equal(TweakState.NotApplied, await tweak.CheckAsync());

        Assert.True((await tweak.ApplyAsync(context)).IsSuccess);
        Assert.Equal(TweakState.Applied, await tweak.CheckAsync());
        Assert.Equal(2, context.Journal.FindAll("test.shell").Count());

        Assert.Equal("cmd.exe /c echo %1", ReadCommand($@"{ShellRoot}\Dir\shell\OptimizerTestVerb"));
        Assert.Equal("cmd.exe /c echo %V", ReadCommand($@"{ShellRoot}\Background\shell\OptimizerTestVerb"));

        Assert.True((await tweak.RevertAsync(context)).IsSuccess);
        Assert.Equal(TweakState.NotApplied, await tweak.CheckAsync());
        Assert.Empty(context.Journal.Entries);
        Assert.Null(OpenSubKey($@"{ShellRoot}\Dir\shell\OptimizerTestVerb"));
    }

    [Fact]
    public async Task ShellTweak_RestoresPreExistingMenuValues()
    {
        var verbPath = $@"{ShellRoot}\Dir\shell\OptimizerTestVerb";

        using (var baseKey = CreateBaseKey())
        using (var key = baseKey.CreateSubKey(verbPath, writable: true))
        {
            key!.SetValue("MUIVerb", "원래 메뉴", RegistryValueKind.String);
            key.SetValue("Icon", "original.dll,2", RegistryValueKind.String);
            key.SetValue("Extended", string.Empty, RegistryValueKind.String);

            using var command = key.CreateSubKey("command", writable: true);
            command!.SetValue(string.Empty, "original.exe /run", RegistryValueKind.String);
        }

        var tweak = CreateShellTweak();
        var context = new TweakContext(new JournalStore(_journalDir));

        Assert.True((await tweak.ApplyAsync(context)).IsSuccess);
        Assert.Equal("테스트", ReadValue(verbPath, "MUIVerb"));
        Assert.Equal("cmd.exe /c echo %1", ReadCommand(verbPath));

        Assert.True((await tweak.RevertAsync(context)).IsSuccess);

        Assert.Equal("원래 메뉴", ReadValue(verbPath, "MUIVerb"));
        Assert.Equal("original.dll,2", ReadValue(verbPath, "Icon"));
        Assert.Equal(string.Empty, ReadValue(verbPath, "Extended"));
        Assert.Equal("original.exe /run", ReadCommand(verbPath));
        Assert.Empty(context.Journal.Entries);
    }

    [Fact]
    public async Task ShellTweak_RestoresNestedSubKeys()
    {
        var verbPath = $@"{ShellRoot}\Dir\shell\OptimizerTestVerb";

        using (var baseKey = CreateBaseKey())
        using (var key = baseKey.CreateSubKey(verbPath, writable: true))
        using (var nested = key!.CreateSubKey("Nested", writable: true))
        {
            nested!.SetValue("Keep", "yes", RegistryValueKind.String);
        }

        var tweak = CreateShellTweak();
        var context = new TweakContext(new JournalStore(_journalDir));

        Assert.True((await tweak.ApplyAsync(context)).IsSuccess);
        Assert.True((await tweak.RevertAsync(context)).IsSuccess);

        Assert.Equal("yes", ReadValue(verbPath + @"\Nested", "Keep"));
        Assert.Empty(context.Journal.Entries);
    }

    private static string? ReadValue(string path, string name)
    {
        using var key = OpenSubKey(path);
        return key?.GetValue(name) as string;
    }

    private static RegistryKey CreateBaseKey() =>
        RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);

    private static RegistryKey? OpenSubKey(string path)
    {
        using var baseKey = CreateBaseKey();
        return baseKey.OpenSubKey(path);
    }

    private static string? ReadCommand(string path)
    {
        using var key = OpenSubKey(path + @"\command");
        return key?.GetValue(string.Empty) as string;
    }

    public void Dispose()
    {
        foreach (var path in new[] { _root, ShellRoot, @"Optimizer\Tests", @"Software\Classes\Optimizer\Tests" })
        {
            try
            {
                using var baseKey = CreateBaseKey();
                baseKey.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
            }
            catch
            {
                // 무시
            }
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
