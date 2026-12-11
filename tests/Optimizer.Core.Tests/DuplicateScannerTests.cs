using Optimizer.Core.Cleanup;

namespace Optimizer.Core.Tests;

public sealed class DuplicateScannerTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(), "optimizer-dupes", Guid.NewGuid().ToString("N"));

    public DuplicateScannerTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "sub"));

        // 같은 내용, 다른 이름 → 중복
        File.WriteAllBytes(Path.Combine(_root, "a1.bin"), new byte[4096]);
        File.WriteAllBytes(Path.Combine(_root, "sub", "a2.bin"), new byte[4096]);

        // 같은 크기, 다른 내용 → 중복 아님
        var b = new byte[4096];
        b[0] = 1;
        File.WriteAllBytes(Path.Combine(_root, "b.bin"), b);

        // 고유 파일
        File.WriteAllBytes(Path.Combine(_root, "unique.bin"), new byte[5000]);

        // 최소 크기 미만
        File.WriteAllBytes(Path.Combine(_root, "tiny.bin"), new byte[10]);
    }

    [Fact]
    public async Task Scan_FindsContentDuplicatesOnly()
    {
        var result = await new DuplicateScanner().ScanAsync(_root, minBytes: 1024);

        Assert.Single(result.Groups);
        var group = result.Groups[0];
        Assert.Equal(4096, group.FileSize);
        Assert.Equal(2, group.Paths.Count);
        Assert.Equal(4096, group.WastedBytes);
        Assert.Contains(group.Paths, path => path.EndsWith("a1.bin", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(group.Paths, path => path.EndsWith("a2.bin", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(4096, result.WastedBytes);
        Assert.False(result.Truncated);
    }

    [Fact]
    public async Task Scan_RespectsMinimumSize()
    {
        var result = await new DuplicateScanner().ScanAsync(_root, minBytes: 8192);

        Assert.Empty(result.Groups);
        Assert.Equal(0, result.WastedBytes);
    }

    [Fact]
    public async Task Scan_WithMissingRoot_Throws()
    {
        await Assert.ThrowsAsync<DirectoryNotFoundException>(() =>
            new DuplicateScanner().ScanAsync(Path.Combine(_root, "missing"), 1024));
    }

    [Fact]
    public async Task Scan_WithCanceledToken_Throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new DuplicateScanner().ScanAsync(_root, 1024, ct: cts.Token));
    }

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
