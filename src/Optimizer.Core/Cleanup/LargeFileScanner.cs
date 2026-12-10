using System.Diagnostics;

namespace Optimizer.Core.Cleanup;

/// <summary>큰 파일 찾기 결과 한 줄.</summary>
public sealed record LargeFileEntry(string Path, long Length, DateTime LastWriteTime);

public sealed record LargeFileScanProgress(long FilesScanned, long DirectoriesScanned, string CurrentDirectory);

public sealed record LargeFileScanResult(
    IReadOnlyList<LargeFileEntry> Files,
    long FilesScanned,
    long DirectoriesScanned,
    long SkippedDirectories,
    long Errors,
    bool Truncated,
    TimeSpan Elapsed);

/// <summary>
/// 드라이브를 읽기 전용으로 훑어 지정 크기 이상 파일 상위 N개를 찾는다.
/// 삭제는 하지 않으며, 시스템 폴더·재분석 지점·페이징 파일은 기본적으로 건너뛴다.
/// </summary>
public sealed class LargeFileScanner
{
    private static readonly HashSet<string> SkippedFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "pagefile.sys",
        "hiberfil.sys",
        "swapfile.sys",
        "DumpStack.log.tmp"
    };

    private static readonly HashSet<string> SkippedDirectoryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "$Recycle.Bin",
        "System Volume Information",
        "WinSxS",
        "$WinREAgent",
        "Config.Msi",
        "$SysReset",
        "Recovery"
    };

    public Task<LargeFileScanResult> ScanAsync(
        string root,
        long minBytes,
        int maxResults,
        bool includeWindows,
        IProgress<LargeFileScanProgress>? progress = null,
        CancellationToken ct = default) =>
        Task.Run(() => Scan(root, minBytes, maxResults, includeWindows, progress, ct), ct);

    private static LargeFileScanResult Scan(
        string root,
        long minBytes,
        int maxResults,
        bool includeWindows,
        IProgress<LargeFileScanProgress>? progress,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
        {
            throw new DirectoryNotFoundException($"드라이브를 찾을 수 없습니다: {root}");
        }

        minBytes = Math.Max(0, minBytes);
        maxResults = Math.Clamp(maxResults, 1, 2000);

        var stopwatch = Stopwatch.StartNew();
        var reportClock = Stopwatch.StartNew();
        var heap = new PriorityQueue<LargeFileEntry, long>();
        var stack = new Stack<string>();
        stack.Push(root);

        long files = 0;
        long directories = 0;
        long skippedDirectories = 0;
        long errors = 0;
        var truncated = false;

        var windowsRoot = Environment.GetFolderPath(Environment.SpecialFolder.Windows)
            .TrimEnd(Path.DirectorySeparatorChar);

        while (stack.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var directory = stack.Pop();
            directories++;

            if (ShouldSkipDirectory(directory, includeWindows, windowsRoot))
            {
                skippedDirectories++;
                continue;
            }

            try
            {
                foreach (var file in Directory.EnumerateFiles(directory))
                {
                    ct.ThrowIfCancellationRequested();
                    files++;

                    var name = Path.GetFileName(file);
                    if (SkippedFileNames.Contains(name))
                    {
                        continue;
                    }

                    try
                    {
                        var info = new FileInfo(file);
                        if (info.Length < minBytes)
                        {
                            continue;
                        }

                        var entry = new LargeFileEntry(
                            info.FullName,
                            info.Length,
                            info.LastWriteTime);

                        heap.Enqueue(entry, entry.Length);
                        if (heap.Count > maxResults)
                        {
                            heap.Dequeue();
                            truncated = true;
                        }
                    }
                    catch
                    {
                        errors++;
                    }
                }

                foreach (var child in Directory.EnumerateDirectories(directory))
                {
                    ct.ThrowIfCancellationRequested();

                    try
                    {
                        if (File.GetAttributes(child).HasFlag(FileAttributes.ReparsePoint))
                        {
                            skippedDirectories++;
                            continue;
                        }
                    }
                    catch
                    {
                        errors++;
                        continue;
                    }

                    stack.Push(child);
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // 접근할 수 없는 폴더는 건너뛰고 계속한다.
                errors++;
            }

            if (reportClock.ElapsedMilliseconds >= 250)
            {
                progress?.Report(new LargeFileScanProgress(files, directories, directory));
                reportClock.Restart();
            }
        }

        var result = heap.UnorderedItems
            .Select(item => item.Element)
            .OrderByDescending(file => file.Length)
            .ThenBy(file => file.Path, StringComparer.OrdinalIgnoreCase)
            .Take(maxResults)
            .ToList();

        stopwatch.Stop();
        progress?.Report(new LargeFileScanProgress(files, directories, root));

        return new LargeFileScanResult(
            result,
            files,
            directories,
            skippedDirectories,
            errors,
            truncated,
            stopwatch.Elapsed);
    }

    private static bool ShouldSkipDirectory(string directory, bool includeWindows, string windowsRoot)
    {
        var name = Path.GetFileName(directory);
        if (SkippedDirectoryNames.Contains(name))
        {
            return true;
        }

        if (includeWindows || string.IsNullOrWhiteSpace(windowsRoot))
        {
            return false;
        }

        return string.Equals(directory.TrimEnd(Path.DirectorySeparatorChar), windowsRoot, StringComparison.OrdinalIgnoreCase) ||
               directory.StartsWith(windowsRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
}
