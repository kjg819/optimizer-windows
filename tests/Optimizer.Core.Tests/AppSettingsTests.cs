using Optimizer.Core.Infrastructure;

namespace Optimizer.Core.Tests;

public sealed class AppSettingsTests
{
    [Fact]
    public void Normalize_ClampsInvalidValues()
    {
        var settings = new AppSettings
        {
            WindowWidth = 100,
            WindowHeight = 100,
            LogRetentionDays = 0,
            LogMaxBytes = 1,
            StartPage = "something",
            StartSize = "something",
            FontScale = "something"
        };

        settings.Normalize();

        Assert.Equal(800, settings.WindowWidth);
        Assert.Equal(400, settings.WindowHeight);
        Assert.Equal(1, settings.LogRetentionDays);
        Assert.Equal(1024 * 1024, settings.LogMaxBytes);
        Assert.Equal("last", settings.StartPage);
        Assert.Equal("last", settings.StartSize);
        Assert.Equal("normal", settings.FontScale);
    }

    [Fact]
    public void Normalize_KeepsValidValues()
    {
        var settings = new AppSettings
        {
            WindowWidth = 1400,
            WindowHeight = 900,
            LogRetentionDays = 30,
            LogMaxBytes = 10L * 1024 * 1024,
            StartPage = "dashboard",
            FontScale = "large"
        };

        settings.Normalize();

        Assert.Equal(1400, settings.WindowWidth);
        Assert.Equal(900, settings.WindowHeight);
        Assert.Equal(30, settings.LogRetentionDays);
        Assert.Equal(10L * 1024 * 1024, settings.LogMaxBytes);
        Assert.Equal("dashboard", settings.StartPage);
        Assert.Equal("last", settings.StartSize);
        Assert.Equal("large", settings.FontScale);
    }

    [Fact]
    public void Defaults_AreSafe()
    {
        var settings = new AppSettings();

        Assert.Equal(7, settings.LogRetentionDays);
        Assert.Equal(5L * 1024 * 1024, settings.LogMaxBytes);
        Assert.Equal("last", settings.StartPage);
        Assert.Equal("last", settings.StartSize);
        Assert.Equal("normal", settings.FontScale);
        Assert.True(settings.CreateRestorePointBeforeApply);
    }
}
