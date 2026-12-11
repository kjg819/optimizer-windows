using System.Diagnostics;
using System.Globalization;
using System.Text;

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
        CancellationToken ct = default) =>
        Run(fileName, arguments, StandardOutput, timeoutMs, ct, onLine: null);

    /// <summary>콘솔 프로그램의 OEM 코드 페이지로 출력을 읽는다. (powercfg·dism 등)</summary>
    public static ProcessOutput RunOem(
        string fileName,
        string arguments,
        int timeoutMs = 15000,
        CancellationToken ct = default)
    {
        Encoding encoding;
        try
        {
            // .NET 8는 기본적으로 UTF-8만 지원하므로 CP949 같은 코드 페이지를 먼저 등록한다.
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            encoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
        }
        catch
        {
            encoding = Encoding.Default;
        }

        return Run(fileName, arguments, encoding, timeoutMs, ct, onLine: null);
    }

    /// <summary>출력 한 줄씩 콜백으로 받으며 실행한다. (DISM·SFC처럼 오래 걸리는 작업용)</summary>
    public static ProcessOutput RunStreaming(
        string fileName,
        string arguments,
        System.Text.Encoding encoding,
        Action<string>? onLine,
        int timeoutMs,
        CancellationToken ct = default) =>
        Run(fileName, arguments, encoding, timeoutMs, ct, onLine);

    private static System.Text.Encoding StandardOutput => System.Text.Encoding.UTF8;

    private static ProcessOutput Run(
        string fileName,
        string arguments,
        System.Text.Encoding encoding,
        int timeoutMs,
        CancellationToken ct,
        Action<string>? onLine)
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
                StandardOutputEncoding = encoding,
                StandardErrorEncoding = encoding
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
            var text = new StringBuilder();
            var outputTask = PumpAsync(process.StandardOutput, text, onLine);
            var errorTask = PumpAsync(process.StandardError, text, onLine);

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

                WaitQuietly(outputTask, errorTask, 2000);
                return new ProcessOutput(-1, text.ToString().Trim(), true);
            }

            WaitQuietly(outputTask, errorTask, 5000);
            ct.ThrowIfCancellationRequested();
            return new ProcessOutput(process.ExitCode, text.ToString().Trim(), false);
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

    /// <summary>출력을 줄 단위로 읽어 모으고, 필요하면 콜백으로 전달한다.</summary>
    private static async Task PumpAsync(
        StreamReader reader,
        StringBuilder sink,
        Action<string>? onLine)
    {
        try
        {
            while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
            {
                // SFC 진행률은 '\r'만 써서 한 줄에 수백 개가 붙는다. 조각으로 나눈다.
                foreach (var part in line.Split('\r'))
                {
                    var cleaned = Clean(part);
                    if (cleaned.Length == 0)
                    {
                        continue;
                    }

                    onLine?.Invoke(cleaned);

                    // 로그가 무한정 커지지 않도록 1MB까지만 보관한다.
                    if (sink.Length < 1024 * 1024)
                    {
                        sink.AppendLine(cleaned);
                    }
                }
            }
        }
        catch
        {
            // 프로세스 종료로 스트림이 끊기면 무시한다.
        }
    }

    /// <summary>백스페이스·NUL 같은 제어 문자를 지운다.</summary>
    private static string Clean(string text)
    {
        var builder = new StringBuilder(text.Length);

        foreach (var c in text)
        {
            if (c >= 0x20 || c == '\t')
            {
                builder.Append(c);
            }
        }

        return builder.ToString().Trim();
    }

    private static void WaitQuietly(Task first, Task second, int waitMs)
    {
        try
        {
            Task.WaitAll(new[] { first, second }, waitMs);
        }
        catch
        {
            // 무시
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
}
