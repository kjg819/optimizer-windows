using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace Optimizer.Core.Cleanup;

/// <summary>삭제 경로 안전 검증. 화이트리스트 밖이거나 보호 폴더면 삭제하지 않는다.</summary>
public static class PathGuard
{
    private const uint FileFlagBackupSemantics = 0x02000000;
    private const uint OpenExisting = 3;
    private const uint ShareAll = 0x00000007;

    private static readonly char Sep = Path.DirectorySeparatorChar;

    private const string UserShellFolders =
        @"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders";

    /// <summary>Downloads 알려진 폴더 GUID.</summary>
    private const string DownloadsValueName = "{374DE290-123F-4565-9164-39C4925E467B}";

    private static readonly string[] ProtectedFolders = BuildProtectedFolders();

    private static string[] BuildProtectedFolders()
    {
        var folders = new List<string>
        {
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
            Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            Environment.GetFolderPath(Environment.SpecialFolder.Favorites)
        };

        folders.AddRange(DownloadFolders());
        return folders.Where(f => !string.IsNullOrWhiteSpace(f)).ToArray();
    }

    /// <summary>
    /// 다운로드 폴더 경로. OneDrive 등으로 리디렉션된 경우까지 포함한다.
    /// </summary>
    private static IEnumerable<string> DownloadFolders()
    {
        var folders = new List<string>();

        void Add(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            try
            {
                var expanded = Environment.ExpandEnvironmentVariables(value.Trim());
                if (!folders.Contains(expanded, StringComparer.OrdinalIgnoreCase))
                {
                    folders.Add(expanded);
                }
            }
            catch
            {
                // 잘못된 경로는 무시한다.
            }
        }

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(UserShellFolders);
            Add(key?.GetValue(DownloadsValueName) as string);
        }
        catch
        {
            // 레지스트리를 읽지 못하면 기본 경로로 대체한다.
        }

        Add(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));

        return folders;
    }

    /// <summary>root 하위 경로인지 확인한다.</summary>
    public static bool IsWithin(string root, string path)
    {
        try
        {
            var normalizedRoot = Path.GetFullPath(root).TrimEnd(Sep) + Sep;
            var normalizedPath = Path.GetFullPath(path);
            return normalizedPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 삭제 루트를 실제 경로로 정규화한다. 정션·심볼릭 링크 루트와 보호 폴더는 거부한다.
    /// </summary>
    public static bool TryNormalizeRoot(string root, out string normalized)
    {
        normalized = string.Empty;

        try
        {
            var full = Path.GetFullPath(root);
            if (!Directory.Exists(full))
            {
                return false;
            }

            if (File.GetAttributes(full).HasFlag(FileAttributes.ReparsePoint))
            {
                return false;
            }

            var final = TryGetFinalPath(full) ?? full;

            if (IsProtected(final))
            {
                return false;
            }

            normalized = final;
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>사용자 문서·바탕화면 등 절대 삭제 대상이 되면 안 되는 폴더인지 확인한다.</summary>
    public static bool IsProtected(string path)
    {
        try
        {
            var normalized = TryGetFinalPath(path) ?? Path.GetFullPath(path);
            foreach (var folder in ProtectedFolders)
            {
                if (string.IsNullOrWhiteSpace(folder))
                {
                    continue;
                }

                var finalFolder = TryGetFinalPath(folder) ?? Path.GetFullPath(folder);
                var normalizedFolder = finalFolder.TrimEnd(Sep) + Sep;
                if (normalized.StartsWith(normalizedFolder, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(normalized.TrimEnd(Sep), finalFolder.TrimEnd(Sep),
                        StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }
        catch
        {
            return true;
        }

        return false;
    }

    /// <summary>파일을 실제로 삭제해도 되는지 최종 판정.</summary>
    public static bool IsSafeToDelete(string root, string filePath)
    {
        if (!IsWithin(root, filePath))
        {
            return false;
        }

        if (IsProtected(filePath))
        {
            return false;
        }

        try
        {
            var attributes = File.GetAttributes(filePath);
            return !attributes.HasFlag(FileAttributes.ReparsePoint);
        }
        catch
        {
            return false;
        }
    }

    private static string? TryGetFinalPath(string path)
    {
        var handle = CreateFile(
            path,
            0,
            ShareAll,
            IntPtr.Zero,
            OpenExisting,
            FileFlagBackupSemantics,
            IntPtr.Zero);

        if (handle == IntPtr.Zero || handle == new IntPtr(-1))
        {
            return null;
        }

        try
        {
            var buffer = new StringBuilder(512);
            var length = GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Capacity, 0);

            if (length == 0)
            {
                return null;
            }

            if (length >= buffer.Capacity)
            {
                buffer = new StringBuilder((int)length + 1);
                length = GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Capacity, 0);
                if (length == 0 || length >= buffer.Capacity)
                {
                    return null;
                }
            }

            var result = buffer.ToString();

            if (result.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
            {
                return @"\\" + result[8..];
            }

            return result.StartsWith(@"\\?\", StringComparison.Ordinal)
                ? result[4..]
                : result;
        }
        catch
        {
            return null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateFile(
        string fileName,
        uint desiredAccess,
        uint shareMode,
        IntPtr securityAttributes,
        uint creationDisposition,
        uint flagsAndAttributes,
        IntPtr templateFile);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandle(
        IntPtr file,
        StringBuilder path,
        uint pathLength,
        uint flags);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);
}
