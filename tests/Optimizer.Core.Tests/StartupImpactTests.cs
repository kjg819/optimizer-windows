using Optimizer.Core.Startup;

namespace Optimizer.Core.Tests;

/// <summary>시작프로그램 영향도 판정(추정 경로) 검증.</summary>
public sealed class StartupImpactTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "optimizer-impact", Guid.NewGuid().ToString("N"));

    public StartupImpactTests()
    {
        Directory.CreateDirectory(_dir);
    }

    private string CreateFile(string name, long bytes)
    {
        var path = Path.Combine(_dir, name);
        using var stream = File.Create(path);
        stream.SetLength(bytes);
        return path;
    }

    private static StartupEntry Entry(string name, string command) =>
        new($"id.{name}", name, command, StartupLocation.RunCurrentUser, name, true, false);

    private async Task<StartupImpactResult> AnalyzeAsync(StartupEntry entry, string? target)
    {
        var analyzer = new StartupImpactAnalyzer();
        var result = await analyzer.AnalyzeAsync(new[] { entry }, _ => target);
        return result[entry.Id];
    }

    [Fact]
    public async Task MissingExecutable_IsUnknown()
    {
        var entry = Entry("없는앱", @"C:\does\not\exist.exe");
        var impact = await AnalyzeAsync(entry, null);

        Assert.Equal(StartupImpact.Unknown, impact.Impact);
        Assert.False(impact.Measured);
    }

    [Fact]
    public async Task SmallExecutable_IsLow()
    {
        var path = CreateFile("tiny.exe", 512 * 1024);
        var impact = await AnalyzeAsync(Entry("Tiny", path), path);

        Assert.Equal(StartupImpact.Low, impact.Impact);
        Assert.False(impact.Measured);
        Assert.False(string.IsNullOrWhiteSpace(impact.Reason));
    }

    [Fact]
    public async Task LauncherKeyword_IsMedium_EvenWhenSmall()
    {
        var path = CreateFile("DiscordUpdate.exe", 256 * 1024);
        var impact = await AnalyzeAsync(Entry("Discord", path), path);

        Assert.Equal(StartupImpact.Medium, impact.Impact);
        Assert.Contains("추정", impact.Reason);
    }

    [Fact]
    public async Task LargeExecutable_IsHigh()
    {
        var path = CreateFile("huge.exe", 130L * 1024 * 1024);
        var impact = await AnalyzeAsync(Entry("Huge", path), path);

        Assert.Equal(StartupImpact.High, impact.Impact);
        Assert.Contains("130", impact.Reason);
    }

    [Fact]
    public async Task MidSizeExecutable_IsMedium()
    {
        var path = CreateFile("mid.exe", 60L * 1024 * 1024);
        var impact = await AnalyzeAsync(Entry("Mid", path), path);

        Assert.Equal(StartupImpact.Medium, impact.Impact);
    }

    [Fact]
    public async Task SmallTrayHelper_StaysLow()
    {
        var path = CreateFile("SecurityHealthSystray.exe", 1024 * 1024);
        var impact = await AnalyzeAsync(Entry("SecurityHealth", path), path);

        Assert.Equal(StartupImpact.Low, impact.Impact);
    }

    [Fact]
    public async Task LargeUpdater_IsMedium()
    {
        var path = CreateFile("BigUpdater.exe", 20L * 1024 * 1024);
        var impact = await AnalyzeAsync(Entry("BigUpdater", path), path);

        Assert.Equal(StartupImpact.Medium, impact.Impact);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_dir))
            {
                Directory.Delete(_dir, recursive: true);
            }
        }
        catch
        {
            // 무시
        }
    }
}
