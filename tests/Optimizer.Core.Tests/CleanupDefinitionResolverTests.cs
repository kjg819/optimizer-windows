using Optimizer.Core.Cleanup;

namespace Optimizer.Core.Tests;

public sealed class CleanupDefinitionResolverTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "optimizer-resolver-tests",
        Guid.NewGuid().ToString("N"));

    public CleanupDefinitionResolverTests()
    {
        Directory.CreateDirectory(_root);
    }

    [Fact]
    public void Paths_ExpandEnvironmentVariables()
    {
        var target = Single(Definition("test.paths", "paths", "%TEMP%"));

        // CI 러너는 %TEMP%가 8.3 짧은 이름(RUNNER~1)으로 확장될 수 있다.
        // Path.GetTempPath()의 긴 이름과 직접 비교하면 환경에 따라 실패하므로,
        // 실제 확장 결과와 비교한다.
        var expected = Environment.ExpandEnvironmentVariables("%TEMP%")
            .TrimEnd(Path.DirectorySeparatorChar);

        Assert.Contains(target.ExistingPaths,
            path => string.Equals(
                path.TrimEnd(Path.DirectorySeparatorChar),
                expected,
                StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ProfileRoots_HandleNestedAndFlatProfiles()
    {
        var nested = Path.Combine(_root, "nested");
        var flat = Path.Combine(_root, "flat");
        Directory.CreateDirectory(Path.Combine(nested, "Profile A", "Cache"));
        Directory.CreateDirectory(Path.Combine(flat, "Cache"));

        var definition = Definition("test.profiles", "paths");
        definition.ProfileRoots =
        [
            new CleanupProfileRoot { Path = nested },
            new CleanupProfileRoot { Path = flat, RootIsProfile = true }
        ];
        definition.Caches = ["Cache"];

        var target = Single(definition);

        Assert.Equal(2, target.ExistingPaths.Count);
        Assert.Contains(target.ExistingPaths, p => p.StartsWith(nested, StringComparison.OrdinalIgnoreCase));
        Assert.Contains(target.ExistingPaths, p => p.StartsWith(flat, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void WebView2_FindsOnlyProfileCaches()
    {
        var root = Path.Combine(_root, "webview");
        var cache = Path.Combine(root, "MyApp", "EBWebView", "Default", "Cache");
        Directory.CreateDirectory(cache);

        var definition = Definition("test.webview2", "webview2", root);
        definition.Caches = ["Cache"];

        var target = Single(definition);

        Assert.Single(target.ExistingPaths);
        Assert.Equal(cache, target.ExistingPaths[0]);
    }

    [Fact]
    public void NvidiaDownloader_ExcludesConfig()
    {
        var root = Path.Combine(_root, "nvidia");
        Directory.CreateDirectory(Path.Combine(root, "config"));
        Directory.CreateDirectory(Path.Combine(root, "12345"));

        var definition = Definition("test.nvidia", "nvidia-downloader", root);
        definition.Exclude = ["config"];

        var target = Single(definition);

        Assert.Single(target.ExistingPaths);
        Assert.EndsWith("12345", target.ExistingPaths[0]);
    }

    private static CleanupDefinition Definition(string id, string resolver, params string[] paths) => new()
    {
        Id = id,
        Name = "테스트",
        Description = "테스트 대상",
        Kind = "directory",
        Risk = "low",
        Resolver = resolver,
        Paths = paths.ToList()
    };

    private static CleanupTarget Single(CleanupDefinition definition) =>
        Assert.Single(CleanupCatalog.CreateAll([definition]));

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch
        {
            // 테스트 정리 실패는 무시한다.
        }
    }
}
