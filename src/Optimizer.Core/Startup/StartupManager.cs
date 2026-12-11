using Microsoft.Win32;
using Optimizer.Core.Infrastructure;

namespace Optimizer.Core.Startup;

/// <summary>시작프로그램 조회·전환을 테스트에서 대체할 수 있는 최소 인터페이스.</summary>
public interface IStartupManager
{
    IReadOnlyList<StartupEntry> GetEntries();

    (bool Success, string Message) SetEnabled(StartupEntry entry, bool enabled);
}

/// <summary>
/// 시작프로그램 조회와 사용/사용 안 함 전환.
/// 항목을 삭제하지 않고 Explorer\StartupApproved 값만 바꾼다 (작업 관리자와 동일한 방식).
/// </summary>
public sealed class StartupManager : IStartupManager
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedRoot = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved";

    private static readonly Recording[] Recordings =
    {
        new(RegistryHive.CurrentUser, RunKey, StartupLocation.RunCurrentUser, RegistryView.Default),
        new(RegistryHive.LocalMachine, RunKey, StartupLocation.RunLocalMachine, RegistryView.Registry64),
        new(RegistryHive.LocalMachine, RunKey, StartupLocation.RunLocalMachine32, RegistryView.Registry32)
    };

    public IReadOnlyList<StartupEntry> GetEntries()
    {
        var entries = new List<StartupEntry>();

        foreach (var recording in Recordings)
        {
            ReadRunKey(recording, entries);
        }

        ReadFolder(Environment.SpecialFolder.Startup, StartupLocation.FolderCurrentUser, entries);
        ReadFolder(Environment.SpecialFolder.CommonStartup, StartupLocation.FolderAllUsers, entries);

        return entries
            .GroupBy(e => e.Id, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderByDescending(e => e.IsEnabled)
            .ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>항목을 사용/사용 안 함으로 전환한다.</summary>
    public (bool Success, string Message) SetEnabled(StartupEntry entry, bool enabled)
    {
        try
        {
            var (hive, approvedSubKey) = ApprovedTarget(entry.Location);
            using var baseKey = RegistryKey.OpenBaseKey(hive, entry.View);
            using var key = baseKey.CreateSubKey($@"{ApprovedRoot}\{approvedSubKey}", writable: true);

            if (key is null)
            {
                return (false, "시작프로그램 설정 키를 열 수 없습니다.");
            }

            key.SetValue(entry.ApprovedValueName, BuildBlob(enabled), RegistryValueKind.Binary);

            Log.Info($"시작프로그램 {(enabled ? "사용" : "사용 안 함")}: {entry.Name} ({entry.LocationLabel})");
            return (true, enabled ? "사용으로 변경했습니다." : "사용 안 함으로 변경했습니다.");
        }
        catch (Exception ex)
        {
            Log.Error($"{entry.Name} 시작프로그램 변경 실패", ex);
            return (false, ex.Message);
        }
    }

    private static void ReadRunKey(Recording recording, List<StartupEntry> entries)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(recording.Hive, recording.View);
            using var key = baseKey.OpenSubKey(recording.SubKey, writable: false);

            if (key is null)
            {
                return;
            }

            using var approved = OpenApproved(recording.Hive, recording.Location, recording.View);

            foreach (var name in key.GetValueNames())
            {
                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                var command = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                if (string.IsNullOrWhiteSpace(command))
                {
                    continue;
                }

                entries.Add(new StartupEntry(
                    $"startup:{recording.Location}:{name}",
                    name,
                    command,
                    recording.Location,
                    name,
                    IsEnabled(approved, name),
                    recording.Hive == RegistryHive.LocalMachine,
                    recording.View));
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"시작프로그램 조회 실패({recording.Location}): {ex.Message}");
        }
    }

    private static void ReadFolder(
        Environment.SpecialFolder folder,
        StartupLocation location,
        List<StartupEntry> entries)
    {
        try
        {
            var path = Environment.GetFolderPath(folder);
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
            {
                return;
            }

            var hive = location == StartupLocation.FolderAllUsers
                ? RegistryHive.LocalMachine
                : RegistryHive.CurrentUser;

            using var approved = OpenApproved(hive, location, RegistryView.Default);
            var requiresAdmin = location == StartupLocation.FolderAllUsers;

            foreach (var file in Directory.EnumerateFiles(path))
            {
                var extension = Path.GetExtension(file);
                if (!extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase) &&
                    !extension.Equals(".url", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var fileName = Path.GetFileName(file);

                entries.Add(new StartupEntry(
                    $"startup:{location}:{fileName}",
                    Path.GetFileNameWithoutExtension(file),
                    file,
                    location,
                    fileName,
                    IsEnabled(approved, fileName),
                    requiresAdmin));
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"시작 폴더 조회 실패({location}): {ex.Message}");
        }
    }

    private static RegistryKey? OpenApproved(
        RegistryHive hive,
        StartupLocation location,
        RegistryView view)
    {
        try
        {
            var (_, subKey) = ApprovedTarget(location);
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            return baseKey.OpenSubKey($@"{ApprovedRoot}\{subKey}", writable: false);
        }
        catch
        {
            return null;
        }
    }

    private static (RegistryHive Hive, string SubKey) ApprovedTarget(StartupLocation location) => location switch
    {
        StartupLocation.RunCurrentUser or StartupLocation.RunOnceCurrentUser
            => (RegistryHive.CurrentUser, "Run"),
        StartupLocation.RunLocalMachine or StartupLocation.RunOnceLocalMachine
            => (RegistryHive.LocalMachine, "Run"),
        StartupLocation.RunLocalMachine32
            => (RegistryHive.LocalMachine, "Run32"),
        StartupLocation.FolderCurrentUser => (RegistryHive.CurrentUser, "StartupFolder"),
        StartupLocation.FolderAllUsers => (RegistryHive.LocalMachine, "StartupFolder"),
        _ => (RegistryHive.CurrentUser, "Run")
    };

    /// <summary>StartupApproved 12바이트 값. 첫 바이트 2=사용, 3=사용 안 함.</summary>
    private static byte[] BuildBlob(bool enabled)
    {
        var blob = new byte[12];
        blob[0] = enabled ? (byte)0x02 : (byte)0x03;

        if (!enabled)
        {
            var time = BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc());
            Array.Copy(time, 0, blob, 4, time.Length);
        }

        return blob;
    }

    private static bool IsEnabled(RegistryKey? approved, string valueName)
    {
        try
        {
            if (approved?.GetValue(valueName) is not byte[] blob || blob.Length == 0)
            {
                return true;
            }

            return blob[0] is not (0x03 or 0x04 or 0x06);
        }
        catch
        {
            return true;
        }
    }

    private sealed record Recording(
        RegistryHive Hive,
        string SubKey,
        StartupLocation Location,
        RegistryView View);
}
