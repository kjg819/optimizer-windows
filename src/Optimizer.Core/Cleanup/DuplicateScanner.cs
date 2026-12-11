using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;

namespace Optimizer.Core.Cleanup;

/// <summary>중복 파일 그룹.</summary>
public sealed record DuplicateGroup(long FileSize, IReadOnlyList<string> Paths)
{
    /// <summary>하나만 남기고 지웠을 때 확보되는 용량.</summary>
    public long WastedBytes => FileSize * Math.Max(0, Paths.Count - 1);
}

public sealed record DuplicateScanProgress(
    long FilesScanned,
    long FilesHashed,
    long BytesHashed,
    string CurrentPath);

public sealed record DuplicateScanResult(
    IReadOnlyList<DuplicateGroup> Groups,
    long FilesConsidered,
    long FilesHashed,
    long WastedBytes,
    long Errors,
    bool Truncated,
    TimeSpan Elapsed);

/// <summary>
/// 같은 크기 파일을 모은 뒤 SHA-256 해시로 내용이 같은 것만 묶는다.
/// 읽기 전용이며 삭제는 하지 않는다.
/// </summary>
public sealed class DuplicateScanner
{
    private const int MaxGroups = 200;

    /// <summary>용량 기준을 넘는 '후보' 파일 상한. 경로를 메모리에 보관하므로 제한한다.</summary>
    private const int MaxCandidates = 200_000;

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

    private static readonly EnumerationOptions Enumeration = new()
    {
        IgnoreInaccessible = true,
        RecurseSubdirectories = false,
        ReturnSpecialDirectories = false,
        AttributesToSkip = FileAttributes.ReparsePoint
    };

    public Task<DuplicateScanResult> ScanAsync(
        string root,
        long minBytes,
        IProgress<DuplicateScanProgress>? progress = null,
        CancellationToken ct = default,
        int maxDegreeOfParallelism = 0) =>
        Task.Run(() => Scan(root, minBytes, progress, ct, maxDegreeOfParallelism), ct);

    private static DuplicateScanResult Scan(
        string root,
        long minBytes,
        IProgress<DuplicateScanProgress>? progress,
        CancellationToken ct,
        int maxDegreeOfParallelism)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
        {
            throw new DirectoryNotFoundException($"폴더를 찾을 수 없습니다: {root}");
        }

        minBytes = Math.Max(1, minBytes);
        var workers = maxDegreeOfParallelism > 0
            ? Math.Clamp(maxDegreeOfParallelism, 1, 16)
            : Math.Clamp(Environment.ProcessorCount, 2, 8);

        var stopwatch = Stopwatch.StartNew();
        var counters = new Counters(progress);
        var windowsRoot = Environment.GetFolderPath(Environment.SpecialFolder.Windows)
            .TrimEnd(Path.DirectorySeparatorChar);

        // 1단계: 크기별로 모은다. 크기가 다르면 내용도 다를 수밖에 없다.
        var bySize = new ConcurrentDictionary<long, ConcurrentBag<string>>();
        var pending = new ConcurrentQueue<string>();
        pending.Enqueue(root);

        try
        {
            Parallel.For(0, workers,
                new ParallelOptions { MaxDegreeOfParallelism = workers, CancellationToken = ct }, _ =>
            {
            var spin = new SpinWait();

            while (true)
            {
                ct.ThrowIfCancellationRequested();

                if (pending.TryDequeue(out var directory))
                {
                    counters.EnterDirectory();

                    try
                    {
                        Enumerate(directory, minBytes, windowsRoot, bySize, pending, counters, ct);
                    }
                    finally
                    {
                        counters.LeaveDirectory();
                    }

                    spin.Reset();
                    continue;
                }

                if (counters.ActiveDirectories == 0 && pending.IsEmpty)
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

        // 2단계: 같은 크기 후보만 해시로 확인한다.
        var candidates = bySize
            .Where(pair => pair.Value.Count >= 2)
            .Select(pair => (Size: pair.Key, Paths: pair.Value.ToArray()))
            .OrderByDescending(pair => pair.Size * (pair.Paths.Length - 1))
            .ToList();

        var groups = new ConcurrentBag<DuplicateGroup>();

        Parallel.ForEach(candidates,
            new ParallelOptions { MaxDegreeOfParallelism = workers, CancellationToken = ct },
            candidate =>
            {
                ct.ThrowIfCancellationRequested();

                var byHash = new Dictionary<string, List<string>>(StringComparer.Ordinal);
                var seenFiles = new HashSet<(uint Volume, ulong Index)>();

                foreach (var path in candidate.Paths)
                {
                    ct.ThrowIfCancellationRequested();

                    // 하드링크는 경로만 다르고 같은 파일이므로 한 번만 센다.
                    var identity = FileIdentity.TryGet(path);
                    if (identity is { } fileId && !seenFiles.Add(fileId))
                    {
                        continue;
                    }

                    var hash = Hash(path, counters, ct);
                    if (hash is null)
                    {
                        counters.AddError();
                        continue;
                    }

                    counters.AddHashed();

                    if (!byHash.TryGetValue(hash, out var list))
                    {
                        byHash[hash] = list = new List<string>();
                    }

                    list.Add(path);
                }

                foreach (var pair in byHash)
                {
                    if (pair.Value.Count >= 2)
                    {
                        groups.Add(new DuplicateGroup(candidate.Size, pair.Value.ToArray()));
                    }
                }
            });

        stopwatch.Stop();
        counters.Report(root, force: true);

        var all = groups
            .OrderByDescending(group => group.WastedBytes)
            .ThenBy(group => group.FileSize)
            .ToList();

        var wasted = all.Sum(group => group.WastedBytes);

        return new DuplicateScanResult(
            all.Take(MaxGroups).ToList(),
            counters.Files,
            counters.Hashed,
            wasted,
            counters.Errors,
            counters.Truncated || all.Count > MaxGroups,
            stopwatch.Elapsed);
    }

    private static void Enumerate(
        string directory,
        long minBytes,
        string windowsRoot,
        ConcurrentDictionary<long, ConcurrentBag<string>> bySize,
        ConcurrentQueue<string> pending,
        Counters counters,
        CancellationToken ct)
    {
        if (ShouldSkip(directory, windowsRoot) || counters.Truncated)
        {
            return;
        }

        var info = new DirectoryInfo(directory);

        try
        {
            foreach (var file in info.EnumerateFiles("*", Enumeration))
            {
                ct.ThrowIfCancellationRequested();

                if (counters.AddFile())
                {
                    return;
                }

                long length;
                try
                {
                    if ((file.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                    {
                        continue;
                    }

                    length = file.Length;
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

                if (counters.AddCandidate())
                {
                    return; // 후보 상한 도달
                }

                var bag = bySize.GetOrAdd(length, _ => new ConcurrentBag<string>());
                bag.Add(file.FullName);
            }

            foreach (var child in info.EnumerateDirectories("*", Enumeration))
            {
                ct.ThrowIfCancellationRequested();

                try
                {
                    if ((child.Attributes & FileAttributes.ReparsePoint) != 0)
                    {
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
            counters.AddError();
        }

        counters.Report(directory);
    }

    private static string? Hash(string path, Counters counters, CancellationToken ct)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete, 1024 * 1024, FileOptions.SequentialScan);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

            // 파일마다 1MB를 새로 할당하면 LOH 압박이 생긴다. 풀에서 빌려 쓰고 돌려준다.
            var buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(1024 * 1024);

            try
            {
                int read;

                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    hash.AppendData(buffer, 0, read);
                    counters.AddBytes(read);
                    counters.Report(path);
                }
            }
            finally
            {
                System.Buffers.ArrayPool<byte>.Shared.Return(buffer);
            }

            return Convert.ToHexString(hash.GetHashAndReset());
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }

    private static bool ShouldSkip(string directory, string windowsRoot)
    {
        var name = Path.GetFileName(directory);
        if (SkippedDirectoryNames.Contains(name))
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(windowsRoot))
        {
            return false;
        }

        // 이름이 아니라 실제 Windows 경로만 제외한다.
        // (D:\Games\Windows 같은 일반 폴더는 검색해야 한다)
        var trimmed = directory.TrimEnd(Path.DirectorySeparatorChar);

        return string.Equals(trimmed, windowsRoot, StringComparison.OrdinalIgnoreCase) ||
               trimmed.StartsWith(windowsRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>여러 스레드가 공유하는 카운터·진행률.</summary>
    private sealed class Counters
    {
        private readonly IProgress<DuplicateScanProgress>? _progress;
        private long _files;
        private long _candidates;
        private long _hashed;
        private long _bytes;
        private long _errors;
        private long _truncated;
        private int _activeDirectories;
        private long _lastReport;

        public Counters(IProgress<DuplicateScanProgress>? progress) => _progress = progress;

        public long Files => Interlocked.Read(ref _files);
        public long Hashed => Interlocked.Read(ref _hashed);
        public long Errors => Interlocked.Read(ref _errors);
        public int ActiveDirectories => Volatile.Read(ref _activeDirectories);
        public bool Truncated => Interlocked.Read(ref _truncated) != 0;

        public void EnterDirectory() => Interlocked.Increment(ref _activeDirectories);
        public void LeaveDirectory() => Interlocked.Decrement(ref _activeDirectories);
        public void AddError() => Interlocked.Increment(ref _errors);
        public void AddHashed() => Interlocked.Increment(ref _hashed);
        public void AddBytes(int count) => Interlocked.Add(ref _bytes, count);

        /// <summary>파일 수를 센다. (진행률용, 상한 없음)</summary>
        public bool AddFile()
        {
            Interlocked.Increment(ref _files);
            return Truncated;
        }

        /// <summary>용량 기준을 넘는 후보를 세고, 상한을 넘었으면 true. 한 번 넘으면 계속 true.</summary>
        public bool AddCandidate()
        {
            if (Truncated)
            {
                return true;
            }

            if (Interlocked.Increment(ref _candidates) <= MaxCandidates)
            {
                return false;
            }

            Interlocked.Exchange(ref _truncated, 1);
            return true;
        }

        public void Report(string currentPath, bool force = false)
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

            _progress.Report(new DuplicateScanProgress(
                Files,
                Hashed,
                Interlocked.Read(ref _bytes),
                currentPath));
        }
    }
}
