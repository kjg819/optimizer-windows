using Optimizer.Core.Cleanup;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

public sealed class CleanupTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "optimizer-cleanup-tests", Guid.NewGuid().ToString("N"));

    public CleanupTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "nested"));
        File.WriteAllText(Path.Combine(_root, "a.tmp"), new string('x', 1024));
        File.WriteAllText(Path.Combine(_root, "b.tmp"), new string('y', 2048));
        File.WriteAllText(Path.Combine(_root, "nested", "c.tmp"), new string('z', 4096));
        File.WriteAllText(Path.Combine(_root, "keep.txt"), "keep");
    }

    [Fact]
    public void Catalog_Has37Targets_WithUniqueIds()
    {
        var targets = DefaultTargets();

        Assert.Equal(37, targets.Count);
        Assert.Equal(targets.Count, targets.Select(t => t.Id).Distinct().Count());
        Assert.All(targets, t => Assert.False(string.IsNullOrWhiteSpace(t.Name)));
        Assert.Contains(targets, t => t.Kind == CleanupKind.RecycleBin);
    }

    [Fact]
    public void Catalog_Categories_AreAssignedToAllTargets()
    {
        var targets = DefaultTargets();

        Assert.Equal(CleanupCategory.Temp, targets.Single(t => t.Id == "temp.user").Category);
        Assert.Equal(CleanupCategory.Temp, targets.Single(t => t.Id == "dump.livekernel").Category);
        Assert.Equal(CleanupCategory.Cache, targets.Single(t => t.Id == "chrome.cache").Category);
        Assert.Equal(CleanupCategory.Cache, targets.Single(t => t.Id == "cache.roblox.assets").Category);
        Assert.Equal(CleanupCategory.RecycleBin, targets.Single(t => t.Id == "recycle.bin").Category);

        Assert.All(targets, t => Assert.True(Enum.IsDefined(t.Category)));

        // 새 정리 대상을 추가하면서 분류를 빠뜨리면 여기서 실패한다.
        Assert.All(targets, t => Assert.True(CleanupCategories.IsKnown(t.Id), $"분류 미지정: {t.Id}"));
    }

    [Fact]
    public void Catalog_NewTargets_HaveExpectedDefaults()
    {
        var targets = DefaultTargets().ToDictionary(t => t.Id);

        Assert.True(targets["dump.livekernel"].DefaultEnabled);
        Assert.True(targets["dump.livekernel"].RequiresAdmin);

        Assert.True(targets["cache.webview2"].DefaultEnabled);
        Assert.False(targets["cache.webview2"].RequiresAdmin);

        Assert.False(targets["cache.npm"].DefaultEnabled);
        Assert.False(targets["cache.pip"].DefaultEnabled);

        Assert.False(targets["cache.nvidia"].DefaultEnabled);
        Assert.True(targets["cache.nvidia"].RequiresAdmin);

        Assert.True(targets["cache.roblox"].DefaultEnabled);
        Assert.False(targets["cache.roblox"].RequiresAdmin);

        Assert.False(targets["cache.roblox.assets"].DefaultEnabled);
        Assert.False(targets["cache.roblox.assets"].RequiresAdmin);

        Assert.True(targets["cache.vscode"].DefaultEnabled);
        Assert.False(targets["cache.vscode"].RequiresAdmin);

        Assert.True(targets["cache.office.diag"].DefaultEnabled);
        Assert.True(targets["cache.java"].DefaultEnabled);
        Assert.True(targets["cache.vlc"].DefaultEnabled);

        Assert.True(targets["cache.teamviewer.logs"].DefaultEnabled);
        Assert.False(targets["cache.teamviewer.logs"].RequiresAdmin);
    }

    /// <summary>사용자 정의 파일(%LOCALAPPDATA%)과 무관하게 exe에 포함된 기본 정의로 카탈로그를 만든다.</summary>
    private static IReadOnlyList<CleanupTarget> DefaultTargets()
    {
        var missing = Path.Combine(Path.GetTempPath(), "optimizer-definitions-" + Guid.NewGuid().ToString("N") + ".json");
        return CleanupCatalog.CreateAll(CleanupDefinitions.Load(missing).Targets);
    }

    [Fact]
    public async Task Scan_CountsOnlyMatchingFiles()
    {
        var engine = new CleanupEngine();
        var result = await engine.ScanAsync(CreateTarget());

        Assert.Equal(3, result.FileCount);
        Assert.Equal(1024 + 2048 + 4096, result.TotalBytes);
        Assert.Equal(TestId, result.TargetId);
    }

    [Fact]
    public async Task Execute_DeletesMatchingFiles_AndKeepsOthers()
    {
        var engine = new CleanupEngine();
        var result = await engine.ExecuteAsync(CreateTarget());

        Assert.True(result.IsSuccess);
        Assert.Equal(3, result.DeletedFiles);
        Assert.Equal(7168, result.FreedBytes);
        Assert.Empty(result.FailedFiles);
        Assert.False(result.FailureDetailsTruncated);
        Assert.False(File.Exists(Path.Combine(_root, "a.tmp")));
        Assert.False(File.Exists(Path.Combine(_root, "nested", "c.tmp")));
        Assert.True(File.Exists(Path.Combine(_root, "keep.txt")));
    }

    [Fact]
    public async Task Execute_DeletesReadOnlyFile_AfterClearingAttribute()
    {
        var target = CreateTarget();
        var readOnly = Path.Combine(_root, "a.tmp");
        File.SetAttributes(readOnly, File.GetAttributes(readOnly) | FileAttributes.ReadOnly);

        var result = await new CleanupEngine().ExecuteAsync(target);

        Assert.Equal(3, result.DeletedFiles);
        Assert.Equal(7168, result.FreedBytes);
        Assert.False(File.Exists(readOnly));
    }

    [Fact]
    public void ListFiles_ReturnsLargestFirst_AndCountsTotal()
    {
        var result = new CleanupEngine().ListFiles(CreateTarget());

        Assert.Equal(3, result.TotalCount);
        Assert.Equal(7168, result.TotalBytes);
        Assert.Equal(3, result.Files.Count);
        Assert.Equal(4096, result.Files[0].Length);
        Assert.Equal(2048, result.Files[1].Length);
        Assert.Equal(1024, result.Files[2].Length);
    }

    [Fact]
    public void ListFiles_Limit_KeepsTotalCount()
    {
        var result = new CleanupEngine().ListFiles(CreateTarget(), maxFiles: 2);

        Assert.Equal(2, result.Files.Count);
        Assert.Equal(3, result.TotalCount);
        Assert.Equal(7168, result.TotalBytes);
        Assert.Equal(4096, result.Files[0].Length);
    }

    [Fact]
    public void MeasureRecycleBins_ReturnsNonNegativeValues()
    {
        var bins = CleanupEngine.MeasureRecycleBins();

        Assert.All(bins, bin =>
        {
            Assert.True(bin.Bytes >= 0);
            Assert.True(bin.Files >= 0);
        });
    }

    [Fact]
    public void ListFiles_RecycleBin_IsEmpty()
    {
        var target = new CleanupTarget(
            "recycle.bin", "휴지통", "테스트",
            CleanupKind.RecycleBin, RiskLevel.Low,
            requiresAdmin: false, defaultEnabled: true,
            () => Array.Empty<string>());

        var result = new CleanupEngine().ListFiles(target);

        Assert.Empty(result.Files);
        Assert.Equal(0, result.TotalCount);
    }

    [Fact]
    public async Task Execute_WithCanceledToken_Throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new CleanupEngine().ExecuteAsync(CreateTarget(), null, cts.Token));
    }

    [Fact]
    public void Execute_SyncWithCanceledToken_ReturnsCanceledResult()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var result = new CleanupEngine().Execute(CreateTarget(), null, cts.Token);

        Assert.True(result.Canceled);
        Assert.False(result.IsSuccess);
        Assert.Equal(0, result.DeletedFiles);
        Assert.True(File.Exists(Path.Combine(_root, "a.tmp")));
    }

    [Fact]
    public async Task Execute_ReportsSkippedBytes_ForLockedFile()
    {
        var target = CreateTarget();
        var locked = Path.Combine(_root, "a.tmp");

        // 다른 프로그램이 잡고 있는 파일을 흉내 낸다.
        using var holder = new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None);

        var result = await new CleanupEngine().ExecuteAsync(target);

        Assert.Equal(2, result.DeletedFiles);
        Assert.Equal(1024 + 2048 + 4096 - 1024, result.FreedBytes);
        Assert.Equal(1, result.SkippedFiles);
        Assert.Equal(1024, result.SkippedBytes);
        Assert.Equal(1, result.InUseFiles);
        Assert.Equal(0, result.DeniedFiles);
        Assert.True(result.HasSkips);
        Assert.True(File.Exists(locked));

        var failure = Assert.Single(result.FailedFiles);
        Assert.Equal(locked, failure.Path);
        Assert.Equal(CleanupFailureReason.InUse, failure.Reason);
    }

    [Fact]
    public async Task Execute_RetryAfterUnlock_DeletesFile()
    {
        var target = CreateTarget();
        var locked = Path.Combine(_root, "a.tmp");
        var engine = new CleanupEngine();

        using (var holder = new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var first = await engine.ExecuteAsync(target);

            Assert.Equal(1, first.SkippedFiles);
            var failure = Assert.Single(first.FailedFiles);
            Assert.Equal(locked, failure.Path);
            Assert.Equal(CleanupFailureReason.InUse, failure.Reason);
        }

        var second = await new CleanupEngine().ExecuteAsync(target);

        Assert.Equal(1, second.DeletedFiles);
        Assert.Equal(1024, second.FreedBytes);
        Assert.False(File.Exists(locked));
        Assert.Empty(second.FailedFiles);
    }

    [Fact]
    public void PathGuard_ProtectsDownloadsFolder()
    {
        const string shellFolders = @"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders";
        const string downloadsGuid = "{374DE290-123F-4565-9164-39C4925E467B}";

        string? raw = null;
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(shellFolders);
            raw = key?.GetValue(downloadsGuid) as string;
        }
        catch
        {
            // 레지스트리를 읽지 못하면 기본 경로로 확인한다.
        }

        var downloads = string.IsNullOrWhiteSpace(raw)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
            : Environment.ExpandEnvironmentVariables(raw);

        Assert.True(PathGuard.IsProtected(Path.Combine(downloads, "optimizer-guard-test.tmp")),
            $"다운로드 폴더가 보호되지 않는다: {downloads}");
    }

    [Fact]
    public void PathGuard_RejectsPathsOutsideRoot()
    {
        var outside = Path.Combine(Path.GetTempPath(), "outside-" + Guid.NewGuid().ToString("N") + ".tmp");
        File.WriteAllText(outside, "x");

        try
        {
            Assert.False(PathGuard.IsWithin(_root, outside));
            Assert.False(PathGuard.IsSafeToDelete(_root, outside));
            Assert.True(PathGuard.IsSafeToDelete(_root, Path.Combine(_root, "a.tmp")));
        }
        finally
        {
            File.Delete(outside);
        }
    }

    [Fact]
    public void PathGuard_ProtectsUserFolders()
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var sample = Path.Combine(desktop, "some-file.txt");

        Assert.True(PathGuard.IsProtected(sample));
        Assert.False(PathGuard.IsProtected(Path.Combine(_root, "a.tmp")));
    }

    [Fact]
    public void PathGuard_NormalizesSafeRootAndRejectsProtectedRoot()
    {
        Assert.True(PathGuard.TryNormalizeRoot(_root, out var normalized));
        Assert.True(Directory.Exists(normalized));

        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        Assert.False(PathGuard.TryNormalizeRoot(desktop, out _));
    }

    [Fact]
    public void MeasureRecycleBins_IncludesSystemDrive()
    {
        var usage = CleanupEngine.MeasureRecycleBins();

        Assert.NotEmpty(usage);

        var systemRoot = Path.GetPathRoot(Environment.SystemDirectory)!;
        Assert.Contains(usage, u => string.Equals(u.Root, systemRoot, StringComparison.OrdinalIgnoreCase));
        Assert.All(usage, u => Assert.True(u.Bytes >= 0 && u.Files >= 0));
    }

    [Fact]
    public async Task ScanAsync_WithCancelledToken_Throws()
    {
        var engine = new CleanupEngine();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            engine.ScanAsync(CreateTarget(), cts.Token));
    }

    private const string TestId = "test.cleanup";

    private CleanupTarget CreateTarget() => new(
        TestId, "테스트 대상", "테스트용 임시 폴더",
        CleanupKind.DirectoryFiles, RiskLevel.Low,
        requiresAdmin: false, defaultEnabled: true,
        () => new[] { _root },
        pattern: "*.tmp");

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch
        {
            // 무시
        }
    }
}
