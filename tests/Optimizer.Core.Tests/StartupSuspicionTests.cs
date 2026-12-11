using Optimizer.Core.Startup;

namespace Optimizer.Core.Tests;

public sealed class StartupSuspicionTests
{
    [Fact]
    public void TempFolder_IsSuspicious()
    {
        var path = Path.Combine(Path.GetTempPath(), "update.exe");
        Assert.Equal("임시 폴더에서 실행", StartupSuspicion.Describe(path));
    }

    [Fact]
    public void QuotedCommand_WithArguments_IsSuspicious()
    {
        var path = Path.Combine(Path.GetTempPath(), "setup.exe");
        var command = $"\"{path}\" /silent";
        Assert.Equal("임시 폴더에서 실행", StartupSuspicion.Describe(command));
    }

    [Fact]
    public void DownloadsFolder_IsSuspicious()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var path = Path.Combine(profile, "Downloads", "tool.exe");
        Assert.Equal("다운로드 폴더에서 실행", StartupSuspicion.Describe(path));
    }

    [Fact]
    public void DriveRoot_IsSuspicious()
    {
        var root = Path.GetPathRoot(Path.GetTempPath()) ?? @"C:\";
        var path = Path.Combine(root, "tool.exe");
        Assert.Equal("드라이브 최상위 폴더에서 실행", StartupSuspicion.Describe(path));
    }

    [Fact]
    public void WindowsTemp_IsSuspicious()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var path = Path.Combine(windows, "Temp", "x.exe");
        Assert.Equal("Windows 임시 폴더에서 실행", StartupSuspicion.Describe(path));
    }

    [Theory]
    [InlineData(@"C:\Program Files\App\app.exe")]
    [InlineData(@"C:\Program Files (x86)\Vendor\bin\agent.exe")]
    public void NormalProgramPath_IsNotSuspicious(string path)
    {
        Assert.Null(StartupSuspicion.Describe(path));
    }

    [Fact]
    public void ResolvedExecutablePath_TakesPriority()
    {
        var path = Path.Combine(Path.GetTempPath(), "real.exe");
        Assert.Equal("임시 폴더에서 실행",
            StartupSuspicion.Describe(@"C:\Program Files\App\app.exe", path));
    }

    [Theory]
    [InlineData("\"C:\\Program Files\\App\\app.exe\" --min", @"C:\Program Files\App\app.exe")]
    [InlineData(@"C:\Tools\app.exe -silent", @"C:\Tools\app.exe")]
    [InlineData(@"C:\Tools\app.exe", @"C:\Tools\app.exe")]
    public void ExtractPath_HandlesQuotesAndArguments(string command, string expected)
    {
        Assert.Equal(expected, StartupSuspicion.ExtractPath(command));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ExtractPath_ReturnsNullForEmpty(string command)
    {
        Assert.Null(StartupSuspicion.ExtractPath(command));
    }
}
