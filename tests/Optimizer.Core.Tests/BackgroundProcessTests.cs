using Optimizer.Core.Processes;

namespace Optimizer.Core.Tests;

public sealed class BackgroundProcessTests
{
    private const int CurrentSession = 1;
    private const string UserPath = @"C:\Program Files\App\app.exe";

    [Theory]
    [InlineData("lsass")]
    [InlineData("svchost")]
    [InlineData("explorer")]
    [InlineData("vgc")]
    [InlineData("EasyAntiCheat")]
    [InlineData("avastui")]
    [InlineData("v3main")]
    [InlineData("csagent")]
    [InlineData("optimizer")]
    public void ProtectedNames_AreNeverBackgroundCandidates(string name)
    {
        Assert.False(BackgroundProcessService.IsBackgroundApp(
            name, UserPath, CurrentSession, CurrentSession, hasMainWindow: false));
    }

    [Fact]
    public void WindowedApp_IsExcluded()
    {
        Assert.False(BackgroundProcessService.IsBackgroundApp(
            "chrome", @"C:\Program Files\Google\Chrome\chrome.exe",
            CurrentSession, CurrentSession, hasMainWindow: true));
    }

    [Fact]
    public void OtherSession_IsExcluded()
    {
        Assert.False(BackgroundProcessService.IsBackgroundApp(
            "app", UserPath, sessionId: 0, currentSessionId: CurrentSession, hasMainWindow: false));
    }

    [Fact]
    public void SystemPath_IsExcluded()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var path = Path.Combine(windows, "System32", "someapp.exe");

        Assert.False(BackgroundProcessService.IsBackgroundApp(
            "someapp", path, CurrentSession, CurrentSession, hasMainWindow: false));
    }

    [Fact]
    public void MissingPath_IsExcluded()
    {
        Assert.False(BackgroundProcessService.IsBackgroundApp(
            "app", null, CurrentSession, CurrentSession, hasMainWindow: false));
    }

    [Fact]
    public void StoreApp_IsExcluded()
    {
        Assert.False(BackgroundProcessService.IsBackgroundApp(
            "app", @"C:\Program Files\WindowsApps\Vendor.App\app.exe",
            CurrentSession, CurrentSession, hasMainWindow: false));
    }

    [Fact]
    public void UserBackgroundApp_IsIncluded()
    {
        Assert.True(BackgroundProcessService.IsBackgroundApp(
            "discord", @"C:\Users\me\AppData\Local\Discord\app-1.0\Discord.exe",
            CurrentSession, CurrentSession, hasMainWindow: false));
    }

    [Theory]
    [InlineData("Discord.exe", "discord")]
    [InlineData("  app ", "app")]
    [InlineData("APP.EXE", "app")]
    public void NormalizeName_StripsExeAndSpaces(string input, string expected)
    {
        Assert.Equal(expected, BackgroundProcessService.NormalizeName(input));
    }
}
