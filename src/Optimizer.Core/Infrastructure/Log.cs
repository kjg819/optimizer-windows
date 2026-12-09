using System.Globalization;

namespace Optimizer.Core.Infrastructure;

/// <summary>날짜별 파일 로거. 실패해도 앱 동작에 영향을 주지 않는다.</summary>
public static class Log
{
    private static readonly object Gate = new();

    /// <summary>
    /// 로그 폴더를 임시로 바꾼다. 테스트가 실제 사용자 로그를 오염시키지 않게 할 때 사용.
    /// null이면 실제 앱 로그 폴더를 쓴다.
    /// </summary>
    public static string? DirectoryOverride { get; set; }

    private static string LogDirectory => DirectoryOverride ?? AppPaths.Logs;

    /// <summary>지정한 일수보다 오래된 로그 파일을 지운다.</summary>
    public static void CleanupOldLogs(int keepDays = 30)
    {
        try
        {
            var directory = LogDirectory;
            if (!Directory.Exists(directory))
            {
                return;
            }

            var cutoff = DateTime.Today.AddDays(-keepDays);
            foreach (var file in Directory.EnumerateFiles(directory, "*.log"))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                if (DateTime.TryParseExact(name, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var date) && date < cutoff)
                {
                    File.Delete(file);
                }
            }
        }
        catch
        {
            // 정리 실패는 무시한다.
        }
    }

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex is null ? message : $"{message}{Environment.NewLine}{ex}");

    private static void Write(string level, string message)
    {
        try
        {
            var directory = LogDirectory;
            Directory.CreateDirectory(directory);

            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}";
            lock (Gate)
            {
                File.AppendAllText(Path.Combine(directory, $"{DateTime.Now:yyyy-MM-dd}.log"), line);
            }
        }
        catch
        {
            // 로깅 실패는 무시한다.
        }
    }
}
