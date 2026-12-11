namespace Optimizer.Core.Startup;

/// <summary>
/// 시작프로그램 실행 경로에서 흔한 위험 신호를 찾는다. 읽기 전용이며 아무것도 바꾸지 않는다.
/// 서명 검증은 하지 않는다. (느리고 오탐이 많아 경로 기반 신호만 쓴다)
/// </summary>
public static class StartupSuspicion
{
    /// <summary>의심 사유. 해당 없으면 null.</summary>
    public static string? Describe(string command, string? executablePath = null)
    {
        var path = FirstPath(executablePath) ?? FirstPath(ExtractPath(command));
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        string expanded;
        try
        {
            expanded = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
        }
        catch
        {
            return null;
        }

        if (IsUnder(expanded, Path.GetTempPath()))
        {
            return "임시 폴더에서 실행";
        }

        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (!string.IsNullOrWhiteSpace(windows) && IsUnder(expanded, Path.Combine(windows, "Temp")))
        {
            return "Windows 임시 폴더에서 실행";
        }

        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(profile) && IsUnder(expanded, Path.Combine(profile, "Downloads")))
        {
            return "다운로드 폴더에서 실행";
        }

        try
        {
            var directory = Path.GetDirectoryName(expanded);
            var root = Path.GetPathRoot(expanded);

            if (!string.IsNullOrWhiteSpace(directory) && !string.IsNullOrWhiteSpace(root) &&
                string.Equals(directory.TrimEnd('\\', '/'), root.TrimEnd('\\', '/'),
                    StringComparison.OrdinalIgnoreCase))
            {
                return "드라이브 최상위 폴더에서 실행";
            }
        }
        catch
        {
            return null;
        }

        return null;
    }

    /// <summary>명령줄에서 실행 파일 경로만 뽑는다. 따옴표·인자를 처리한다.</summary>
    public static string? ExtractPath(string? command)
    {
        if (string.IsNullOrWhiteSpace(command))
        {
            return null;
        }

        var trimmed = command.Trim();

        if (trimmed.StartsWith('"'))
        {
            var end = trimmed.IndexOf('"', 1);
            return end > 1 ? trimmed[1..end] : null;
        }

        var exeIndex = trimmed.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exeIndex >= 0)
        {
            return trimmed[..(exeIndex + 4)];
        }

        var space = trimmed.IndexOf(' ');
        return space > 0 ? trimmed[..space] : trimmed;
    }

    private static string? FirstPath(string? path) =>
        string.IsNullOrWhiteSpace(path) ? null : path;

    private static bool IsUnder(string path, string folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return false;
        }

        var normalizedFolder = folder.TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        return path.StartsWith(normalizedFolder, StringComparison.OrdinalIgnoreCase);
    }
}
