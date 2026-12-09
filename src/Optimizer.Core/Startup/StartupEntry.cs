namespace Optimizer.Core.Startup;

public enum StartupLocation
{
    RunCurrentUser,
    RunLocalMachine,
    RunOnceCurrentUser,
    RunOnceLocalMachine,
    FolderCurrentUser,
    FolderAllUsers
}

/// <summary>시작프로그램 항목. 사용/사용 안 함은 StartupApproved 값으로만 바꾼다.</summary>
public sealed class StartupEntry
{
    public StartupEntry(
        string id,
        string name,
        string command,
        StartupLocation location,
        string approvedValueName,
        bool isEnabled,
        bool requiresAdmin)
    {
        Id = id;
        Name = name;
        Command = command;
        Location = location;
        ApprovedValueName = approvedValueName;
        IsEnabled = isEnabled;
        RequiresAdmin = requiresAdmin;
    }

    public string Id { get; }

    public string Name { get; }

    public string Command { get; }

    public StartupLocation Location { get; }

    /// <summary>StartupApproved 키에 기록되는 값 이름 (Run 값 이름 또는 바로가기 파일명).</summary>
    public string ApprovedValueName { get; }

    public bool IsEnabled { get; }

    public bool RequiresAdmin { get; }

    public string LocationLabel => StartupLabels.Location(Location);
}

public static class StartupLabels
{
    public static string Location(StartupLocation location) => location switch
    {
        StartupLocation.RunCurrentUser => "HKCU Run",
        StartupLocation.RunLocalMachine => "HKLM Run",
        StartupLocation.RunOnceCurrentUser => "HKCU RunOnce",
        StartupLocation.RunOnceLocalMachine => "HKLM RunOnce",
        StartupLocation.FolderCurrentUser => "시작 폴더",
        StartupLocation.FolderAllUsers => "공용 시작 폴더",
        _ => location.ToString()
    };
}
