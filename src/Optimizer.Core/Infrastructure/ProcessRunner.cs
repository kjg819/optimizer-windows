using System.Diagnostics;

namespace Optimizer.Core.Infrastructure;

public readonly record struct ProcessOutput(int ExitCode, string Output, bool TimedOut)
{
    public bool IsSuccess => ExitCode == 0 && !TimedOut;
}

public static class ProcessRunner
{
    /// <summary>Windows PowerShell 출력을 UTF-8로 고정하는 접두사.</summary>
    /// <remarks>
    /// PowerShell 5.1은 리다이렉트된 stdout을 콘솔 코드 페이지(한국어는 CP949)로 쓴다.
    /// 우리는 UTF-8로 읽으므로, 스크립트가 직접 UTF-8로 쓰도록 지정해야 한글이 깨지지 않는다.
    /// </remarks>
    private const string Utf8Prefix = "[Console]::OutputEncoding=[System.Text.Encoding]::UTF8; ";

    public static ProcessOutput Run(
        string fileName,
        string arguments,
        int timeoutMs = 15000,
        CancellationToken ct = default)
    {
        try
        {
            ct.ThrowIfCancellationRequested();

            var startInfo = new ProcessStartInfo(fileName, arguments)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
                StandardErrorEncoding = System.Text.Encoding.UTF8
            };

            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return new ProcessOutput(-1, "프로세스를 시작할 수 없습니다.", false);
            }

            using var registration = ct.Register(() =>
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch
                {
                    // 이미 종료됐거나 접근할 수 없는 경우 무시한다.
                }
            });

            // 두 스트림을 동시에 읽어야 한쪽 파이프가 가득 차서 교착되지 않는다.
            var outputTask = process.StandardOutput.ReadToEndAsync();
            var errorTask = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit(timeoutMs))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch
                {
                    // 무시
                }

                // 자식 프로세스가 파이프 핸들을 물고 있으면 읽기가 끝나지 않을 수 있어
                // 일정 시간만 기다리고 부분 출력으로 반환한다.
                var partial = Collect(outputTask, errorTask, 2000);
                return new ProcessOutput(-1, partial, true);
            }

            var text = Collect(outputTask, errorTask, 5000);
            ct.ThrowIfCancellationRequested();
            return new ProcessOutput(process.ExitCode, text.Trim(), false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Log.Error($"{fileName} 실행 실패", ex);
            return new ProcessOutput(-1, ex.Message, false);
        }
    }

    /// <summary>
    /// PowerShell 스크립트를 실행한다. 출력은 항상 UTF-8로 디코딩되므로 한글이 깨지지 않는다.
    /// </summary>
    public static ProcessOutput RunPowerShell(
        string script,
        int timeoutMs = 15000,
        CancellationToken ct = default)
    {
        var escaped = script.Replace("\"", "\\\"");
        var arguments =
            "-NoProfile -NonInteractive -WindowStyle Hidden -Command \"" +
            Utf8Prefix + escaped + "\"";

        return Run("powershell.exe", arguments, timeoutMs, ct);
    }

    private static string Collect(Task<string> output, Task<string> error, int waitMs)
    {
        try
        {
            Task.WaitAll(new Task[] { output, error }, waitMs);
        }
        catch
        {
            // 읽기 실패·시간 초과는 빈 문자열로 처리한다.
        }

        var stdout = SafeResult(output);
        var stderr = SafeResult(error);
        return string.IsNullOrWhiteSpace(stderr)
            ? stdout
            : $"{stdout}{Environment.NewLine}{stderr}";
    }

    private static string SafeResult(Task<string> task)
    {
        try
        {
            return task.IsCompletedSuccessfully ? task.Result : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }
}
