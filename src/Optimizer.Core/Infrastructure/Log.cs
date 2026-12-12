using System.Collections.Concurrent;
using System.Globalization;
using System.Text;

namespace Optimizer.Core.Infrastructure;

/// <summary>날짜별 파일 로거. 실패해도 앱 동작에 영향을 주지 않는다.</summary>
public static class Log
{
    private static readonly object Gate = new();
    private static readonly ConcurrentQueue<string> Pending = new();
    private static readonly Timer FlushTimer = new(Flush, null, 1000, 1000);
    private static DateTime _lastCleanupDate = DateTime.Today;

    static Log()
    {
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Flush(null);
    }

    /// <summary>
    /// 로그 폴더를 임시로 바꾼다. 테스트가 실제 사용자 로그를 오염시키지 않게 할 때 사용.
    /// null이면 실제 앱 로그 폴더를 쓴다.
    /// </summary>
    public static string? DirectoryOverride
    {
        get => _directoryOverride;
        set
        {
            // 폴더를 바꾸기 전에 대기 중인 로그를 기존 폴더로 기록한다.
            Flush();
            _directoryOverride = value;
        }
    }

    private static string? _directoryOverride;

    private static string LogDirectory => _directoryOverride ?? AppPaths.Logs;

    /// <summary>기본 보관 기간(일).</summary>
    public const int DefaultKeepDays = 7;

    /// <summary>로그 폴더의 기본 최대 크기 (5 MB).</summary>
    public const long DefaultMaxBytes = 5L * 1024 * 1024;

    /// <summary>오래된 로그 파일을 지운다. 기본 7일·5 MB.</summary>
    public static void CleanupOldLogs(
        int keepDays = DefaultKeepDays,
        long maxBytes = DefaultMaxBytes) =>
        CleanupDirectory(LogDirectory, keepDays, maxBytes);

    /// <summary>
    /// 지정한 폴더의 로그를 정리한다.
    /// 날짜별 로그는 파일 이름, 자가 점검 로그는 마지막 기록 시각을 기준으로 한다.
    /// </summary>
    public static void CleanupDirectory(
        string directory,
        int keepDays = DefaultKeepDays,
        long maxBytes = DefaultMaxBytes)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            {
                return;
            }

            var cutoff = DateTime.Today.AddDays(-keepDays);
            var files = Directory.EnumerateFiles(directory, "*.log")
                .Select(path => new FileInfo(path))
                .ToList();

            var kept = new List<FileInfo>();

            foreach (var file in files)
            {
                var name = Path.GetFileNameWithoutExtension(file.FullName);

                var isOld = DateTime.TryParseExact(
                    name, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var date)
                    ? date < cutoff
                    : file.LastWriteTime < cutoff;

                if (isOld)
                {
                    TryDelete(file.FullName);
                }
                else
                {
                    kept.Add(file);
                }
            }

            // 보관 기간 안의 로그라도 총 용량이 너무 크면 오래된 것부터 지운다.
            var total = kept.Sum(file => file.Length);
            if (total <= maxBytes)
            {
                return;
            }

            foreach (var file in kept.OrderBy(file => file.LastWriteTime))
            {
                if (total <= maxBytes)
                {
                    break;
                }

                // 오늘 기록 중인 로그는 지우지 않는다.
                if (file.LastWriteTime.Date >= DateTime.Today)
                {
                    continue;
                }

                TryDelete(file.FullName);
                total -= file.Length;
            }
        }
        catch
        {
            // 정리 실패는 무시한다.
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch
        {
            // 사용 중인 로그는 다음 실행에서 다시 시도한다.
        }
    }

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex is null ? message : $"{message}{Environment.NewLine}{ex}");

    private static void Write(string level, string message)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}";
        Pending.Enqueue(line);

        // 로그가 많을 때는 잠시 모았다가 한 번에 기록한다.
        if (Pending.Count >= 64)
        {
            Flush(null);
        }
    }

    /// <summary>대기 중인 로그를 즉시 기록한다.</summary>
    public static void Flush() => Flush(null);

    private static void Flush(object? state)
    {
        if (Pending.IsEmpty)
        {
            return;
        }

        try
        {
            var directory = LogDirectory;
            Directory.CreateDirectory(directory);

            var builder = new StringBuilder();
            while (Pending.TryDequeue(out var line))
            {
                builder.Append(line);
            }

            if (builder.Length == 0)
            {
                return;
            }

            lock (Gate)
            {
                File.AppendAllText(
                    Path.Combine(directory, $"{DateTime.Now:yyyy-MM-dd}.log"),
                    builder.ToString());
            }

            // 장시간 실행해도 로그가 무한히 쌓이지 않게 하루 1회 정리한다.
            if (DateTime.Today != _lastCleanupDate)
            {
                _lastCleanupDate = DateTime.Today;
                CleanupOldLogs();
            }
        }
        catch
        {
            // 로깅 실패는 무시한다.
        }
    }
}
