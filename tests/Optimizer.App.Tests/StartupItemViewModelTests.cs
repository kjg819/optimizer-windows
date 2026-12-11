using System.IO;
using Optimizer.Core.Startup;
using Optimizer.ViewModels;

namespace Optimizer.App.Tests;

public sealed class StartupItemViewModelTests
{
    [Fact]
    public void TempFolderStartup_IsFlagged()
    {
        var path = Path.Combine(Path.GetTempPath(), "update.exe");
        var entry = new StartupEntry("id", "Update", $"\"{path}\" /silent",
            StartupLocation.RunCurrentUser, "Update", true, false);

        var item = new StartupItemViewModel(entry);

        Assert.True(item.HasSuspicion);
        Assert.Equal("임시 폴더에서 실행", item.SuspicionText);
        Assert.Contains("주의", item.ToolTipText);
    }

    [Fact]
    public void NormalStartup_IsNotFlagged()
    {
        var entry = new StartupEntry("id", "App", @"C:\Program Files\App\app.exe",
            StartupLocation.RunCurrentUser, "App", true, false);

        var item = new StartupItemViewModel(entry);

        Assert.False(item.HasSuspicion);
        Assert.Equal(string.Empty, item.SuspicionText);
    }
}
