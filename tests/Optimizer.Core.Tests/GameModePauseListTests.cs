using System.IO;
using Optimizer.Core.GameMode;

namespace Optimizer.Core.Tests;

public sealed class GameModePauseListTests
{
    private static string TempPath() =>
        Path.Combine(Path.GetTempPath(), $"opt-pause-{Guid.NewGuid():N}.json");

    [Fact]
    public void Set_AddsAndDeduplicatesByName()
    {
        var path = TempPath();

        try
        {
            var list = new GameModePauseList(path);
            list.Set("Discord.exe", @"C:\Apps\Discord.exe", true);
            list.Set("discord", @"D:\Other\discord.exe", true);

            Assert.Single(list.Targets);
            Assert.True(list.Contains("DISCORD.EXE"));
            Assert.Equal(@"D:\Other\discord.exe", list.Targets[0].Path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Set_RemoveAndSave_RoundTrips()
    {
        var path = TempPath();

        try
        {
            var list = new GameModePauseList(path);
            list.Set("chrome", @"C:\Chrome\chrome.exe", true);
            list.Set("steam", null, true);
            list.Save();

            var loaded = new GameModePauseList(path);
            Assert.Equal(2, loaded.Targets.Count);
            Assert.True(loaded.Contains("Chrome"));

            loaded.Set("chrome", null, false);
            loaded.Save();

            var after = new GameModePauseList(path);
            Assert.Single(after.Targets);
            Assert.False(after.Contains("chrome"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Set_EnforcesMaximum()
    {
        var path = TempPath();

        try
        {
            var list = new GameModePauseList(path);

            for (var index = 0; index < GameModePauseList.MaxTargets + 10; index++)
            {
                list.Set($"app{index}", null, true);
            }

            Assert.Equal(GameModePauseList.MaxTargets, list.Targets.Count);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void CorruptFile_LoadsEmpty()
    {
        var path = TempPath();

        try
        {
            File.WriteAllText(path, "{ not json");
            Assert.Empty(new GameModePauseList(path).Targets);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void SuspensionStore_RoundTripsAndClears()
    {
        var path = TempPath();

        try
        {
            var store = new GameModeSuspensionStore(path);
            store.Save(new[] { new GameModeSuspendedProcess(100, "discord", @"C:\Discord.exe") });

            var loaded = store.Load();
            Assert.Single(loaded);
            Assert.Equal(100, loaded[0].Id);

            store.Save(Array.Empty<GameModeSuspendedProcess>());
            Assert.Empty(store.Load());
            Assert.False(File.Exists(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
