using System.Diagnostics;
using Optimizer.Core.Infrastructure;

namespace Optimizer.Core.Cleanup;

public sealed record CleanupScanResult(
    string TargetId,
    long TotalBytes,
    int FileCount,
    int ErrorCount,
    bool Scanned = true);

public sealed record CleanupExecuteResult(
    string TargetId,
    long FreedBytes,
    int DeletedFiles,
    int SkippedFiles,
    IReadOnlyList<string> Errors,
    long SkippedBytes = 0,
    int InUseFiles = 0,
    int DeniedFiles = 0)
{
    public bool IsSuccess => Errors.Count == 0;

    /// <summary>지우지 못한 파일이 있는지.</summary>
    public bool HasSkips => SkippedFiles > 0;
}

/// <summary>드라이브별 휴지통 사용량.</summary>
public sealed record DriveRecycleUsage(string Root, long Bytes, int Files);

/// <summary>정리 대상에 포함된 파일 하나.</summary>
public sealed record CleanupFileEntry(string Path, long Length);

/// <summary>정리 대상 파일 목록 (읽기 전용 미리보기).</summary>
public sealed record CleanupFileList(
    IReadOnlyList<CleanupFileEntry> Files,
    int TotalCount,
    long TotalBytes,
    int ErrorCount,
    bool ScanTruncated);

/// <summary>정리 대상 스캔/삭제. 삭제 전 PathGuard로 경로를 검증한다.</summary>
public sealed class CleanupEngine
{
    private static EnumerationOptions Options(bool recursive) => new()
    {
        RecurseSubdirectories = recursive,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
        ReturnSpecialDirectories = false
    };

    public Task<CleanupScanResult> ScanAsync(CleanupTarget target, CancellationToken ct = default) =>
        Task.Run(() => Scan(target, ct), ct);

    public Task<CleanupExecuteResult> ExecuteAsync(
        CleanupTarget target,
        IProgress<(long Bytes, int Files)>? progress = null,
        CancellationToken ct = default) =>
        Task.Run(() => Execute(target, progress, ct), ct);

    /// <summary>
    /// 정리 대상에 포함된 파일 경로를 읽기 전용으로 나열한다.
    /// 큰 대상(수만 개)에서 UI가 멈추지 않도록 최대 maxFiles개만 크기순으로 반환한다.
    /// </summary>
    public Task<CleanupFileList> ListFilesAsync(
        CleanupTarget target,
        int maxFiles = 1000,
        CancellationToken ct = default) =>
        Task.Run(() => ListFiles(target, maxFiles, ct), ct);

    public CleanupFileList ListFiles(
        CleanupTarget target,
        int maxFiles = 1000,
        CancellationToken ct = default)
    {
        if (target.Kind == CleanupKind.RecycleBin)
        {
            return new CleanupFileList(Array.Empty<CleanupFileEntry>(), 0, 0, 0, false);
        }

        const int scanLimit = 100_000;

        var entries = new List<CleanupFileEntry>();
        long totalBytes = 0;
        var errors = 0;
        var truncated = false;

        foreach (var root in target.ExistingPaths)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                foreach (var file in Directory.EnumerateFiles(root, target.Pattern, Options(target.Recursive)))
                {
                    ct.ThrowIfCancellationRequested();

                    try
                    {
                        var length = new FileInfo(file).Length;
                        entries.Add(new CleanupFileEntry(file, length));
                        totalBytes += length;
                    }
                    catch
                    {
                        errors++;
                    }

                    if (entries.Count >= scanLimit)
                    {
                        truncated = true;
                        break;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Log.Warn($"파일 목록 조회 실패({target.Id}): {ex.Message}");
                errors++;
            }

            if (truncated)
            {
                break;
            }
        }

        var files = entries
            .OrderByDescending(e => e.Length)
            .ThenBy(e => e.Path, StringComparer.OrdinalIgnoreCase)
            .Take(Math.Max(0, maxFiles))
            .ToList();

        return new CleanupFileList(files, entries.Count, totalBytes, errors, truncated);
    }

    public CleanupScanResult Scan(CleanupTarget target, CancellationToken ct = default)
    {
        if (target.Kind == CleanupKind.RecycleBin)
        {
            var (bytes, files, errors) = MeasureRecycleBin(ct);
            return new CleanupScanResult(target.Id, bytes, files, errors);
        }

        long totalBytes = 0;
        var fileCount = 0;
        var errorCount = 0;

        foreach (var root in target.ExistingPaths)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                var options = Options(target.Recursive);
                foreach (var file in Directory.EnumerateFiles(root, target.Pattern, options))
                {
                    ct.ThrowIfCancellationRequested();

                    try
                    {
                        var info = new FileInfo(file);
                        totalBytes += info.Length;
                        fileCount++;
                    }
                    catch
                    {
                        errorCount++;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Log.Warn($"스캔 실패({target.Id}): {ex.Message}");
                errorCount++;
            }
        }

        return new CleanupScanResult(target.Id, totalBytes, fileCount, errorCount);
    }

    public CleanupExecuteResult Execute(
        CleanupTarget target,
        IProgress<(long Bytes, int Files)>? progress = null,
        CancellationToken ct = default)
    {
        if (target.Kind == CleanupKind.RecycleBin)
        {
            return EmptyRecycleBin(progress, ct);
        }

        long freedBytes = 0;
        long skippedBytes = 0;
        var deletedFiles = 0;
        var skippedFiles = 0;
        var inUseFiles = 0;
        var deniedFiles = 0;
        var errors = new List<string>();

        foreach (var root in target.ExistingPaths)
        {
            ct.ThrowIfCancellationRequested();

            IReadOnlyList<string> files;
            try
            {
                files = Directory.EnumerateFiles(root, target.Pattern, Options(target.Recursive)).ToList();
            }
            catch (Exception ex)
            {
                Log.Warn($"삭제 대상 열거 실패({target.Id}): {ex.Message}");
                errors.Add($"{root}: {ex.Message}");
                continue;
            }

            foreach (var file in files)
            {
                ct.ThrowIfCancellationRequested();

                long length = 0;
                try
                {
                    length = new FileInfo(file).Length;
                }
                catch
                {
                    // 길이를 못 읽어도 삭제는 시도한다.
                }

                if (!PathGuard.IsSafeToDelete(root, file))
                {
                    skippedFiles++;
                    skippedBytes += length;
                    continue;
                }

                try
                {
                    File.Delete(file);
                    deletedFiles++;
                    freedBytes += length;
                    progress?.Report((freedBytes, deletedFiles));
                }
                catch (Exception ex)
                {
                    // 읽기 전용 속성 때문에 막힌 경우 한 번만 속성을 지우고 재시도한다.
                    if (ex is UnauthorizedAccessException && TryClearReadOnly(file))
                    {
                        try
                        {
                            File.Delete(file);
                            deletedFiles++;
                            freedBytes += length;
                            progress?.Report((freedBytes, deletedFiles));
                            continue;
                        }
                        catch (Exception retryEx)
                        {
                            ex = retryEx;
                        }
                    }

                    skippedFiles++;
                    skippedBytes += length;

                    if (ex is UnauthorizedAccessException)
                    {
                        deniedFiles++;
                    }
                    else if (ex is IOException)
                    {
                        // 다른 프로그램이 잡고 있는 파일이 대부분이다.
                        inUseFiles++;
                    }

                    if (errors.Count < 5)
                    {
                        errors.Add($"{Path.GetFileName(file)}: {ex.Message}");
                    }
                }
            }
        }

        Log.Info(
            $"정리 완료({target.Id}): {deletedFiles}개, {freedBytes} bytes, " +
            $"건너뜀 {skippedFiles}개({skippedBytes} bytes, 사용 중 {inUseFiles} · 권한 없음 {deniedFiles})");

        return new CleanupExecuteResult(
            target.Id, freedBytes, deletedFiles, skippedFiles, errors, skippedBytes, inUseFiles, deniedFiles);
    }

    /// <summary>모든 고정/이동식 드라이브의 휴지통 사용량을 드라이브별로 조회한다.</summary>
    public static IReadOnlyList<DriveRecycleUsage> MeasureRecycleBins(CancellationToken ct = default)
    {
        var result = new List<DriveRecycleUsage>();

        foreach (var drive in DriveInfo.GetDrives())
        {
            ct.ThrowIfCancellationRequested();

            if (!drive.IsReady || drive.DriveType is not (DriveType.Fixed or DriveType.Removable))
            {
                continue;
            }

            var root = Path.Combine(drive.RootDirectory.FullName, "$Recycle.Bin");

            try
            {
                if (!Directory.Exists(root))
                {
                    result.Add(new DriveRecycleUsage(drive.RootDirectory.FullName, 0, 0));
                    continue;
                }

                long bytes = 0;
                var files = 0;

                foreach (var file in Directory.EnumerateFiles(root, "*", Options(true)))
                {
                    ct.ThrowIfCancellationRequested();

                    try
                    {
                        bytes += new FileInfo(file).Length;
                        files++;
                    }
                    catch
                    {
                        // 접근할 수 없는 파일은 건너뛴다.
                    }
                }

                result.Add(new DriveRecycleUsage(drive.RootDirectory.FullName, bytes, files));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Log.Warn($"휴지통 사용량 조회 실패({drive.Name}): {ex.Message}");
            }
        }

        return result;
    }

    /// <summary>읽기 전용 속성만 지운다. 속성이 없거나 실패하면 false.</summary>
    private static bool TryClearReadOnly(string path)
    {
        try
        {
            var attributes = File.GetAttributes(path);
            if (!attributes.HasFlag(FileAttributes.ReadOnly))
            {
                return false;
            }

            File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static (long Bytes, int Files, int Errors) MeasureRecycleBin(CancellationToken ct)    {
        long bytes = 0;
        var files = 0;
        var errors = 0;

        foreach (var drive in DriveInfo.GetDrives())
        {
            ct.ThrowIfCancellationRequested();

            if (!drive.IsReady || drive.DriveType is not (DriveType.Fixed or DriveType.Removable))
            {
                continue;
            }

            var root = Path.Combine(drive.RootDirectory.FullName, "$Recycle.Bin");

            try
            {
                if (!Directory.Exists(root))
                {
                    continue;
                }

                foreach (var file in Directory.EnumerateFiles(root, "*", Options(true)))
                {
                    try
                    {
                        bytes += new FileInfo(file).Length;
                        files++;
                    }
                    catch
                    {
                        errors++;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // 휴지통 접근은 권한에 따라 실패할 수 있다.
                errors++;
            }
        }

        return (bytes, files, errors);
    }

    private static CleanupExecuteResult EmptyRecycleBin(
        IProgress<(long Bytes, int Files)>? progress,
        CancellationToken ct)
    {
        var before = MeasureRecycleBin(ct);
        progress?.Report((0, 0));

        var stopwatch = Stopwatch.StartNew();
        var process = ProcessRunner.RunPowerShell(
            "Clear-RecycleBin -Force -ErrorAction SilentlyContinue",
            60_000,
            ct);
        stopwatch.Stop();

        var after = MeasureRecycleBin(ct);
        var freed = Math.Max(0, before.Bytes - after.Bytes);
        var deleted = Math.Max(0, before.Files - after.Files);

        Log.Info($"휴지통 비우기: {freed} bytes 해제, {deleted}개 삭제, exit={process.ExitCode}");

        var errors = new List<string>();
        if (!process.IsSuccess && after.Files > 0)
        {
            errors.Add(process.Output.Length > 0 ? process.Output : "일부 파일을 비우지 못했습니다.");
        }

        progress?.Report((freed, deleted));
        return new CleanupExecuteResult("recycle.bin", freed, deleted, after.Files, errors);
    }
}
