using System.Reflection;
using System.Text.Json;
using Json.Schema;
using Optimizer.Core.Infrastructure;

namespace Optimizer.Core.Cleanup;

/// <summary>정의 파일 로드 결과.</summary>
public sealed record LoadedCleanupDefinitions(
    string Version,
    IReadOnlyList<CleanupDefinition> Targets,
    string Source,
    string? Warning);

/// <summary>
/// cleanup.json 로더. 기본 정의는 exe에 포함되고,
/// %LOCALAPPDATA%\Optimizer\definitions\cleanup.json 이 있으면 스키마 검증 후 사용한다.
/// </summary>
public static class CleanupDefinitions
{
    private const string DefaultResource = "Optimizer.Cleanup.Definitions.cleanup.json";
    private const string SchemaResource = "Optimizer.Cleanup.Definitions.cleanup.schema.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly Lazy<JsonSchema> Schema = new(() =>
        JsonSchema.FromText(ReadResource(SchemaResource)
            ?? throw new InvalidOperationException("cleanup.schema.json 리소스를 찾지 못했습니다.")));

    private static LoadedCleanupDefinitions? _current;

    public static LoadedCleanupDefinitions Current => _current ??= Load();

    public static void Reload() => _current = Load();

    /// <summary>사용자 정의 파일이 없으면 기본 정의를 복사해 편집용 템플릿을 만든다.</summary>
    public static bool EnsureOverrideTemplate()
    {
        if (File.Exists(AppPaths.CleanupDefinitions))
        {
            return false;
        }

        Directory.CreateDirectory(AppPaths.Definitions);
        File.WriteAllText(AppPaths.CleanupDefinitions, GetDefaultJson());
        return true;
    }

    /// <summary>
    /// 사용자 정의 파일을 같은 폴더의 `.bak`으로 옮기고 삭제한다.
    /// 앱을 다시 시작하면 exe에 포함된 기본 정의가 적용된다.
    /// </summary>
    /// <returns>백업 파일 경로. 사용자 정의 파일이 없으면 null.</returns>
    public static string? ResetOverride(string? overridePath = null)
    {
        var path = overridePath ?? AppPaths.CleanupDefinitions;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        var backup = path + ".bak";
        if (File.Exists(backup))
        {
            // 이전 백업을 덮어쓰지 않도록 두 번째부터는 시간을 붙인다.
            backup = $"{path}.{DateTime.Now:yyyyMMdd-HHmmss}.bak";
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? AppPaths.Definitions);
        File.Move(path, backup);
        Log.Info($"정리 정의 초기화: 사용자 정의를 백업하고 삭제했습니다 ({path} → {backup})");
        return backup;
    }

    /// <summary>
    /// 화면 상단에 표시할 정의 상태 문구. 적용 중인 정의와 파일 상태가 다르면
    /// 재시작이 필요하다는 사실을 함께 보여준다.
    /// </summary>
    public static string Describe(string version, string source, bool hasOverrideFile)
    {
        var text = $"정의 v{version} · {source}";

        return (source, hasOverrideFile) switch
        {
            // 사용자 정의를 지웠지만 아직 이전 정의로 동작 중
            ("사용자", false) => text + " · 재시작 후 기본 적용",
            // 정의 파일을 새로 만들었지만 아직 기본 정의로 동작 중
            ("기본", true) => text + " · 재시작 후 사용자 정의 적용",
            _ => text
        };
    }

    /// <summary>exe에 포함된 기본 정의 JSON.</summary>
    public static string GetDefaultJson() =>
        ReadResource(DefaultResource)
        ?? throw new InvalidOperationException("cleanup.json 기본 리소스를 찾지 못했습니다.");

    /// <summary>기본 정의 또는 사용자 정의를 읽는다. 실패하면 기본 정의로 되돌린다.</summary>
    public static LoadedCleanupDefinitions Load(string? overridePath = null)
    {
        var defaultText = ReadResource(DefaultResource)
            ?? throw new InvalidOperationException("cleanup.json 기본 리소스를 찾지 못했습니다.");

        var fallback = Parse(defaultText, "기본 정의", out var defaultError);
        if (fallback is null)
        {
            throw new InvalidOperationException(defaultError ?? "기본 정리 정의가 올바르지 않습니다.");
        }

        var path = overridePath ?? AppPaths.CleanupDefinitions;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            Log.Info($"정리 정의 v{fallback.Version} 사용 (기본, {fallback.Targets.Count}개)");
            return new LoadedCleanupDefinitions(fallback.Version, fallback.Targets, "기본", null);
        }

        try
        {
            var text = File.ReadAllText(path);
            var custom = Parse(text, "사용자 정의", out var error);

            if (custom is not null)
            {
                Log.Info($"정리 정의 v{custom.Version} 사용 (사용자, {custom.Targets.Count}개): {path}");
                return new LoadedCleanupDefinitions(custom.Version, custom.Targets, "사용자", null);
            }

            const string warning = "사용자 정의 파일이 올바르지 않아 기본 정의를 사용합니다. 자세한 내용은 로그를 확인하세요.";
            Log.Warn($"{warning} ({path}) - {error}");
            return new LoadedCleanupDefinitions(fallback.Version, fallback.Targets, "기본", warning);
        }
        catch (Exception ex)
        {
            const string warning = "사용자 정의 파일을 읽지 못해 기본 정의를 사용합니다. 자세한 내용은 로그를 확인하세요.";
            Log.Warn($"{warning} ({path}) - {ex.Message}");
            return new LoadedCleanupDefinitions(fallback.Version, fallback.Targets, "기본", warning);
        }
    }

    private static CleanupDefinitionFile? Parse(string json, string source, out string? error)
    {
        error = null;

        try
        {
            using var document = JsonDocument.Parse(json);
            var evaluation = Schema.Value.Evaluate(document.RootElement, new EvaluationOptions
            {
                OutputFormat = OutputFormat.List
            });

            if (!evaluation.IsValid)
            {
                error = $"{source} 스키마 검증 실패: {FirstError(evaluation)}";
                return null;
            }

            var file = JsonSerializer.Deserialize<CleanupDefinitionFile>(json, JsonOptions);
            if (file is null)
            {
                error = $"{source}를 비어 있지 않은 JSON 객체로 읽지 못했습니다.";
                return null;
            }

            var semantic = ValidateSemantics(file);
            if (semantic is not null)
            {
                error = $"{source}: {semantic}";
                return null;
            }

            return file;
        }
        catch (Exception ex)
        {
            error = $"{source} 처리 실패: {ex.Message}";
            return null;
        }
    }

    /// <summary>스키마로 잡지 못하는 교차 필드·경로 안전 규칙.</summary>
    private static string? ValidateSemantics(CleanupDefinitionFile file)
    {
        if (string.IsNullOrWhiteSpace(file.Version))
        {
            return "version이 비어 있습니다.";
        }

        if (file.Targets.Count == 0)
        {
            return "targets가 비어 있습니다.";
        }

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var target in file.Targets)
        {
            if (!ids.Add(target.Id))
            {
                return $"중복된 id: {target.Id}";
            }

            if (target.Kind == "recycle" && target.Resolver != "recycle")
            {
                return $"{target.Id}: kind=recycle에는 resolver=recycle만 사용할 수 있습니다.";
            }

            if (target.Kind != "recycle" && target.Resolver == "recycle")
            {
                return $"{target.Id}: resolver=recycle에는 kind=recycle이 필요합니다.";
            }

            if (target.Resolver == "paths" && target.Paths.Count == 0 && target.ProfileRoots.Count == 0)
            {
                return $"{target.Id}: paths 또는 profileRoots가 필요합니다.";
            }

            if (target.ProfileRoots.Count > 0 && target.Caches.Count == 0)
            {
                return $"{target.Id}: profileRoots를 쓰려면 caches가 필요합니다.";
            }

            if (target.Resolver == "webview2" && target.Caches.Count == 0)
            {
                return $"{target.Id}: resolver=webview2에는 caches가 필요합니다.";
            }

            foreach (var candidate in target.Paths.Concat(target.ProfileRoots.Select(r => r.Path)))
            {
                var pathError = ValidatePathTemplate(candidate);
                if (pathError is not null)
                {
                    return $"{target.Id}: {pathError}";
                }
            }

            // 직접 파일을 지우는 resolver만 루트 전체 보호 규칙을 적용한다.
            // webview2·steam처럼 경로가 '기준 루트'인 경우에는 caches 결합 검사로 막는다.
            if (target.Resolver == "paths")
            {
                foreach (var path in target.Paths)
                {
                    var protectedError = ValidateDeletionRoot(path);
                    if (protectedError is not null)
                    {
                        return $"{target.Id}: {protectedError}";
                    }
                }
            }

            foreach (var cache in target.Caches)
            {
                if (cache.Contains("..", StringComparison.Ordinal) || Path.IsPathRooted(cache))
                {
                    return $"{target.Id}: 캐시 이름에 '..' 또는 절대 경로를 사용할 수 없습니다.";
                }

                foreach (var profileRoot in target.ProfileRoots)
                {
                    var combined = Path.Combine(Environment.ExpandEnvironmentVariables(profileRoot.Path), cache);
                    if (PathGuard.IsProtected(combined))
                    {
                        return $"{target.Id}: 보호된 폴더 아래의 캐시는 정리할 수 없습니다.";
                    }
                }
            }
        }

        return null;
    }

    private static string? ValidateDeletionRoot(string template)
    {
        var expanded = Environment.ExpandEnvironmentVariables(template).TrimEnd('\\');

        var protectedRoots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
        };

        foreach (var root in protectedRoots)
        {
            if (!string.IsNullOrWhiteSpace(root) &&
                string.Equals(expanded, root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                return "보호된 시스템/사용자 루트 전체는 삭제 대상이 될 수 없습니다.";
            }
        }

        return null;
    }

    private static string? ValidatePathTemplate(string template)
    {
        if (string.IsNullOrWhiteSpace(template))
        {
            return "빈 경로가 있습니다.";
        }

        if (template.Contains("..", StringComparison.Ordinal))
        {
            return "'..'이 포함된 경로는 허용되지 않습니다.";
        }

        if (template.IndexOfAny(new[] { '*', '?' }) >= 0)
        {
            return "경로에 와일드카드를 사용할 수 없습니다. pattern을 사용하세요.";
        }

        var expanded = Environment.ExpandEnvironmentVariables(template).TrimEnd('\\');
        var root = (Path.GetPathRoot(expanded) ?? string.Empty).TrimEnd('\\');

        if (root.Length > 0 && string.Equals(expanded, root, StringComparison.OrdinalIgnoreCase))
        {
            return "드라이브 루트 자체는 정리 대상이 될 수 없습니다.";
        }

        return null;
    }

    private static string FirstError(EvaluationResults evaluation)
    {
        var queue = new Queue<EvaluationResults>();
        var messages = new List<string>();
        queue.Enqueue(evaluation);

        while (queue.Count > 0 && messages.Count < 5)
        {
            var node = queue.Dequeue();

            if (node.Errors is { Count: > 0 })
            {
                foreach (var error in node.Errors.Take(3))
                {
                    messages.Add($"{node.InstanceLocation}: {error}");
                }
            }

            if (node.Details is { } details)
            {
                foreach (var child in details)
                {
                    queue.Enqueue(child);
                }
            }
        }

        return messages.Count > 0
            ? string.Join("; ", messages)
            : "스키마를 만족하지 않습니다.";
    }

    private static string? ReadResource(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (stream is null)
        {
            return null;
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
