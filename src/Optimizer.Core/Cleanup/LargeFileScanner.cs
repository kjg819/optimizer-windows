using System.Collections.Concurrent;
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
        CancellationToken ct = default,
        int maxDegreeOfParallelism = 0) =>
        Task.Run(() => Scan(root, minBytes, maxResults, includeWindows, progress, ct, maxDegreeOfParallelism), ct);

    private static LargeFileScanResult Scan(
        string root,
        long minBytes,
        int maxResults,
        bool includeWindows,
        IProgress<LargeFileScanProgress>? progress,
        CancellationToken ct,
        int maxDegreeOfParallelism)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
        {
            throw new DirectoryNotFoundException($"드라이브를 찾을 수 없습니다: {root}");
        }

        minBytes = Math.Max(0, minBytes);
        maxResults = Math.Clamp(maxResults, 1, 2000);

        var workers = maxDegreeOfParallelism > 0
            ? Math.Clamp(maxDegreeOfParallelism, 1, 16)
            : Math.Clamp(Environment.ProcessorCount, 2, 8);

        var stopwatch = Stopwatch.StartNew();
        var pending = new ConcurrentQueue<string>();
        pending.Enqueue(root);

        var counters = new Counters();
        var active = 0;
        var hardLinks = new ConcurrentDictionary<(uint Volume, ulong Index), byte>();

        var windowsRoot = Environment.GetFolderPath(Environment.SpecialFolder.Windows)
            .TrimEnd(Path.DirectorySeparatorChar);

        // 워커마다 상위 N개만 유지하고 마지막에 합친다. (전역 잠금 없이 동작)
        var localHeaps = new PriorityQueue<LargeFileEntry, long>[workers];
        var reporter = new ProgressReporter(progress, () => (counters.Files, counters.Directories));

        try
        {
            Parallel.For(0, workers,
                new ParallelOptions { MaxDegreeOfParallelism = workers, CancellationToken = ct },
                worker =>
            {
            var heap = localHeaps[worker] = new PriorityQueue<LargeFileEntry, long>();
            var spin = new SpinWait();

            while (true)
            {
                ct.ThrowIfCancellationRequested();

                if (pending.TryDequeue(out var directory))
                {
                    Interlocked.Increment(ref active);

                    try
                    {
                        ScanDirectory(
                            directory, minBytes, maxResults, includeWindows, windowsRoot,
                            pending, heap, counters, hardLinks, ct);

                        reporter.Report(directory);
                    }
                    finally
                    {
                        Interlocked.Decrement(ref active);
                    }

                    spin.Reset();
                    continue;
                }

                // 남은 작업이 없고 다른 워커도 쉬고 있으면 종료.
                if (Volatile.Read(ref active) == 0 && pending.IsEmpty)
                {
                    break;
                }

                spin.SpinOnce();
            }
            });
        }
        catch (AggregateException ex) when (ex.Flatten().InnerExceptions.All(inner => inner is OperationCanceledException))
        {
            throw new OperationCanceledException(ex.Message, ex, ct);
        }

        var merged = new PriorityQueue<LargeFileEntry, long>();
        foreach (var heap in localHeaps)
        {
            while (heap.TryDequeue(out var entry, out var priority))
            {
                merged.Enqueue(entry, priority);
            }
        }

        var result = new List<LargeFileEntry>(Math.Min(maxResults, merged.Count));
        while (merged.Count > 0)
        {
            result.Add(merged.Dequeue());
        }

        result = result
            .OrderByDescending(file => file.Length)
            .ThenBy(file => file.Path, StringComparer.OrdinalIgnoreCase)
            .Take(maxResults)
            .ToList();

        stopwatch.Stop();
        reporter.Report(root, force: true);

        return new LargeFileScanResult(
            result,
            counters.Files,
            counters.Directories,
            counters.SkippedDirectories,
            counters.Errors,
            counters.Qualifying > maxResults,
            stopwatch.Elapsed);
    }

    private static void ScanDirectory(
        string directory,
        long minBytes,
        int maxResults,
        bool includeWindows,
        string windowsRoot,
        ConcurrentQueue<string> pending,
        PriorityQueue<LargeFileEntry, long> heap,
        Counters counters,
        ConcurrentDictionary<(uint Volume, ulong Index), byte> hardLinks,
        CancellationToken ct)
    {
        counters.AddDirectory();

        if (ShouldSkipDirectory(directory, includeWindows, windowsRoot))
        {
            counters.AddSkippedDirectory();
            return;
        }

        var info = new DirectoryInfo(directory);

        // FileSystemInfo로 받으면 크기·속성이 열거 결과에 이미 들어 있어 파일마다 syscall이 없다.
        try
        {
            foreach (var file in info.EnumerateFiles("*", Enumeration))
            {
                ct.ThrowIfCancellationRequested();
                counters.AddFile();

                if (SkippedFileNames.Contains(file.Name))
                {
                    continue;
                }

                try
                {
                    if ((file.Attributes & FileAttributes.Offline) != 0)
                    {
                        continue;
                    }
                }
                catch
                {
                    counters.AddError();
                    continue;
                }

                long length;
                DateTime modified;

                try
                {
                    length = file.Length;
                    modified = file.LastWriteTime;
                }
                catch
                {
                    counters.AddError();
                    continue;
                }

                if (length < minBytes)
                {
                    continue;
                }

                if (IsDuplicateHardLink(file.FullName, hardLinks))
                {
                    continue;
                }

                var entry = new LargeFileEntry(file.FullName, length, modified);
                heap.Enqueue(entry, entry.Length);
                counters.AddQualifying();

                if (heap.Count > maxResults)
                {
                    heap.Dequeue();
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            counters.AddError();
        }

        try
        {
            foreach (var child in info.EnumerateDirectories("*", Enumeration))
            {
                ct.ThrowIfCancellationRequested();

                try
                {
                    if ((child.Attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        counters.AddSkippedDirectory();
                        continue;
                    }
                }
                catch
                {
                    counters.AddError();
                    continue;
                }

                pending.Enqueue(child.FullName);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // 접근할 수 없는 폴더는 건너뛰고 계속한다.
            counters.AddError();
        }
    }

    private static readonly EnumerationOptions Enumeration = new()
    {
        IgnoreInaccessible = true,
        RecurseSubdirectories = false,
        ReturnSpecialDirectories = false,
        AttributesToSkip = FileAttributes.ReparsePoint
    };

    /// <summary>링크 수가 2 이상인 파일만 파일 ID로 중복 집계를 막는다.</summary>
    private static bool IsDuplicateHardLink(
        string path,
        ConcurrentDictionary<(uint Volume, ulong Index), byte> seen)
    {
        var info = FileIdentity.TryGetWithLinks(path);
        if (info is not { Links: > 1 } value)
        {
            return false;
        }

        return !seen.TryAdd((value.Volume, value.Index), 0);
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

    /// <summary>여러 워커가 공유하는 카운터.</summary>
    private sealed class Counters
    {
        private long _files;
        private long _directories;
        private long _skippedDirectories;
        private long _errors;
        private long _qualifying;

        public long Files => Interlocked.Read(ref _files);
        public long Directories => Interlocked.Read(ref _directories);
        public long SkippedDirectories => Interlocked.Read(ref _skippedDirectories);
        public long Errors => Interlocked.Read(ref _errors);
        public long Qualifying => Interlocked.Read(ref _qualifying);

        public void AddFile() => Interlocked.Increment(ref _files);
        public void AddDirectory() => Interlocked.Increment(ref _directories);
        public void AddSkippedDirectory() => Interlocked.Increment(ref _skippedDirectories);
        public void AddError() => Interlocked.Increment(ref _errors);
        public void AddQualifying() => Interlocked.Increment(ref _qualifying);
    }

    /// <summary>진행률을 250ms 간격으로만 보고한다. (워커 여러 개가 공유)</summary>
    private sealed class ProgressReporter
    {        private readonly IProgress<LargeFileScanProgress>? _progress;
        private readonly Func<(long Files, long Directories)> _counters;
        private long _lastReport;

        public ProgressReporter(IProgress<LargeFileScanProgress>? progress, Func<(long, long)> counters)
        {
            _progress = progress;
            _counters = counters;
        }

        public void Report(string currentDirectory, bool force = false)
        {
            if (_progress is null)
            {
                return;
            }

            var now = Stopwatch.GetTimestamp();
            if (!force)
            {
                var last = Interlocked.Read(ref _lastReport);
                if (now - last < Stopwatch.Frequency / 4)
                {
                    return;
                }

                if (Interlocked.CompareExchange(ref _lastReport, now, last) != last)
                {
                    return;
                }
            }

            var (files, directories) = _counters();
            _progress.Report(new LargeFileScanProgress(files, directories, currentDirectory));
        }
    }
}
