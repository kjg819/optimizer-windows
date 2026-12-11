using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Optimizer.Core.Checks;
using Optimizer.Core.Cleanup;
using Optimizer.Core.Diagnostics;
using Optimizer.Core.Tweaks;
using Optimizer.ViewModels;
using Optimizer.Views;

namespace Optimizer;

public partial class App : Application
{
    private const string MutexName = "Optimizer.SingleInstance";
    private const string PreviewSwitch = "--render-preview=";
    private const string DialogSwitch = "--render-dialog=";
    private const string SelfTestSwitch = "--self-test";
    private const string ToolSwitch = "--run-tool=";
    private const string RepairSwitch = "--run-repair=";
    private const string ShareSwitch = "--share-diagnostics";
    private const string DuplicateSwitch = "--run-duplicates=";
    private const string ApplyTweakSwitch = "--apply-tweak=";
    private const string GameModeSwitch = "--game-mode=";
    private const string BackgroundListSwitch = "--background-apps";
    private const string KillProcessSwitch = "--kill-process=";
    private const string NetworkDropSwitch = "--network-drop=";
    private const string SuspendProcessSwitch = "--suspend-process=";
    private const string ResumeProcessSwitch = "--resume-process=";

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int dwProcessId);

    private const int AttachParentProcess = -1;

    private Mutex? _mutex;
    private bool _ownsMutex;
    private bool _isAutomation;

    protected override void OnStartup(StartupEventArgs e)
    {
        // 미리보기 렌더링과 자가 점검은 창을 띄우지 않으므로 단일 인스턴스 잠금을 잡지 않는다.
        // (앱을 켜 둔 상태에서도 화면 검증을 할 수 있어야 한다.)
        var isPreview = !string.IsNullOrWhiteSpace(GetArgument(e.Args, PreviewSwitch));
        var selfTestTarget = GetArgument(e.Args, SelfTestSwitch + "=");
        var isSelfTest = selfTestTarget is not null || HasFlag(e.Args, SelfTestSwitch);
        var toolKind = GetArgument(e.Args, ToolSwitch);
        var isToolRun = !string.IsNullOrWhiteSpace(toolKind);
        var repairKind = GetArgument(e.Args, RepairSwitch);
        var isRepairRun = !string.IsNullOrWhiteSpace(repairKind);
        var isShareRun = HasFlag(e.Args, ShareSwitch);
        var duplicateRoot = GetArgument(e.Args, DuplicateSwitch);
        var isDuplicateRun = !string.IsNullOrWhiteSpace(duplicateRoot);
        var applyTweakId = GetArgument(e.Args, ApplyTweakSwitch);
        var isApplyTweakRun = !string.IsNullOrWhiteSpace(applyTweakId);
        var gameModeArg = GetArgument(e.Args, GameModeSwitch);
        var isGameModeRun = !string.IsNullOrWhiteSpace(gameModeArg);
        var isBackgroundListRun = HasFlag(e.Args, BackgroundListSwitch);
        var killPidArg = GetArgument(e.Args, KillProcessSwitch);
        var isKillRun = !string.IsNullOrWhiteSpace(killPidArg);
        var networkDropArg = GetArgument(e.Args, NetworkDropSwitch);
        var isNetworkDropRun = !string.IsNullOrWhiteSpace(networkDropArg);
        var suspendPidArg = GetArgument(e.Args, SuspendProcessSwitch);
        var isSuspendRun = !string.IsNullOrWhiteSpace(suspendPidArg);
        var resumePidArg = GetArgument(e.Args, ResumeProcessSwitch);
        var isResumeRun = !string.IsNullOrWhiteSpace(resumePidArg);

        // 자동화 실행에서는 오류 창을 띄우지 않는다. (창이 남아 프로세스가 멈춘 것처럼 보임)
        _isAutomation = isPreview || isSelfTest || isToolRun || isRepairRun ||
                        isShareRun || isDuplicateRun || isApplyTweakRun || isGameModeRun ||
                        isBackgroundListRun || isKillRun || isNetworkDropRun ||
                        isSuspendRun || isResumeRun;

        // 검증용: 비관리자 화면을 렌더링한다. 실제 권한은 낮아지지 않는다.
        if (HasFlag(e.Args, "--assume-standard-user"))
        {
            Core.Infrastructure.AdminGuard.UseStandardUserPreview = true;
        }

        if (!isPreview && !isSelfTest && !isToolRun && !isRepairRun && !isShareRun && !isDuplicateRun &&
            !isApplyTweakRun && !isGameModeRun && !isBackgroundListRun && !isKillRun && !isNetworkDropRun &&
            !isSuspendRun && !isResumeRun)
        {
            _mutex = new Mutex(true, MutexName, out var createdNew);
            _ownsMutex = createdNew;

            if (!createdNew)
            {
                MessageBox.Show("Optimizer가 이미 실행 중입니다.", "Optimizer",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                Shutdown();
                return;
            }
        }

        Core.Infrastructure.AppPaths.EnsureCreated();
        var startupSettings = Core.Infrastructure.AppSettings.Load();

        // 테마는 창을 만들기 전에 적용해야 StaticResource가 새 브러시를 받는다.
        var themeArg = GetArgument(e.Args, "--theme=");
        Optimizer.Infrastructure.ThemeManager.Apply(themeArg ?? startupSettings.Theme);

        Core.Infrastructure.Log.CleanupOldLogs(
            startupSettings.LogRetentionDays,
            startupSettings.LogMaxBytes);
        Optimizer.Infrastructure.FontScale.Apply(startupSettings.FontScale);

        var scaleArg = GetArgument(e.Args, "--font-scale=");
        if (!string.IsNullOrWhiteSpace(scaleArg))
        {
            Optimizer.Infrastructure.FontScale.Apply(scaleArg);
        }

        Core.Infrastructure.Log.Info($"앱 시작 (관리자 권한: {Core.Infrastructure.AdminGuard.IsElevated})");

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Core.Infrastructure.Log.Error("처리되지 않은 예외", args.ExceptionObject as Exception);

        base.OnStartup(e);

        if (isSelfTest)
        {
            RunSelfTest(selfTestTarget);
            return;
        }

        if (isToolRun)
        {
            RunMaintenanceTool(toolKind!);
            return;
        }

        if (isRepairRun)
        {
            RunRepairTool(repairKind!);
            return;
        }

        if (isShareRun)
        {
            RunShareDiagnostics();
            return;
        }

        if (isDuplicateRun)
        {
            RunDuplicateScan(duplicateRoot!);
            return;
        }

        if (isApplyTweakRun)
        {
            RunApplyTweak(applyTweakId!);
            return;
        }

        if (isGameModeRun)
        {
            RunGameMode(gameModeArg!);
            return;
        }

        if (isBackgroundListRun)
        {
            RunBackgroundAppsList();
            return;
        }

        if (isKillRun)
        {
            RunKillProcess(killPidArg!);
            return;
        }

        if (isNetworkDropRun)
        {
            RunNetworkDrop(networkDropArg!);
            return;
        }

        if (isSuspendRun)
        {
            RunSuspendProcess(suspendPidArg!, suspend: true);
            return;
        }

        if (isResumeRun)
        {
            RunSuspendProcess(resumePidArg!, suspend: false);
            return;
        }

        // 지난 세션이 게임 모드인 채로 끝났으면(크래시 포함) 창을 열기 전에 원래 설정으로 되돌린다.
        // (검증용 --keep-game-mode가 있으면 유지한다)
        if (!HasFlag(e.Args, "--keep-game-mode"))
        {
            try
            {
                var gameMode = new Core.GameMode.GameModeService();
                if (gameMode.IsActive)
                {
                    var restore = gameMode.DisableAsync().GetAwaiter().GetResult();
                    Core.Infrastructure.Log.Info($"이전 세션 게임 모드 복원: {restore.Message}");
                }
            }
            catch (Exception ex)
            {
                Core.Infrastructure.Log.Warn($"게임 모드 복원 실패: {ex.Message}");
            }

            // 게임 모드 상태 파일이 없어도 일시중지된 앱이 남아 있으면 재개한다.
            try
            {
                var (resumed, resumeFailed) =
                    Core.GameMode.GameModeService.ResumePendingProcesses();

                if (resumed > 0 || resumeFailed > 0)
                {
                    Core.Infrastructure.Log.Info(
                        $"이전 세션 일시중지 앱 재개: {resumed}개 (실패 {resumeFailed}개)");
                }
            }
            catch (Exception ex)
            {
                Core.Infrastructure.Log.Warn($"일시중지 앱 재개 실패: {ex.Message}");
            }
        }

        var previewPath = GetArgument(e.Args, PreviewSwitch);
        var dialogKind = GetArgument(e.Args, DialogSwitch);

        if (!string.IsNullOrWhiteSpace(dialogKind) && !string.IsNullOrWhiteSpace(previewPath))
        {
            RenderDialogPreview(dialogKind, previewPath);
            return;
        }

        var window = new MainWindow();
        MainWindow = window;
        if (!string.IsNullOrWhiteSpace(previewPath))
        {
            window.SuppressSettingsSave = true;

            var page = GetArgument(e.Args, "--page=");
            if (page is not null)
            {
                window.SelectPage(page);
            }

            var autoScan = HasFlag(e.Args, "--auto-scan");
            RenderPreview(window, previewPath, autoScan);
            return;
        }

        window.Show();
    }

    private static bool HasFlag(string[] args, string flag) =>
        args.Any(a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// 자가 점검: 안전한 사용자 범위 항목을 적용 → 확인 → 복원하고 결과를 남긴다.
    /// 창을 띄우지 않으며 종료 코드로 성공(0)/실패(1)를 돌려준다.
    /// </summary>
    private void RunSelfTest(string? targetPath)
    {
        var text = "자가 점검을 시작하지 못했습니다.";
        var exitCode = 1;

        try
        {
            // 앱이 실행 중이면 같은 저널 파일을 동시에 건드릴 수 있으므로 막는다.
            if (Mutex.TryOpenExisting(MutexName, out var running))
            {
                running.Dispose();
                text = "Optimizer가 실행 중입니다. 앱을 종료한 뒤 다시 실행하세요.";
                exitCode = 2;
            }
            else
            {
                Core.Infrastructure.Log.Info("자가 점검 시작");
                var report = SelfTestRunner.RunAsync().GetAwaiter().GetResult();
                text = report.ToText();
                exitCode = report.Success ? 0 : 1;

                Core.Infrastructure.Log.Info(
                    $"자가 점검 완료: {report.PassedCount} 통과 / {report.FailedCount} 실패, 저널 {report.JournalCountBefore}→{report.JournalCountAfter}");
            }
        }
        catch (Exception ex)
        {
            text = $"자가 점검 중 예외: {ex}";
            Core.Infrastructure.Log.Error("자가 점검 실패", ex);
        }

        var reportPath = string.IsNullOrWhiteSpace(targetPath)
            ? Path.Combine(Core.Infrastructure.AppPaths.Logs,
                $"self-test-{DateTime.Now:yyyyMMdd-HHmmss}.log")
            : Path.GetFullPath(targetPath);

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(reportPath) ?? Core.Infrastructure.AppPaths.Logs);
            File.WriteAllText(reportPath, text + Environment.NewLine, new UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            Core.Infrastructure.Log.Error($"자가 점검 결과 저장 실패: {reportPath}", ex);
        }

        WriteToConsole(text);
        WriteToConsole($"리포트: {reportPath}");

        Shutdown(exitCode);
    }

    /// <summary>
    /// 검증용: 유지 관리 도구를 화면 없이 실행하고 결과를 파일로 남긴다.
    /// (DNS 캐시 비우기·Store 캐시 초기화는 VM에서만 실제로 확인할 수 있다.)
    /// </summary>
    private void RunMaintenanceTool(string kind)
    {
        var outputPath = GetArgument(Environment.GetCommandLineArgs(), "--output=");
        var result = kind.ToLowerInvariant() switch
        {
            "dns" => Core.Maintenance.MaintenanceTools.FlushDns(),
            "store" => Core.Maintenance.MaintenanceTools.ResetStoreCache(),
            _ => null
        };

        if (kind.Equals("reset-definitions", StringComparison.OrdinalIgnoreCase))
        {
            var backup = Core.Cleanup.CleanupDefinitions.ResetOverride();
            result = backup is null
                ? new Core.Maintenance.MaintenanceResult(false, "사용자 정의 파일이 없습니다.")
                : new Core.Maintenance.MaintenanceResult(true, $"사용자 정의를 백업했습니다: {backup}", backup);
        }

        var text = result is null
            ? $"알 수 없는 도구입니다: {kind} (dns, store, reset-definitions)"
            : $"도구: {kind}{Environment.NewLine}" +
              $"결과: {(result.Success ? "성공" : "실패")}{Environment.NewLine}" +
              $"안내: {result.Message}{Environment.NewLine}" +
              $"출력: {result.Output}";

        var reportPath = string.IsNullOrWhiteSpace(outputPath)
            ? Path.Combine(Core.Infrastructure.AppPaths.Logs,
                $"tool-{kind}-{DateTime.Now:yyyyMMdd-HHmmss}.log")
            : Path.GetFullPath(outputPath);

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(reportPath) ?? Core.Infrastructure.AppPaths.Logs);
            File.WriteAllText(reportPath, text + Environment.NewLine, new UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            Core.Infrastructure.Log.Error($"도구 결과 저장 실패: {reportPath}", ex);
        }

        Core.Infrastructure.Log.Info($"도구 실행({kind}): {result?.Message}");
        WriteToConsole(text);
        WriteToConsole($"리포트: {reportPath}");

        Shutdown(result?.Success == true ? 0 : 1);
    }

    /// <summary>검증용: 지정한 PID를 일시중지하거나 재개한다.</summary>
    private void RunSuspendProcess(string pidText, bool suspend)
    {
        if (!int.TryParse(pidText, out var pid))
        {
            WriteToConsole($"PID가 올바르지 않습니다: {pidText}");
            Shutdown(1);
            return;
        }

        string name;
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(pid);
            name = process.ProcessName;
        }
        catch (Exception ex)
        {
            WriteToConsole($"프로세스를 찾을 수 없습니다: {ex.Message}");
            Shutdown(1);
            return;
        }

        var (success, message) = suspend
            ? Core.Processes.ProcessSuspender.TrySuspend(pid, name)
            : Core.Processes.ProcessSuspender.TryResume(pid, name);

        WriteToConsole(message);
        Shutdown(success ? 0 : 1);
    }

    /// <summary>검증용: 지정 시간 동안 끊김을 측정하고 결과를 출력한다.</summary>
    private void RunNetworkDrop(string secondsText)
    {
        if (!int.TryParse(secondsText, out var seconds))
        {
            seconds = 30;
        }

        seconds = Math.Clamp(seconds, 10, 300);
        WriteToConsole($"네트워크 끊김 측정: {seconds}초");

        var report = new Core.Diagnostics.NetworkDropFinder()
            .RunAsync(TimeSpan.FromSeconds(seconds))
            .GetAwaiter()
            .GetResult();

        var text = $"결과: {report.Verdict.Title}{Environment.NewLine}" +
                   $"안내: {report.Verdict.Detail}{Environment.NewLine}" +
                   $"측정: {report.TotalRounds}회 · 응답 없음 {report.LostRounds}회{Environment.NewLine}" +
                   $"로그: {(string.IsNullOrWhiteSpace(report.LogPath) ? "(저장 실패)" : report.LogPath)}";

        WriteToConsole(text);
        Shutdown(0);
    }

    /// <summary>검증용: 백그라운드 앱 목록을 파일로 남긴다.</summary>
    private void RunBackgroundAppsList()
    {
        var outputPath = GetArgument(Environment.GetCommandLineArgs(), "--output=");
        var list = new Core.Processes.BackgroundProcessService().List();

        var text = string.Join(Environment.NewLine, list.Select(p =>
            $"{p.Id,6} | {p.Name,-28} | {p.WorkingSetBytes / 1024 / 1024,6} MB | {p.Path}"));

        var reportPath = string.IsNullOrWhiteSpace(outputPath)
            ? Path.Combine(Core.Infrastructure.AppPaths.Logs,
                $"background-apps-{DateTime.Now:yyyyMMdd-HHmmss}.log")
            : Path.GetFullPath(outputPath);

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(reportPath) ?? Core.Infrastructure.AppPaths.Logs);
            File.WriteAllText(reportPath, $"총 {list.Count}개{Environment.NewLine}{text}", new UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            Core.Infrastructure.Log.Error($"백그라운드 목록 저장 실패: {reportPath}", ex);
        }

        Core.Infrastructure.Log.Info($"백그라운드 앱 목록: {list.Count}개");
        WriteToConsole(text);
        Shutdown(0);
    }

    /// <summary>검증용: 지정한 PID를 종료한다. (보호 목록 검사 포함)</summary>
    private void RunKillProcess(string pidText)
    {
        if (!int.TryParse(pidText, out var pid))
        {
            WriteToConsole($"PID가 올바르지 않습니다: {pidText}");
            Shutdown(1);
            return;
        }

        string name;
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(pid);
            name = process.ProcessName;
        }
        catch (Exception ex)
        {
            WriteToConsole($"프로세스를 찾을 수 없습니다: {ex.Message}");
            Shutdown(1);
            return;
        }

        var (success, message) = Core.Processes.BackgroundProcessService.TryKill(pid, name);
        WriteToConsole(message);
        Shutdown(success ? 0 : 1);
    }

    /// <summary>검증용: 게임 모드를 켜거나 끄고 결과를 남긴다.</summary>
    private void RunGameMode(string mode)
    {
        var service = new Core.GameMode.GameModeService();
        var enable = mode.Equals("on", StringComparison.OrdinalIgnoreCase);

        var result = enable
            ? service.EnableAsync().GetAwaiter().GetResult()
            : service.DisableAsync().GetAwaiter().GetResult();

        var text = $"게임 모드: {(enable ? "켜기" : "끄기")}{Environment.NewLine}" +
                   $"결과: {(result.Success ? "성공" : "실패")}{Environment.NewLine}" +
                   $"안내: {result.Message}{Environment.NewLine}" +
                   $"적용: {string.Join(", ", result.Applied)}{Environment.NewLine}" +
                   $"실패: {string.Join(", ", result.Failed)}{Environment.NewLine}" +
                   $"현재 상태: {(service.IsActive ? "실행 중" : "꺼짐")}";

        WriteToConsole(text);
        Shutdown(result.Success ? 0 : 1);
    }

    /// <summary>검증용: 지정한 트윅 하나를 적용한다. (저널 기록 포함)</summary>
    private void RunApplyTweak(string id)
    {
        var tweak = Core.Tweaks.TweakCatalog.CreateAll()
            .FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));

        if (tweak is null)
        {
            WriteToConsole($"알 수 없는 트윅입니다: {id}");
            Shutdown(1);
            return;
        }

        var journal = new Core.Journal.JournalStore(Core.Infrastructure.AppPaths.Journal);
        var context = new Core.Tweaks.TweakContext(journal);
        var result = tweak.ApplyAsync(context).GetAwaiter().GetResult();
        journal.Save();

        WriteToConsole($"{tweak.Id}: {(result.IsSuccess ? "적용 완료" : "실패")} · {result.Message}");
        Shutdown(result.IsSuccess ? 0 : 1);
    }

    /// <summary>검증용: 중복 파일 스캔을 화면 없이 실행하고 결과를 파일로 남긴다.</summary>
    private void RunDuplicateScan(string root)
    {
        var outputPath = GetArgument(Environment.GetCommandLineArgs(), "--output=");
        var minArg = GetArgument(Environment.GetCommandLineArgs(), "--min-mb=");
        var minBytes = long.TryParse(minArg, out var mb) && mb > 0 ? mb * 1024 * 1024 : 1024 * 1024;

        var result = new Core.Cleanup.DuplicateScanner()
            .ScanAsync(root, minBytes)
            .GetAwaiter()
            .GetResult();

        var text = $"그룹 {result.Groups.Count}개 · 절약 가능 {result.WastedBytes:N0} bytes · " +
                   $"파일 {result.FilesConsidered:N0}개 확인 · 해시 {result.FilesHashed:N0}개 · " +
                   $"오류 {result.Errors}개 · {result.Elapsed.TotalSeconds:0.0}초" + Environment.NewLine;

        foreach (var group in result.Groups)
        {
            text += $"{Environment.NewLine}[{group.FileSize:N0} bytes × {group.Paths.Count}]" + Environment.NewLine;
            text += string.Join(Environment.NewLine, group.Paths) + Environment.NewLine;
        }

        var reportPath = string.IsNullOrWhiteSpace(outputPath)
            ? Path.Combine(Core.Infrastructure.AppPaths.Logs,
                $"duplicates-{DateTime.Now:yyyyMMdd-HHmmss}.log")
            : Path.GetFullPath(outputPath);

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(reportPath) ?? Core.Infrastructure.AppPaths.Logs);
            File.WriteAllText(reportPath, text, new UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            Core.Infrastructure.Log.Error($"중복 스캔 결과 저장 실패: {reportPath}", ex);
        }

        Core.Infrastructure.Log.Info($"중복 스캔: 그룹 {result.Groups.Count}개, 절약 {result.WastedBytes:N0} bytes");
        WriteToConsole(text);
        Shutdown(0);
    }

    /// <summary>검증용: 네트워크 공유 진단을 화면 없이 실행하고 결과를 파일로 남긴다.</summary>
    private void RunShareDiagnostics()
    {
        var outputPath = GetArgument(Environment.GetCommandLineArgs(), "--output=");
        var report = Core.Checks.ShareDiagnostics.RunAsync().GetAwaiter().GetResult();

        var text = report.Error is { Length: > 0 }
            ? $"오류: {report.Error}"
            : string.Join(Environment.NewLine, report.Items.Select(item =>
                $"{item.Status,-4} | {item.Title} | {item.Detail}"));

        var reportPath = string.IsNullOrWhiteSpace(outputPath)
            ? Path.Combine(Core.Infrastructure.AppPaths.Logs,
                $"share-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.log")
            : Path.GetFullPath(outputPath);

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(reportPath) ?? Core.Infrastructure.AppPaths.Logs);
            File.WriteAllText(reportPath, text + Environment.NewLine, new UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            Core.Infrastructure.Log.Error($"공유 진단 결과 저장 실패: {reportPath}", ex);
        }

        Core.Infrastructure.Log.Info($"공유 진단: 항목 {report.Items.Count}개, 확인 필요 {report.Items.Count(i => i.IsProblem)}개");
        WriteToConsole(text);
        Shutdown(report.Error is null ? 0 : 1);
    }

    /// <summary>
    /// 검증용: 시스템 파일 복구(DISM·SFC)를 화면 없이 실행하고 결과를 파일로 남긴다.
    /// </summary>
    private void RunRepairTool(string kind)
    {
        var outputPath = GetArgument(Environment.GetCommandLineArgs(), "--output=");
        var normalized = kind.ToLowerInvariant();

        Core.Maintenance.SystemRepairResult? result = normalized switch
        {
            "sfc" => Core.Maintenance.SystemFileRepair.RunSfcAsync().GetAwaiter().GetResult(),
            "dism" => Core.Maintenance.SystemFileRepair.RunDismAsync().GetAwaiter().GetResult(),
            _ => null
        };

        var text = result is null
            ? $"알 수 없는 복구 종류입니다: {kind} (sfc 또는 dism)"
            : $"복구: {normalized}{Environment.NewLine}" +
              $"결과: {(result.Success ? "성공" : "실패")}{Environment.NewLine}" +
              $"요약: {result.Summary}{Environment.NewLine}" +
              $"소요: {result.Elapsed.TotalSeconds:0.0}초{Environment.NewLine}{Environment.NewLine}" +
              result.Output;

        var reportPath = string.IsNullOrWhiteSpace(outputPath)
            ? Path.Combine(Core.Infrastructure.AppPaths.Logs,
                $"repair-{normalized}-{DateTime.Now:yyyyMMdd-HHmmss}.log")
            : Path.GetFullPath(outputPath);

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(reportPath) ?? Core.Infrastructure.AppPaths.Logs);
            File.WriteAllText(reportPath, text + Environment.NewLine, new UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            Core.Infrastructure.Log.Error($"복구 결과 저장 실패: {reportPath}", ex);
        }

        Core.Infrastructure.Log.Info($"복구 실행({normalized}): {result?.Summary}");
        WriteToConsole(text);
        WriteToConsole($"리포트: {reportPath}");

        Shutdown(result?.Success == true ? 0 : 1);
    }

    /// <summary>WinExe에서도 터미널에 결과가 보이도록 부모 콘솔에 붙는다.</summary>
    private static void WriteToConsole(string text)
    {
        try
        {
            if (AttachConsole(AttachParentProcess))
            {
                var stdout = Console.OpenStandardOutput();
                var writer = new StreamWriter(stdout, new UTF8Encoding(false)) { AutoFlush = true };
                Console.SetOut(writer);
            }
        }
        catch
        {
            // 콘솔이 없으면 무시하고 파일 기록만 남긴다.
        }

        try
        {
            Console.WriteLine(text);
        }
        catch
        {
            // 무시
        }
    }

    private static string? GetArgument(string[] args, string prefix) =>
        args.FirstOrDefault(a => a.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))?
            .Substring(prefix.Length);

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Core.Infrastructure.Log.Error("UI 예외", e.Exception);

        if (_isAutomation)
        {
            e.Handled = true;
            Shutdown(1);
            return;
        }

        MessageBox.Show(
            $"예기치 않은 오류가 발생했습니다.\n\n{e.Exception.Message}\n\n로그: {Core.Infrastructure.AppPaths.Logs}",
            "Optimizer", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }

    /// <summary>개발용: 창을 화면에 띄우지 않고 PNG로 렌더링한 뒤 종료한다.</summary>
    private async void RenderPreview(Window window, string path, bool autoScan)
    {
        window.Width = 1240;
        window.Height = 780;

        var heightArg = GetArgument(Environment.GetCommandLineArgs(), "--height=");
        if (int.TryParse(heightArg, out var customHeight) && customHeight > 400 && customHeight <= 4000)
        {
            window.Height = customHeight;
        }

        var widthArg = GetArgument(Environment.GetCommandLineArgs(), "--width=");
        if (int.TryParse(widthArg, out var customWidth) && customWidth >= 800 && customWidth <= 4000)
        {
            window.Width = customWidth;
        }

        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -32000;
        window.Top = -32000;

        window.Show();

        if (autoScan && window is MainWindow main)
        {
            var scan = main.ScanCurrentViewAsync();
            if (scan is not null)
            {
                try
                {
                    await scan;
                }
                catch (Exception ex)
                {
                    Core.Infrastructure.Log.Error("미리보기 스캔 실패", ex);
                }
            }
        }

        var scrollArg = GetArgument(Environment.GetCommandLineArgs(), "--scroll=");
        if (window is MainWindow scrollWindow &&
            double.TryParse(scrollArg, out var offset) && offset > 0)
        {
            scrollWindow.ScrollPage(offset);
        }

        // 검증용: 검색어를 넣은 화면을 그린다.
        var searchArg = GetArgument(Environment.GetCommandLineArgs(), "--search=");
        if (window is MainWindow searchWindow && !string.IsNullOrWhiteSpace(searchArg))
        {
            searchWindow.ApplySearch(searchArg);
        }

        var delayArg = GetArgument(Environment.GetCommandLineArgs(), "--delay=");
        var captureDelay = int.TryParse(delayArg, out var customDelay) && customDelay > 0 && customDelay <= 15000
            ? customDelay
            : 400;

        CaptureWindow(window, path, captureDelay);
    }

    private void RenderDialogPreview(string kind, string path)
    {
        Window dialog;

        if (string.Equals(kind, "apply-preview", StringComparison.OrdinalIgnoreCase))
        {
            dialog = new ApplyPreviewDialog(new List<TweakChange>
            {
                new(@"HKLM\SYSTEM\CurrentControlSet\Services\SysMain\Start", "자동", "사용 안 함"),
                new(@"HKLM\SYSTEM\CurrentControlSet\Services\DiagTrack\Start", "자동", "사용 안 함"),
                new(@"HKCU\Control Panel\Desktop\MenuShowDelay", "400", "0"),
                new("활성 전원 관리 옵션", "균형 조정", "고성능")
            });
        }
        else if (string.Equals(kind, "cleanup-files", StringComparison.OrdinalIgnoreCase))
        {
            var directory = Path.Combine(Path.GetTempPath(), "optimizer-preview-files");
            Directory.CreateDirectory(directory);

            for (var i = 1; i <= 12; i++)
            {
                File.WriteAllBytes(
                    Path.Combine(directory, $"sample_{i:00}.tmp"),
                    new byte[i * 20 * 1024]);
            }

            var target = new CleanupTarget(
                "preview.files",
                "임시 파일 (예시)",
                "세부 목록 미리보기",
                CleanupKind.DirectoryFiles,
                RiskLevel.Low,
                requiresAdmin: false,
                defaultEnabled: true,
                () => new[] { directory },
                pattern: "*.tmp");

            var item = new CleanupItemViewModel(target);
            item.SetCleanupResult(new CleanupExecuteResult(
                target.Id,
                FreedBytes: 0,
                DeletedFiles: 9,
                SkippedFiles: 3,
                Errors: Array.Empty<string>(),
                SkippedBytes: 3 * 20 * 1024,
                InUseFiles: 1,
                DeniedFiles: 1,
                FailureDetails: new[]
                {
                    new CleanupFailure(Path.Combine(directory, "sample_04.tmp"), CleanupFailureReason.InUse),
                    new CleanupFailure(Path.Combine(directory, "sample_08.tmp"), CleanupFailureReason.AccessDenied),
                    new CleanupFailure(Path.Combine(directory, "sample_12.tmp"), CleanupFailureReason.Protected)
                }));

            dialog = new CleanupFileListDialog(item);
        }
        else if (string.Equals(kind, "cleanup-failures", StringComparison.OrdinalIgnoreCase))
        {
            var sample = new[]
            {
                new CleanupFailureDisplayRow(
                    "사용자 임시 파일",
                    Path.Combine(Path.GetTempPath(), "bun-3555139313-3cba9b8dc4fa4e45.node"),
                    CleanupFailureReason.InUse),
                new CleanupFailureDisplayRow(
                    "사용자 임시 파일",
                    Path.Combine(Path.GetTempPath(), "b0d495bfee7752e2.dll"),
                    CleanupFailureReason.InUse),
                new CleanupFailureDisplayRow(
                    "NVIDIA 셰이더 캐시",
                    Path.Combine(Path.GetTempPath(), "0002a91ae9c70fa.nvph"),
                    CleanupFailureReason.AccessDenied),
                new CleanupFailureDisplayRow(
                    "NVIDIA 셰이더 캐시",
                    Path.Combine(Path.GetTempPath(), "7c2aa91a2ac6783f.nvph"),
                    CleanupFailureReason.AccessDenied),
                new CleanupFailureDisplayRow(
                    "Windows 임시 파일",
                    @"C:\Windows\Temp\protected.tmp",
                    CleanupFailureReason.Protected)
            };

            dialog = new CleanupFailureDialog(
                "파일 54개(약 58 MB)를 정리하지 못했습니다." + Environment.NewLine + Environment.NewLine +
                "· 다른 프로그램이 사용 중 · 32개" + Environment.NewLine +
                "· 권한이 없어 건너뜀 · 22개" + Environment.NewLine + Environment.NewLine +
                "사용 중인 파일은 해당 프로그램을 닫은 뒤 다시 정리해 보세요." + Environment.NewLine +
                "권한이 필요한 파일은 앱을 관리자 권한으로 다시 실행한 뒤 시도해 보세요.",
                sample);
        }
        else if (string.Equals(kind, "settings", StringComparison.OrdinalIgnoreCase))
        {
            var settingsDialog = new SettingsDialog();
            var tab = GetArgument(Environment.GetCommandLineArgs(), "--settings-tab=");

            if (string.Equals(tab, "logs", StringComparison.OrdinalIgnoreCase))
            {
                settingsDialog.SelectSection(1);
            }
            else if (string.Equals(tab, "about", StringComparison.OrdinalIgnoreCase))
            {
                settingsDialog.SelectSection(2);
            }

            dialog = settingsDialog;
        }
        else if (string.Equals(kind, "folder-size", StringComparison.OrdinalIgnoreCase))
        {
            var root = Path.Combine(Path.GetTempPath(), "optimizer-preview-folders");
            Directory.CreateDirectory(root);

            var samples = new (string Name, int Files, int Size)[]
            {
                ("Games", 4, 3 * 1024 * 1024),
                ("Videos", 2, 5 * 1024 * 1024),
                ("Cache", 12, 1024 * 1024),
                ("Documents", 5, 512 * 1024)
            };

            foreach (var (name, fileCount, size) in samples)
            {
                var folder = Path.Combine(root, name);
                Directory.CreateDirectory(folder);

                for (var i = 0; i < fileCount; i++)
                {
                    File.WriteAllBytes(
                        Path.Combine(folder, $"sample_{i:00}.bin"),
                        new byte[Math.Max(1, size / fileCount)]);
                }
            }

            dialog = new FolderSizeDialog(root, autoScan: true);
        }
        else if (string.Equals(kind, "large-files", StringComparison.OrdinalIgnoreCase))
        {
            dialog = new LargeFileFinderDialog();
        }
        else if (string.Equals(kind, "crash-events", StringComparison.OrdinalIgnoreCase))
        {
            var now = DateTimeOffset.Now;
            dialog = new CrashEventsDialog(new List<CrashEvent>
            {
                new(now.AddHours(-1), "WER",
                    "블루스크린 0x0000009F",
                    "The computer has rebooted from a bugcheck. (0x0000009f)", 1001),
                new(now.AddHours(-3), "Kernel-Power",
                    "예기치 않은 종료 (전원 끊김/강제 종료)",
                    "이벤트 41 · BugcheckCode 0", 41),
                new(now.AddDays(-1), "Application Error",
                    "앱 크래시",
                    "Faulting application name: game.exe, version: 1.0.0.0", 1000),
                new(now.AddDays(-2), "WHEA",
                    "하드웨어 오류 (WHEA)",
                    "A fatal hardware error has occurred.", 18)
            });
        }
        else if (string.Equals(kind, "shortcuts", StringComparison.OrdinalIgnoreCase))
        {
            dialog = new ShortcutsDialog();
        }
        else if (string.Equals(kind, "background-apps", StringComparison.OrdinalIgnoreCase))
        {
            dialog = new BackgroundAppsDialog();
        }
        else if (string.Equals(kind, "network-drop", StringComparison.OrdinalIgnoreCase))
        {
            dialog = new NetworkDropDialog();
        }
        else if (string.Equals(kind, "restart-details", StringComparison.OrdinalIgnoreCase))
        {
            dialog = new RestartDetailsDialog(new[]
            {
                new RestartDetailRow("마우스 가속 끄기", "재시작 후 적용", "로그아웃만 해도 적용됩니다"),
                new RestartDetailRow("전원 계획: 최고 성능", "재시작 후 적용"),
                new RestartDetailRow("창 애니메이션 끄기", "탐색기 재시작 (선택)"),
                new RestartDetailRow("최대 절전 모드 끄기", "다음 종료 후 적용")
            });
        }
        else if (string.Equals(kind, "restart-confirm", StringComparison.OrdinalIgnoreCase))
        {
            dialog = new ConfirmDialog(
                "PC 재시작",
                "재시작하면 실행 중인 프로그램이 모두 닫힙니다.\n" +
                "저장하지 않은 작업이 없는지 확인하세요.\n\n" +
                "재시작이 필요한 항목: 2개",
                "10초 뒤 자동으로 재시작합니다. 취소하려면 창이 닫히기 전에 'shutdown /a'를 실행하세요.",
                danger: true,
                yesText: "지금 재시작");
        }
        else if (string.Equals(kind, "share-diagnostics", StringComparison.OrdinalIgnoreCase))
        {
            dialog = new ShareDiagnosticsDialog(new Core.Checks.ShareDiagnosticReport(new[]
            {
                new Core.Checks.ShareDiagnostic("LanmanServer", "파일 공유 서버", "정상", "실행 중입니다.", "ms-settings:network-sharing"),
                new Core.Checks.ShareDiagnostic("LanmanWorkstation", "워크스테이션 서비스", "정상", "실행 중입니다.", "ms-settings:network-sharing"),
                new Core.Checks.ShareDiagnostic("Spooler", "인쇄 스풀러", "문제", "중지됨(Stopped). 프린터 공유에는 인쇄 스풀러가 필요합니다.", "ms-settings:printers"),
                new Core.Checks.ShareDiagnostic("smb.guest", "SMB 손님 로그온", "주의", "손님 로그온이 허용되어 있습니다. 보안상 끄는 것이 좋습니다.", "ms-settings:network-sharing"),
                new Core.Checks.ShareDiagnostic("fw.sharing", "파일 및 프린터 공유 방화벽", "정상", "공유 허용 규칙 3개가 켜져 있습니다.", "ms-settings:network-status")
            }));
        }
        else if (string.Equals(kind, "duplicates", StringComparison.OrdinalIgnoreCase))
        {
            var root = Path.Combine(Path.GetTempPath(), "optimizer-preview-dupes");
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }

            Directory.CreateDirectory(root);

            for (var i = 0; i < 3; i++)
            {
                File.WriteAllBytes(Path.Combine(root, $"same_{i:00}.bin"), new byte[2 * 1024 * 1024]);
            }

            File.WriteAllBytes(Path.Combine(root, "unique.bin"), new byte[3 * 1024 * 1024]);

            dialog = new DuplicateFinderDialog(root, autoScan: true);
        }
        else if (string.Equals(kind, "confirm", StringComparison.OrdinalIgnoreCase))
        {
            dialog = new ConfirmDialog(
                "정리 확인",
                "18개 항목, 약 1.1 GB를 삭제합니다.\n\n" +
                "삭제한 파일은 복구할 수 없습니다. 계속할까요?" + Environment.NewLine + Environment.NewLine +
                "휴지통 비우기가 포함되어 있습니다 (약 320 MB · 파일 45개)." + Environment.NewLine +
                "휴지통에 있던 파일은 영구 삭제되며, Windows의 '삭제 취소'로도 되돌릴 수 없습니다.",
                "분류: 임시 파일 4 · 캐시 13 · 휴지통 1\n미확인 3개 항목은 제외됩니다.",
                danger: true,
                yesText: "휴지통 포함 삭제");
        }
        else if (string.Equals(kind, "check-fix", StringComparison.OrdinalIgnoreCase))
        {
            var check = SystemCheckCatalog.CreateAll().First(c => c.Id == "storage.trim");
            var prompt = CheckFixPrompt.For(
                check,
                "권장",
                "TRIM 꺼짐 (NTFS DisableDeleteNotify = 1)",
                "SSD의 삭제 공간 정리(TRIM)를 켜세요.");

            dialog = new ConfirmDialog(
                prompt.Title,
                prompt.Message,
                prompt.Detail,
                prompt.Danger,
                prompt.YesText,
                prompt.NoText);
        }
        else
        {
            return;
        }

        dialog.WindowStartupLocation = WindowStartupLocation.Manual;
        dialog.Left = -32000;
        dialog.Top = -32000;
        dialog.ShowInTaskbar = false;

        var dialogDelayArg = GetArgument(Environment.GetCommandLineArgs(), "--delay=");
        var dialogDelay = int.TryParse(dialogDelayArg, out var customDialogDelay) &&
                          customDialogDelay > 0 && customDialogDelay <= 30000
            ? customDialogDelay
            : 600;

        CaptureWindow(dialog, path, dialogDelay);
    }

    private void CaptureWindow(Window window, string path, int delayMs)
    {
        window.Show();

        var timer = new DispatcherTimer(DispatcherPriority.ApplicationIdle)
        {
            Interval = TimeSpan.FromMilliseconds(delayMs)
        };

        timer.Tick += (_, _) =>
        {
            timer.Stop();
            Capture();
        };

        timer.Start();

        void Capture()
        {
            try
            {
                var width = (int)Math.Max(1, window.ActualWidth);
                var height = (int)Math.Max(1, window.ActualHeight);
                var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(window);

                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));

                var directory = Path.GetDirectoryName(Path.GetFullPath(path));
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                using (var stream = File.Create(path))
                {
                    encoder.Save(stream);
                }

                Core.Infrastructure.Log.Info($"미리보기 저장: {path}");
            }
            catch (Exception ex)
            {
                Core.Infrastructure.Log.Error("미리보기 렌더링 실패", ex);
            }
            finally
            {
                window.Close();
                Shutdown();
            }
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Core.Infrastructure.Log.Info("앱 종료");

        if (_mutex is not null)
        {
            if (_ownsMutex)
            {
                try
                {
                    _mutex.ReleaseMutex();
                }
                catch
                {
                    // 무시
                }
            }

            _mutex.Dispose();
        }

        base.OnExit(e);
    }
}
