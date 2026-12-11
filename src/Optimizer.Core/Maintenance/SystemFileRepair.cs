using System.Diagnostics;
using System.Globalization;
using System.Text;
using Optimizer.Core.Infrastructure;

namespace Optimizer.Core.Maintenance;

/// <summary>시스템 파일 복구(DISM·SFC) 실행 결과.</summary>
public sealed record SystemRepairResult(
    bool Success,
    string Summary,
    string Output,
    TimeSpan Elapsed);

/// <summary>
/// Windows 구성 요소 저장소 복구(DISM)와 시스템 파일 검사(SFC).
/// 관리자 권한이 필요하고 5~30분 걸리며, 중간에 끊으면 안 된다.
/// </summary>
public static class SystemFileRepair
{
    /// <summary>DISM /RestoreHealth. 최대 40분까지 기다린다.</summary>
    public static Task<SystemRepairResult> RunDismAsync(
        IProgress<string>? progress = null,
        CancellationToken ct = default) =>
        Task.Run(() => Run(
            "dism.exe",
            "/Online /Cleanup-Image /RestoreHealth",
            40 * 60 * 1000,
            ConsoleEncoding(),
            ParseDism,
            progress,
            ct), ct);

    /// <summary>SFC /scannow. 최대 40분까지 기다린다.</summary>
    public static Task<SystemRepairResult> RunSfcAsync(
        IProgress<string>? progress = null,
        CancellationToken ct = default) =>
        Task.Run(() => Run(
            "sfc.exe",
            "/scannow",
            40 * 60 * 1000,
            // SFC는 리디렉션 시 UTF-16LE로 쓴다. (DISM과 다르다)
            Encoding.Unicode,
            ParseSfc,
            progress,
            ct), ct);

    private static SystemRepairResult Run(
        string fileName,
        string arguments,
        int timeoutMs,
        Encoding encoding,
        Func<int, string, (bool Success, string Summary)> parse,
        IProgress<string>? progress,
        CancellationToken ct)
    {
        if (!AdminGuard.IsElevated)
        {
            return new SystemRepairResult(false,
                "관리자 권한이 필요합니다. 앱을 관리자 권한으로 다시 실행하세요.",
                string.Empty,
                TimeSpan.Zero);
        }

        var stopwatch = Stopwatch.StartNew();

        // 콘솔 프로그램이라 한국어 Windows에서는 CP949(OEM 코드 페이지)로 출력된다.
        // (SFC는 예외적으로 UTF-16LE를 쓴다)
        var output = ProcessRunner.RunStreaming(
            fileName,
            arguments,
            encoding,
            line =>
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    progress?.Report(line.Trim());
                }
            },
            timeoutMs,
            ct);

        stopwatch.Stop();

        if (output.TimedOut)
        {
            return new SystemRepairResult(false,
                "시간이 너무 오래 걸려 중단했습니다. PC를 재부팅한 뒤 다시 시도하세요.",
                output.Output,
                stopwatch.Elapsed);
        }

        var (success, summary) = parse(output.ExitCode, output.Output);
        return new SystemRepairResult(success, summary, output.Output, stopwatch.Elapsed);
    }

    private static Encoding ConsoleEncoding()
    {
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

            // 콘솔 프로그램은 사용자 문화권이 아니라 시스템 OEM 코드 페이지로 출력한다.
            // (한국어 Windows에서 관리자 계정의 문화권이 en-US여도 CP949로 나온다)
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\Nls\CodePage");

            if (key?.GetValue("OEMCP") is string raw && int.TryParse(raw, out var codePage))
            {
                return Encoding.GetEncoding(codePage);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"콘솔 인코딩 확인 실패: {ex.Message}");
        }

        try
        {
            return Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
        }
        catch
        {
            return Encoding.UTF8;
        }
    }

    /// <summary>DISM 출력에서 결과 요약을 뽑는다. (한국어·영어 모두)</summary>
    public static (bool Success, string Summary) ParseDism(int exitCode, string output)
    {
        if (exitCode == 3010)
        {
            return (true, "복구를 완료했습니다. 적용하려면 재시작이 필요합니다.");
        }

        if (Contains(output, "복원 작업을 완료", "restore operation completed", "operation completed successfully"))
        {
            return (true, "구성 요소 저장소를 검사했고, 복구가 필요하면 완료했습니다.");
        }

        if (exitCode == 0)
        {
            return (true, "구성 요소 저장소 검사를 완료했습니다.");
        }

        var error = FindErrorLine(output);
        return (false, error is null
            ? $"복구하지 못했습니다. (종료 코드 {exitCode})"
            : $"복구하지 못했습니다. {error}");
    }

    /// <summary>SFC 출력에서 결과 요약을 뽑는다.</summary>
    public static (bool Success, string Summary) ParseSfc(int exitCode, string output)
    {
        if (Contains(output,
                "무결성 위반을 찾지 못했습니다",
                "무결성 위반을 발견하지 못했습니다",
                "did not find any integrity violations"))
        {
            return (true, "손상된 시스템 파일을 찾지 못했습니다.");
        }

        if (Contains(output, "복구했습니다", "successfully repaired", "repair was successful"))
        {
            return (true, "손상된 시스템 파일을 복구했습니다.");
        }

        if (Contains(output,
                "복구하지 못했습니다",
                "수행할 수 없습니다",
                "unable to fix",
                "could not perform the requested operation"))
        {
            return (false, "일부 파일을 복구하지 못했습니다. 로그(CBS.log)를 확인하세요.");
        }

        if (exitCode == 0)
        {
            return (true, "시스템 파일 검사를 완료했습니다.");
        }

        return (false, $"검사를 완료하지 못했습니다. (종료 코드 {exitCode})");
    }

    private static bool Contains(string text, params string[] needles) =>
        needles.Any(needle => text.Contains(needle, StringComparison.OrdinalIgnoreCase));

    private static string? FindErrorLine(string output)
    {
        foreach (var line in output.Split('\n').Reverse())
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.Length > 200)
            {
                continue;
            }

            if (Contains(trimmed, "오류", "error", "0x8"))
            {
                return trimmed;
            }
        }

        return null;
    }
}
