using System.Runtime.InteropServices;
using Optimizer.Core.Cleanup;

namespace Optimizer.Core.Tests;

public sealed class LargeFileScannerTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "optimizer-large-files",
        Guid.NewGuid().ToString("N"));

    public LargeFileScannerTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "sub"));
        File.WriteAllBytes(Path.Combine(_root, "a.bin"), new byte[1 * 1024 * 1024]);
        File.WriteAllBytes(Path.Combine(_root, "b.bin"), new byte[2 * 1024 * 1024]);
        File.WriteAllBytes(Path.Combine(_root, "sub", "c.bin"), new byte[3 * 1024 * 1024]);
        File.WriteAllBytes(Path.Combine(_root, "small.txt"), new byte[1024]);
        File.WriteAllBytes(Path.Combine(_root, "pagefile.sys"), new byte[4 * 1024 * 1024]);
    }

    [Fact]
    public async Task Scan_ReturnsLargestFirst_AndFiltersByMinSize()
    {
        var result = await new LargeFileScanner().ScanAsync(_root, 1024 * 1024, 10, includeWindows: true);

        Assert.Equal(3, result.Files.Count);
        Assert.Equal(3 * 1024 * 1024, result.Files[0].Length);
        Assert.Equal(2 * 1024 * 1024, result.Files[1].Length);
        Assert.Equal(1 * 1024 * 1024, result.Files[2].Length);
        Assert.Equal(5, result.FilesScanned);
        Assert.DoesNotContain(result.Files, file => file.Path.EndsWith("pagefile.sys", StringComparison.OrdinalIgnoreCase));
        Assert.False(result.Truncated);
    }

    [Fact]
    public async Task Scan_RespectsMaxResults_AndSetsTruncated()
    {
        var result = await new LargeFileScanner().ScanAsync(_root, 1024 * 1024, 1, includeWindows: true);

        Assert.Single(result.Files);
        Assert.Equal(3 * 1024 * 1024, result.Files[0].Length);
        Assert.True(result.Truncated);
    }

    [Fact]
    public async Task Scan_WithCanceledToken_Throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new LargeFileScanner().ScanAsync(_root, 0, 10, includeWindows: true, ct: cts.Token));
    }

    [Fact]
    public async Task Scan_WithMissingRoot_Throws()
    {
        var missing = Path.Combine(_root, "missing");

        await Assert.ThrowsAsync<DirectoryNotFoundException>(() =>
            new LargeFileScanner().ScanAsync(missing, 0, 10, includeWindows: true));
    }

    [Fact]
    public async Task Scan_ReportsProgress()
    {
        var reports = new List<LargeFileScanProgress>();
        var progress = new Progress<LargeFileScanProgress>(reports.Add);

        await new LargeFileScanner().ScanAsync(_root, 0, 10, includeWindows: true, progress);

        // Progress<T>는 비동기로 전달되므로 최소 한 번은 보고될 때까지 잠시 기다린다.
        for (var i = 0; i < 20 && reports.Count == 0; i++)
        {
            await Task.Delay(25);
        }

        Assert.NotEmpty(reports);
    }

    [Fact]
    public async Task Scan_CountsHardLinkOnce()
    {
        var existing = Path.Combine(_root, "a.bin");
        var link = Path.Combine(_root, "a-hard.bin");

        if (!CreateHardLink(link, existing, IntPtr.Zero))
        {
            return;
        }

        var result = await new LargeFileScanner().ScanAsync(_root, 1024 * 1024, 10, includeWindows: true);

        Assert.Equal(3, result.Files.Count);
        Assert.Equal(6, result.FilesScanned);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLink(
        string fileName,
        string existingFileName,
        IntPtr securityAttributes);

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
            // 테스트 정리 실패는 무시한다.
        }
    }
}
