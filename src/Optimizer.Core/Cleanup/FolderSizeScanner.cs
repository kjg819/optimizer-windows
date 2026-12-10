using System.Collections.Concurrent;
using System.Diagnostics;

namespace Optimizer.Core.Cleanup;

/// <summary>폴더 하나의 재귀 용량.</summary>
public sealed record FolderSizeEntry(
    string Path,
    long TotalBytes,
    long FileCount,
    long DirectoryCount);

public sealed record FolderSizeScanProgress(
    long FilesScanned,
    long BytesScanned,
    string CurrentDirectory);

public sealed record FolderSizeScanResult(
    string Root,
    IReadOnlyList<FolderSizeEntry> Folders,
    long RootFileBytes,
    long RootFileCount,
    long TotalBytes,
    long FilesScanned,
    long DirectoriesScanned,
    long SkippedDirectories,
    long Errors,
    bool Truncated,
    TimeSpan Elapsed);

/// <summary>
/// 선택한 폴더의 바로 아래 하위 폴더별 재귀 용량을 읽기 전용으로 계산한다.
/// 하위 폴더는 병렬로 스캔하며, 삭제는 하지 않고 재분석 지점·접근 불가 폴더는 건너뛴다.
/// </summary>
public sealed class FolderSizeScanner
{
    private const int DefaultParallelism = 4;

    public Task<FolderSizeScanResult> ScanAsync(
        string root,
        int maxResults = 200,
        IProgress<FolderSizeScanProgress>? progress = null,
        CancellationToken ct = default,
        int maxDegreeOfParallelism = DefaultParallelism) =>
        Task.Run(() => Scan(root, maxResults, progress, ct, maxDegreeOfParallelism), ct);

    private static FolderSizeScanResult Scan(
        string root,
        int maxResults,
        IProgress<FolderSizeScanProgress>? progress,
        CancellationToken ct,
        int maxDegreeOfParallelism)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
        {
            throw new DirectoryNotFoundException($"폴더를 찾을 수 없습니다: {root}");
        }

        maxResults = Math.Clamp(maxResults, 1, 1000);
        maxDegreeOfParallelism = Math.Clamp(
            maxDegreeOfParallelism,
            1,
            Math.Min(8, Math.Max(1, Environment.ProcessorCount)));

        var stopwatch = Stopwatch.StartNew();
        var state = new ScanState(progress, ct);
        var rootInfo = new DirectoryInfo(root);
        var folders = new ConcurrentBag<FolderSizeEntry>();
        long rootFileBytes = 0;
        long rootFileCount = 0;

        state.AddDirectory();

        // 루트 바로 아래 파일은 폴더 목록에 포함되지 않으므로 따로 합산한다.
        try
        {
            foreach (var file in rootInfo.EnumerateFiles())
            {
                ct.ThrowIfCancellationRequested();
                state.AddFile();

                try
                {
                    var length = file.Length;
                    rootFileBytes += length;
                    rootFileCount++;
                    state.AddBytes(length);
                }
                catch
                {
                    state.AddError();
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            state.AddError();
        }

        List<DirectoryInfo> directories;
        try
        {
            directories = rootInfo.EnumerateDirectories().ToList();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            state.AddError();
            directories = new List<DirectoryInfo>();
        }

        try
        {
            Parallel.ForEach(
                directories,
                new ParallelOptions
                {
                    MaxDegreeOfParallelism = maxDegreeOfParallelism,
                    CancellationToken = ct
                },
                directory =>
                {
                    ct.ThrowIfCancellationRequested();

                    try
                    {
                        if ((directory.Attributes & FileAttributes.ReparsePoint) != 0)
                        {
                            state.AddSkippedDirectory();
                            return;
                        }
                    }
                    catch
                    {
                        state.AddError();
                        return;
                    }

                    var (bytes, files, directoriesScanned) = Measure(directory, state);
                    folders.Add(new FolderSizeEntry(
                        directory.FullName,
                        bytes,
                        files,
                        directoriesScanned));
                    state.Report(directory.FullName);
                });
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (AggregateException ex) when (ex.InnerExceptions.Any(
            inner => inner is OperationCanceledException))
        {
            throw new OperationCanceledException(ct);
        }

        stopwatch.Stop();

        var totalBytes = rootFileBytes + folders.Sum(folder => folder.TotalBytes);
        var ordered = folders
            .OrderByDescending(folder => folder.TotalBytes)
            .ThenBy(folder => folder.Path, StringComparer.OrdinalIgnoreCase)
            .Take(maxResults)
            .ToList();

        state.Report(root, force: true);

        return new FolderSizeScanResult(
            root,
            ordered,
            rootFileBytes,
            rootFileCount,
            totalBytes,
            state.FilesScanned,
            state.DirectoriesScanned,
            state.SkippedDirectories,
            state.Errors,
            folders.Count > maxResults,
            stopwatch.Elapsed);
    }

    private static (long Bytes, long Files, long Directories) Measure(
        DirectoryInfo root,
        ScanState state)
    {
        long bytes = 0;
        long files = 0;
        long directories = 0;
        var stack = new Stack<DirectoryInfo>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            state.Ct.ThrowIfCancellationRequested();
            var directory = stack.Pop();
            directories++;
            state.AddDirectory();

            try
            {
                foreach (var file in directory.EnumerateFiles())
                {
                    state.Ct.ThrowIfCancellationRequested();
                    state.AddFile();

                    try
                    {
                        var length = file.Length;
                        bytes += length;
                        files++;
                        state.AddBytes(length);
                    }
                    catch
                    {
                        state.AddError();
                    }
                }

                foreach (var child in directory.EnumerateDirectories())
                {
                    state.Ct.ThrowIfCancellationRequested();

                    try
                    {
                        if ((child.Attributes & FileAttributes.ReparsePoint) != 0)
                        {
                            state.AddSkippedDirectory();
                            continue;
                        }
                    }
                    catch
                    {
                        state.AddError();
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
                state.AddError();
            }

            state.Report(directory.FullName);
        }

        return (bytes, files, directories);
    }

    private sealed class ScanState
    {
        private readonly IProgress<FolderSizeScanProgress>? _progress;
        private readonly long _reportInterval = Stopwatch.Frequency / 4;
        private long _filesScanned;
        private long _bytesScanned;
        private long _directoriesScanned;
        private long _skippedDirectories;
        private long _errors;
        private long _lastReport;

        public ScanState(IProgress<FolderSizeScanProgress>? progress, CancellationToken ct)
        {
            _progress = progress;
            Ct = ct;
        }

        public CancellationToken Ct { get; }
        public long FilesScanned => Interlocked.Read(ref _filesScanned);
        public long BytesScanned => Interlocked.Read(ref _bytesScanned);
        public long DirectoriesScanned => Interlocked.Read(ref _directoriesScanned);
        public long SkippedDirectories => Interlocked.Read(ref _skippedDirectories);
        public long Errors => Interlocked.Read(ref _errors);

        public void AddFile() => Interlocked.Increment(ref _filesScanned);
        public void AddBytes(long bytes) => Interlocked.Add(ref _bytesScanned, bytes);
        public void AddDirectory() => Interlocked.Increment(ref _directoriesScanned);
        public void AddSkippedDirectory() => Interlocked.Increment(ref _skippedDirectories);
        public void AddError() => Interlocked.Increment(ref _errors);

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
                if (now - last < _reportInterval)
                {
                    return;
                }

                if (Interlocked.CompareExchange(ref _lastReport, now, last) != last)
                {
                    return;
                }
            }
            else
            {
                Interlocked.Exchange(ref _lastReport, now);
            }

            _progress.Report(new FolderSizeScanProgress(
                FilesScanned,
                BytesScanned,
                currentDirectory));
        }
    }
}
