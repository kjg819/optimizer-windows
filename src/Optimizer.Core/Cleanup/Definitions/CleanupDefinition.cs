namespace Optimizer.Core.Cleanup;

/// <summary>정리 정의 파일(cleanup.json)의 루트.</summary>
public sealed class CleanupDefinitionFile
{
    public string Version { get; set; } = string.Empty;

    public List<CleanupDefinition> Targets { get; set; } = new();
}

/// <summary>정리 대상 하나의 데이터 정의. 코드 실행 없이 경로·메타데이터만 담는다.</summary>
public sealed class CleanupDefinition
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    /// <summary>directory | recycle</summary>
    public string Kind { get; set; } = "directory";

    /// <summary>low | medium | high</summary>
    public string Risk { get; set; } = "low";

    public bool RequiresAdmin { get; set; }

    public bool DefaultEnabled { get; set; } = true;

    /// <summary>temp | cache | recycle (없으면 id로 추론)</summary>
    public string? Category { get; set; }

    /// <summary>paths | webview2 | steam-appcache | steam-shadercache | nvidia-downloader | recycle</summary>
    public string Resolver { get; set; } = "paths";

    /// <summary>%ENV% 변수를 포함할 수 있는 경로 템플릿.</summary>
    public List<string> Paths { get; set; } = new();

    /// <summary>프로필 하위 폴더를 스캔할 루트.</summary>
    public List<CleanupProfileRoot> ProfileRoots { get; set; } = new();

    /// <summary>각 프로필에서 삭제할 하위 폴더 이름.</summary>
    public List<string> Caches { get; set; } = new();

    public string Pattern { get; set; } = "*";

    public bool Recursive { get; set; } = true;

    /// <summary>스캔 시 제외할 폴더 이름 (NVIDIA Downloader 등).</summary>
    public List<string> Exclude { get; set; } = new();

    public string? EffectNote { get; set; }
}

public sealed class CleanupProfileRoot
{
    public string Path { get; set; } = string.Empty;

    /// <summary>true면 루트 자체가 프로필(Opera), false면 하위 폴더가 프로필(Chrome).</summary>
    public bool RootIsProfile { get; set; }
}
