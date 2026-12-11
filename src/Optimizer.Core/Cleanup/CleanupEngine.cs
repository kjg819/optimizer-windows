using System.Diagnostics;
using System.Runtime.InteropServices;
using Optimizer.Core.Infrastructure;

namespace Optimizer.Core.Cleanup;

public sealed record CleanupScanResult(
    string TargetId,
    long TotalBytes,
    int FileCount,
    int ErrorCount,
    bool Scanned = true);

/// <summary>정리하지 못한 파일의 이유.</summary>
public enum CleanupFailureReason
{
    /// <summary>다른 프로그램이 파일을 잡고 있음.</summary>
    InUse,

    /// <summary>권한이 없어 접근할 수 없음.</summary>
    AccessDenied,

    /// <summary>Windows 보호 영역이라 안전을 위해 건너뜀.</summary>
    Protected,

    /// <summary>그 밖의 이유.</summary>
    Other
}

/// <summary>정리하지 못한 파일 하나와 그 이유.</summary>
public sealed record CleanupFailure(string Path, CleanupFailureReason Reason);

public sealed record CleanupExecuteResult(
    string TargetId,
    long FreedBytes,
    int DeletedFiles,
    int SkippedFiles,
    IReadOnlyList<string> Errors,
    long SkippedBytes = 0,
    int InUseFiles = 0,
    int DeniedFiles = 0,
    IReadOnlyList<CleanupFailure>? FailureDetails = null,
    bool FailureDetailsTruncated = false,
    bool Canceled = false)
{
    public bool IsSuccess => !Canceled && Errors.Count == 0;

    /// <summary>지우지 못한 파일이 있는지.</summary>
    public bool HasSkips => SkippedFiles > 0;

    /// <summary>파일별 실패 상세 (엔진이 수집한 범위).</summary>
    public IReadOnlyList<CleanupFailure> FailedFiles => FailureDetails ?? Array.Empty<CleanupFailure>();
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

    private static bool IsTooRecent(string file, TimeSpan minimumAge)
    {
        if (minimumAge <= TimeSpan.Zero)
        {
            return false;
        }

        try
        {
            return DateTime.UtcNow - File.GetLastWriteTimeUtc(file) < minimumAge;
        }
        catch
        {
            // 나이를 확인할 수 없으면 건드리지 않는다.
            return true;
        }
    }

    /// <summary>루트 바로 아래의 제외 폴더(%TEMP%\.net 등)에 있는 파일인지 확인한다.</summary>
    private static bool IsExcluded(string root, string file, CleanupTarget target)
    {
        foreach (var name in target.ExcludedDirectoryNames)
        {
            var prefix = Path.Combine(root, name) + Path.DirectorySeparatorChar;
            if (file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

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

            if (!PathGuard.TryNormalizeRoot(root, out var safeRoot))
            {
                Log.Warn($"안전하지 않은 정리 루트를 건너뜁니다({target.Id}): {root}");
                errors++;
                continue;
            }

            try
            {
                foreach (var file in Directory.EnumerateFiles(safeRoot, target.Pattern, Options(target.Recursive)))
                {
                    ct.ThrowIfCancellationRequested();

                    try
                    {
                        if (IsExcluded(safeRoot, file, target) ||
                            IsTooRecent(file, target.MinimumAge))
                        {
                            continue;
                        }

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

            if (!PathGuard.TryNormalizeRoot(root, out var safeRoot))
            {
                Log.Warn($"안전하지 않은 정리 루트를 건너뜁니다({target.Id}): {root}");
                errorCount++;
                continue;
            }

            try
            {
                var options = Options(target.Recursive);
                foreach (var file in Directory.EnumerateFiles(safeRoot, target.Pattern, options))
                {
                    ct.ThrowIfCancellationRequested();

                    try
                    {
                        if (IsExcluded(safeRoot, file, target) ||
                            IsTooRecent(file, target.MinimumAge))
                        {
                            continue;
                        }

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
        var failureDetails = new List<CleanupFailure>();
        var failureDetailsTruncated = false;
        var canceled = false;

        const int failureDetailLimit = 300;

        void AddFailure(string path, CleanupFailureReason reason)
        {
            if (failureDetails.Count < failureDetailLimit)
            {
                failureDetails.Add(new CleanupFailure(path, reason));
            }
            else
            {
                failureDetailsTruncated = true;
            }
        }

        try
        {
            foreach (var root in target.ExistingPaths)
            {
                ct.ThrowIfCancellationRequested();

                if (!PathGuard.TryNormalizeRoot(root, out var safeRoot))
                {
                    Log.Warn($"안전하지 않은 정리 루트를 건너뜁니다({target.Id}): {root}");
                    errors.Add($"{root}: 보호된 경로이거나 정션·심볼릭 링크입니다.");
                    AddFailure(root, CleanupFailureReason.Protected);
                    continue;
                }

                IReadOnlyList<string> files;
                try
                {
                    files = Directory.EnumerateFiles(safeRoot, target.Pattern, Options(target.Recursive)).ToList();
                }
                catch (Exception ex)
                {
                    Log.Warn($"삭제 대상 열거 실패({target.Id}): {ex.Message}");
                    errors.Add($"{root}: {ex.Message}");
                    AddFailure(root, CleanupFailureReason.Other);
                    continue;
                }

                foreach (var file in files)
                {
                    ct.ThrowIfCancellationRequested();

                    if (IsExcluded(safeRoot, file, target) ||
                        IsTooRecent(file, target.MinimumAge))
                    {
                        continue;
                    }

                    long length = 0;
                    try
                    {
                        length = new FileInfo(file).Length;
                    }
                    catch
                    {
                        // 길이를 못 읽어도 삭제는 시도한다.
                    }

                    if (!PathGuard.IsSafeToDelete(safeRoot, file))
                    {
                        skippedFiles++;
                        skippedBytes += length;
                        AddFailure(file, CleanupFailureReason.Protected);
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
                            AddFailure(file, CleanupFailureReason.AccessDenied);
                        }
                        else if (ex is IOException)
                        {
                            // 다른 프로그램이 잡고 있는 파일이 대부분이다.
                            inUseFiles++;
                            AddFailure(file, CleanupFailureReason.InUse);
                        }
                        else
                        {
                            AddFailure(file, CleanupFailureReason.Other);
                        }

                        if (errors.Count < 5)
                        {
                            errors.Add($"{Path.GetFileName(file)}: {ex.Message}");
                        }
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            canceled = true;
        }

        Log.Info(
            $"정리 완료({target.Id}): {deletedFiles}개, {freedBytes} bytes, " +
            $"건너뜀 {skippedFiles}개({skippedBytes} bytes, 사용 중 {inUseFiles} · 권한 없음 {deniedFiles})" +
            (canceled ? " · 취소됨" : string.Empty));

        return new CleanupExecuteResult(
            target.Id, freedBytes, deletedFiles, skippedFiles, errors, skippedBytes,
            inUseFiles, deniedFiles, failureDetails, failureDetailsTruncated, canceled);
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

            var root = drive.RootDirectory.FullName;

            // Shell API는 항목 수·용량을 실제 휴지통 기준으로 돌려준다.
            // 디렉터리를 직접 열거하면 $Recycle.Bin 의 숨김/시스템 특성이나
            // 다른 사용자 SID 폴더 때문에 0으로 잘못 집계될 수 있다.
            if (TryQueryRecycleBin(root, out var bytes, out var items))
            {
                result.Add(new DriveRecycleUsage(root, bytes, items));
                continue;
            }

            result.Add(new DriveRecycleUsage(root, 0, 0));
        }

        return result;
    }

    /// <summary>Shell API로 휴지통 항목 수와 용량을 읽는다. 실패하면 false.</summary>
    private static bool TryQueryRecycleBin(string root, out long bytes, out int items)
    {
        bytes = 0;
        items = 0;

        try
        {
            var info = new SHQUERYRBINFO
            {
                cbSize = Marshal.SizeOf<SHQUERYRBINFO>()
            };

            if (SHQueryRecycleBin(root, ref info) != 0)
            {
                return false;
            }

            bytes = info.i64Size;
            items = info.i64NumItems > int.MaxValue ? int.MaxValue : (int)info.i64NumItems;
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn($"휴지통 정보 조회 실패({root}): {ex.Message}");
            return false;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SHQUERYRBINFO
    {
        public int cbSize;
        public long i64Size;
        public long i64NumItems;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBin(string? pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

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

    private static (long Bytes, int Files, int Errors) MeasureRecycleBin(CancellationToken ct)
    {
        try
        {
            var bins = MeasureRecycleBins(ct);
            return (bins.Sum(b => b.Bytes), bins.Sum(b => b.Files), 0);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Log.Warn($"휴지통 사용량 집계 실패: {ex.Message}");
            return (0, 0, 1);
        }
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
