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
/// 삭제는 하지 않으며, 재분석 지점과 접근할 수 없는 폴더는 건너뛴다.
/// </summary>
public sealed class FolderSizeScanner
{
    public Task<FolderSizeScanResult> ScanAsync(
        string root,
        int maxResults = 200,
        IProgress<FolderSizeScanProgress>? progress = null,
        CancellationToken ct = default) =>
        Task.Run(() => Scan(root, maxResults, progress, ct), ct);

    private static FolderSizeScanResult Scan(
        string root,
        int maxResults,
        IProgress<FolderSizeScanProgress>? progress,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
        {
            throw new DirectoryNotFoundException($"폴더를 찾을 수 없습니다: {root}");
        }

        maxResults = Math.Clamp(maxResults, 1, 1000);
        var stopwatch = Stopwatch.StartNew();
        var state = new ScanState(progress, ct);
        var folders = new List<FolderSizeEntry>();
        long rootFileBytes = 0;
        long rootFileCount = 0;

        state.DirectoriesScanned++;

        // 루트 바로 아래 파일은 폴더 목록에 포함되지 않으므로 따로 합산한다.
        try
        {
            foreach (var file in Directory.EnumerateFiles(root))
            {
                ct.ThrowIfCancellationRequested();
                state.FilesScanned++;

                try
                {
                    var length = new FileInfo(file).Length;
                    rootFileBytes += length;
                    rootFileCount++;
                    state.BytesScanned += length;
                }
                catch
                {
                    state.Errors++;
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            state.Errors++;
        }

        try
        {
            foreach (var directory in Directory.EnumerateDirectories(root))
            {
                ct.ThrowIfCancellationRequested();

                if (IsReparsePoint(directory, state))
                {
                    state.SkippedDirectories++;
                    continue;
                }

                var (bytes, files, directories) = Measure(directory, state);
                folders.Add(new FolderSizeEntry(directory, bytes, files, directories));
                state.Report(directory);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            state.Errors++;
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
        string root,
        ScanState state)
    {
        long bytes = 0;
        long files = 0;
        long directories = 0;
        var stack = new Stack<string>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            state.Ct.ThrowIfCancellationRequested();
            var directory = stack.Pop();
            directories++;
            state.DirectoriesScanned++;

            try
            {
                foreach (var file in Directory.EnumerateFiles(directory))
                {
                    state.Ct.ThrowIfCancellationRequested();
                    state.FilesScanned++;

                    try
                    {
                        var length = new FileInfo(file).Length;
                        bytes += length;
                        files++;
                        state.BytesScanned += length;
                    }
                    catch
                    {
                        state.Errors++;
                    }
                }

                foreach (var child in Directory.EnumerateDirectories(directory))
                {
                    state.Ct.ThrowIfCancellationRequested();

                    if (IsReparsePoint(child, state))
                    {
                        state.SkippedDirectories++;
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
                state.Errors++;
            }

            state.Report(directory);
        }

        return (bytes, files, directories);
    }

    private static bool IsReparsePoint(string path, ScanState state)
    {
        try
        {
            return File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);
        }
        catch
        {
            state.Errors++;
            return true;
        }
    }

    private sealed class ScanState
    {
        private readonly IProgress<FolderSizeScanProgress>? _progress;
        private readonly Stopwatch _reportClock = Stopwatch.StartNew();

        public ScanState(IProgress<FolderSizeScanProgress>? progress, CancellationToken ct)
        {
            _progress = progress;
            Ct = ct;
        }

        public CancellationToken Ct { get; }
        public long FilesScanned;
        public long BytesScanned;
        public long DirectoriesScanned;
        public long SkippedDirectories;
        public long Errors;

        public void Report(string currentDirectory, bool force = false)
        {
            if (!force && _reportClock.ElapsedMilliseconds < 250)
            {
                return;
            }

            _progress?.Report(new FolderSizeScanProgress(
                FilesScanned,
                BytesScanned,
                currentDirectory));
            _reportClock.Restart();
        }
    }
}
