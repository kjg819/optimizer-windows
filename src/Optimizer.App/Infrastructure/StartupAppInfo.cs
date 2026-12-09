using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using Optimizer.Core.Startup;

namespace Optimizer.Infrastructure;

/// <summary>시작프로그램 명령에서 실행 파일을 찾아 아이콘·설명·제조사를 읽는다.</summary>
public static class StartupAppInfo
{
    public sealed record Details(
        ImageSource? Icon,
        string? Description,
        string? Publisher,
        string? ExecutablePath);

    public static Details Load(StartupEntry entry)
    {
        var executable = ResolveExecutable(entry.Command);
        ImageSource? icon = null;
        string? description = null;
        string? publisher = null;

        if (executable is not null)
        {
            icon = LoadIcon(executable);
            (description, publisher) = ReadVersion(executable);
        }

        // 실행 파일을 찾지 못하면 바로가기·원본 파일의 연결 아이콘으로 대체한다.
        if (icon is null)
        {
            var raw = Environment.ExpandEnvironmentVariables(entry.Command.Trim().Trim('"'));
            if (File.Exists(raw))
            {
                icon = LoadIcon(raw);
            }
        }

        return new Details(icon, description, publisher, executable);
    }

    /// <summary>명령 문자열에서 실행 파일 경로를 추출한다.</summary>
    public static string? ResolveExecutable(string command)
    {
        try
        {
            var text = Environment.ExpandEnvironmentVariables(command.Trim());
            if (text.Length == 0)
            {
                return null;
            }

            // 시작 폴더 항목은 명령이 바로가기 경로 하나뿐이고, 경로에 공백이 들어가는 경우가 많다.
            // (예: ...\Start Menu\Programs\Startup\Ollama.lnk) 그래서 인용부호 처리보다 먼저 확인한다.
            var direct = text.Trim('"').Trim();
            if (direct.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && File.Exists(direct))
            {
                var shortcutTarget = ResolveShortcut(direct);
                if (!string.IsNullOrWhiteSpace(shortcutTarget))
                {
                    var expandedTarget = Environment.ExpandEnvironmentVariables(shortcutTarget);
                    if (File.Exists(expandedTarget))
                    {
                        return expandedTarget;
                    }
                }
            }

            if (direct.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(direct))
            {
                return direct;
            }

            string candidate;
            if (text[0] == '"')
            {
                var end = text.IndexOf('"', 1);
                candidate = end > 1 ? text.Substring(1, end - 1) : text.Trim('"');
            }
            else
            {
                var exeAt = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                candidate = exeAt >= 0
                    ? text.Substring(0, exeAt + 4)
                    : text.Split(' ')[0];
            }

            if (candidate.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                var target = ResolveShortcut(candidate);
                if (!string.IsNullOrWhiteSpace(target))
                {
                    candidate = Environment.ExpandEnvironmentVariables(target);
                }
            }

            return File.Exists(candidate) ? candidate : null;
        }
        catch
        {
            return null;
        }
    }

    private static string? ResolveShortcut(string shortcutPath)
    {
        object? shell = null;
        object? shortcut = null;

        try
        {
            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type is null)
            {
                return null;
            }

            shell = Activator.CreateInstance(type);
            if (shell is null)
            {
                return null;
            }

            dynamic dynamicShell = shell;
            shortcut = dynamicShell.CreateShortcut(shortcutPath);
            dynamic dynamicShortcut = shortcut!;
            string target = dynamicShortcut.TargetPath;
            return string.IsNullOrWhiteSpace(target) ? null : target;
        }
        catch
        {
            return null;
        }
        finally
        {
            if (shortcut is not null && System.Runtime.InteropServices.Marshal.IsComObject(shortcut))
            {
                System.Runtime.InteropServices.Marshal.ReleaseComObject(shortcut);
            }

            if (shell is not null && System.Runtime.InteropServices.Marshal.IsComObject(shell))
            {
                System.Runtime.InteropServices.Marshal.ReleaseComObject(shell);
            }
        }
    }

    private static (string? Description, string? Publisher) ReadVersion(string path)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            return (Clean(info.FileDescription), Clean(info.CompanyName));
        }
        catch
        {
            return (null, null);
        }
    }

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static ImageSource? LoadIcon(string path) => ShellIcons.Load(path);
}
