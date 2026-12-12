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
/// 디렉터리 작업을 여러 스레드가 나눠 처리하며, 삭제는 하지 않고 재분석 지점·접근 불가 폴더는 건너뛴다.
/// </summary>
public sealed class FolderSizeScanner
{
    /// <summary>기본 병렬도. 코어 수를 활용하되 디스크 경합을 고려해 8로 제한한다.</summary>
    private static readonly int DefaultParallelism = Math.Clamp(Environment.ProcessorCount, 2, 8);

    private const int FileFlushThreshold = 2048;
    private const int DirectoryFlushThreshold = 256;

    private static readonly EnumerationOptions Enumeration = new()
    {
        IgnoreInaccessible = true,
        RecurseSubdirectories = false,
        ReturnSpecialDirectories = false,
        AttributesToSkip = FileAttributes.ReparsePoint
    };

    public Task<FolderSizeScanResult> ScanAsync(
        string root,
        int maxResults = 200,
        IProgress<FolderSizeScanProgress>? progress = null,
        CancellationToken ct = default,
        int maxDegreeOfParallelism = 0) =>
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
        maxDegreeOfParallelism = maxDegreeOfParallelism > 0
            ? Math.Clamp(maxDegreeOfParallelism, 1, Math.Min(8, Math.Max(1, Environment.ProcessorCount)))
            : DefaultParallelism;

        var stopwatch = Stopwatch.StartNew();
        var state = new ScanState(progress, ct);
        var hardLinks = new ConcurrentDictionary<(uint Volume, ulong Index), byte>();
        var rootInfo = new DirectoryInfo(root);
        long rootFileBytes = 0;
        long rootFileCount = 0;

        state.AddDirectory();

        // 루트 바로 아래 파일은 폴더 목록에 포함되지 않으므로 따로 합산한다.
        try
        {
            foreach (var file in rootInfo.EnumerateFiles("*", Enumeration))
            {
                ct.ThrowIfCancellationRequested();
                state.AddFile();

                try
                {
                    if ((file.Attributes & FileAttributes.Offline) != 0)
                    {
                        continue;
                    }

                    var length = file.Length;

                    if (IsDuplicateHardLink(file.FullName, hardLinks))
                    {
                        continue;
                    }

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

        // 최상위 하위 폴더마다 '버킷'을 만들고, 그 아래 디렉터리 작업은
        // 여러 스레드가 큐에서 꺼내 나눠 처리한다. (한쪽에 몰리는 편중 완화)
        var buckets = new List<DirectoryInfo>();
        var queue = new ConcurrentQueue<WorkItem>();
        var totals = new List<BucketTotals>();

        try
        {
            foreach (var directory in rootInfo.EnumerateDirectories("*", Enumeration))
            {
                ct.ThrowIfCancellationRequested();

                try
                {
                    if ((directory.Attributes & FileAttributes.ReparsePoint) != 0)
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

                var index = buckets.Count;
                buckets.Add(directory);
                totals.Add(new BucketTotals());
                queue.Enqueue(new WorkItem(directory.FullName, index));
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

        if (!queue.IsEmpty)
        {
            var active = 0;

            try
            {
                Parallel.For(0, maxDegreeOfParallelism,
                    new ParallelOptions { MaxDegreeOfParallelism = maxDegreeOfParallelism, CancellationToken = ct },
                    _ =>
                {
                    var spin = new SpinWait();

                    while (true)
                    {
                        ct.ThrowIfCancellationRequested();

                        if (queue.TryDequeue(out var item))
                        {
                            Interlocked.Increment(ref active);

                            try
                            {
                                ScanSubtree(item, totals[item.Bucket], queue, state, hardLinks);
                            }
                            finally
                            {
                                Interlocked.Decrement(ref active);
                            }

                            spin.Reset();
                            continue;
                        }

                        if (Volatile.Read(ref active) == 0 && queue.IsEmpty)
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
        }

        stopwatch.Stop();

        var folders = buckets
            .Select((directory, index) => new FolderSizeEntry(
                directory.FullName,
                totals[index].Bytes,
                totals[index].Files,
                totals[index].Directories))
            .ToList();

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

    /// <summary>한 버킷에 속한 하위 트리를 순회하며 용량을 누적한다.</summary>
    private static void ScanSubtree(
        WorkItem start,
        BucketTotals totals,
        ConcurrentQueue<WorkItem> queue,
        ScanState state,
        ConcurrentDictionary<(uint Volume, ulong Index), byte> hardLinks)
    {
        var stack = new Stack<string>();
        stack.Push(start.Path);

        long pendingFiles = 0;
        long pendingBytes = 0;
        long pendingDirectories = 0;

        try
        {
            while (stack.Count > 0)
            {
                state.Ct.ThrowIfCancellationRequested();
                var path = stack.Pop();
                pendingDirectories++;

                DirectoryInfo directory;
                try
                {
                    directory = new DirectoryInfo(path);
                }
                catch
                {
                    state.AddError();
                    continue;
                }

                try
                {
                    foreach (var file in directory.EnumerateFiles("*", Enumeration))
                    {
                        state.Ct.ThrowIfCancellationRequested();

                        long length;
                        try
                        {
                            if ((file.Attributes & FileAttributes.Offline) != 0)
                            {
                                continue;
                            }

                            length = file.Length;
                        }
                        catch
                        {
                            state.AddError();
                            continue;
                        }

                        if (IsDuplicateHardLink(file.FullName, hardLinks))
                        {
                            continue;
                        }

                        pendingFiles++;
                        pendingBytes += length;

                        if (pendingFiles >= FileFlushThreshold)
                        {
                            totals.AddFiles(pendingFiles, pendingBytes);
                            state.AddFiles(pendingFiles, pendingBytes);
                            pendingFiles = 0;
                            pendingBytes = 0;
                        }
                    }

                    foreach (var child in directory.EnumerateDirectories("*", Enumeration))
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

                        queue.Enqueue(new WorkItem(child.FullName, start.Bucket));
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

                if (pendingDirectories >= DirectoryFlushThreshold)
                {
                    totals.AddDirectories(pendingDirectories);
                    state.AddDirectories(pendingDirectories);
                    pendingDirectories = 0;
                }

                state.Report(path);
            }
        }
        finally
        {
            totals.AddFiles(pendingFiles, pendingBytes);
            state.AddFiles(pendingFiles, pendingBytes);
            totals.AddDirectories(pendingDirectories);
            state.AddDirectories(pendingDirectories);
        }
    }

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

    private readonly record struct WorkItem(string Path, int Bucket);
    /// <summary>버킷(최상위 하위 폴더) 하나의 누적 값. 여러 스레드가 더한다.</summary>
    private sealed class BucketTotals
    {
        private long _bytes;
        private long _files;
        private long _directories;

        public long Bytes => Interlocked.Read(ref _bytes);
        public long Files => Interlocked.Read(ref _files);
        public long Directories => Interlocked.Read(ref _directories);

        public void AddFiles(long files, long bytes)
        {
            if (files > 0) Interlocked.Add(ref _files, files);
            if (bytes > 0) Interlocked.Add(ref _bytes, bytes);
        }

        public void AddDirectories(long directories)
        {
            if (directories > 0) Interlocked.Add(ref _directories, directories);
        }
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

        public void AddFiles(long files, long bytes)
        {
            if (files > 0) Interlocked.Add(ref _filesScanned, files);
            if (bytes > 0) Interlocked.Add(ref _bytesScanned, bytes);
        }

        public void AddDirectory() => Interlocked.Increment(ref _directoriesScanned);

        public void AddDirectories(long directories)
        {
            if (directories > 0) Interlocked.Add(ref _directoriesScanned, directories);
        }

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
