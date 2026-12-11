using Optimizer.Core.Processes;

namespace Optimizer.Core.Tests;

public sealed class ProcessSuspenderTests
{
    [Theory]
    [InlineData("lsass")]
    [InlineData("svchost")]
    [InlineData("explorer")]
    [InlineData("vgc")]
    [InlineData("EasyAntiCheat")]
    public void ProtectedProcess_IsRejected(string name)
    {
        Assert.False(ProcessSuspender.CanControl(name, 100));
    }

    [Fact]
    public void SelfProcess_IsRejected()
    {
        Assert.False(ProcessSuspender.CanControl("optimizer", Environment.ProcessId));
    }

    [Theory]
    [InlineData("discord")]
    [InlineData("chrome.exe")]
    [InlineData("steam")]
    public void UserApp_IsAllowed(string name)
    {
        Assert.True(ProcessSuspender.CanControl(name, 100));
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void MissingName_IsRejected(string? name)
    {
        Assert.False(ProcessSuspender.CanControl(name, 100));
    }
}
