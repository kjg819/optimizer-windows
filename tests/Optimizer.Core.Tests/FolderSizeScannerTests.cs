using System.Runtime.InteropServices;
using Optimizer.Core.Cleanup;

namespace Optimizer.Core.Tests;

public sealed class FolderSizeScannerTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(), "optimizer-folder-size-tests", Guid.NewGuid().ToString("N"));

    public FolderSizeScannerTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "alpha", "nested"));
        Directory.CreateDirectory(Path.Combine(_root, "beta"));

        File.WriteAllBytes(Path.Combine(_root, "alpha", "one.bin"), new byte[1000]);
        File.WriteAllBytes(Path.Combine(_root, "alpha", "nested", "two.bin"), new byte[2000]);
        File.WriteAllBytes(Path.Combine(_root, "beta", "three.bin"), new byte[4000]);
        File.WriteAllBytes(Path.Combine(_root, "root.bin"), new byte[500]);
    }

    [Fact]
    public async Task Scan_GroupsImmediateFolders_AndSortsBySize()
    {
        var result = await new FolderSizeScanner().ScanAsync(_root);

        Assert.Equal(_root, result.Root);
        Assert.Equal(2, result.Folders.Count);
        Assert.Equal("beta", Path.GetFileName(result.Folders[0].Path));
        Assert.Equal(4000, result.Folders[0].TotalBytes);
        Assert.Equal(1, result.Folders[0].FileCount);
        Assert.Equal("alpha", Path.GetFileName(result.Folders[1].Path));
        Assert.Equal(3000, result.Folders[1].TotalBytes);
        Assert.Equal(2, result.Folders[1].FileCount);
        Assert.Equal(2, result.Folders[1].DirectoryCount);
        Assert.Equal(500, result.RootFileBytes);
        Assert.Equal(1, result.RootFileCount);
        Assert.Equal(7500, result.TotalBytes);
        Assert.Equal(4, result.FilesScanned);
        Assert.Equal(4, result.DirectoriesScanned);
        Assert.False(result.Truncated);
    }

    [Fact]
    public async Task Scan_Limit_KeepsTotalAndMarksTruncated()
    {
        var result = await new FolderSizeScanner().ScanAsync(_root, maxResults: 1);

        Assert.Single(result.Folders);
        Assert.Equal("beta", Path.GetFileName(result.Folders[0].Path));
        Assert.Equal(7500, result.TotalBytes);
        Assert.True(result.Truncated);
    }

    [Fact]
    public async Task Scan_WithCanceledToken_Throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new FolderSizeScanner().ScanAsync(_root, ct: cts.Token));
    }

    [Fact]
    public async Task Scan_MissingFolder_Throws()
    {
        await Assert.ThrowsAsync<DirectoryNotFoundException>(() =>
            new FolderSizeScanner().ScanAsync(Path.Combine(_root, "missing")));
    }

    [Fact]
    public async Task Scan_CountsHardLinkOnce()
    {
        var existing = Path.Combine(_root, "root.bin");
        var link = Path.Combine(_root, "root-hard.bin");

        if (!CreateHardLink(link, existing, IntPtr.Zero))
        {
            return;
        }

        var result = await new FolderSizeScanner().ScanAsync(_root);

        Assert.Equal(500, result.RootFileBytes);
        Assert.Equal(1, result.RootFileCount);
        Assert.Equal(7500, result.TotalBytes);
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
            // 무시
        }
    }
}
