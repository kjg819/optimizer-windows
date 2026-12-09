using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Cleanup;

public enum CleanupKind
{
    /// <summary>디렉터리 안의 파일만 삭제한다 (디렉터리는 남긴다).</summary>
    DirectoryFiles,

    /// <summary>휴지통 비우기 (Shell API).</summary>
    RecycleBin
}

/// <summary>정리 대상 하나.</summary>
public sealed class CleanupTarget
{
    public CleanupTarget(
        string id,
        string name,
        string description,
        CleanupKind kind,
        RiskLevel risk,
        bool requiresAdmin,
        bool defaultEnabled,
        Func<IReadOnlyList<string>> resolvePaths,
        string pattern = "*",
        bool recursive = true,
        string? effectNote = null)
    {
        Id = id;
        Name = name;
        Description = description;
        Kind = kind;
        Risk = risk;
        RequiresAdmin = requiresAdmin;
        DefaultEnabled = defaultEnabled;
        PathResolver = resolvePaths;
        Pattern = pattern;
        Recursive = recursive;
        EffectNote = effectNote;
    }

    public string Id { get; }
    public string Name { get; }
    public string Description { get; }
    public CleanupKind Kind { get; }
    public RiskLevel Risk { get; }
    public bool RequiresAdmin { get; }
    public bool DefaultEnabled { get; }
    public string Pattern { get; }
    public bool Recursive { get; }
    public string? EffectNote { get; }

    /// <summary>실제로 존재하는 경로만 반환한다.</summary>
    public Func<IReadOnlyList<string>> PathResolver { get; }

    public IReadOnlyList<string> ExistingPaths => PathResolver().Where(Directory.Exists).ToList();

    public bool IsAvailable => Kind == CleanupKind.RecycleBin || ExistingPaths.Count > 0;
}
