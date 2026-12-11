using Optimizer.Core.Cleanup;

namespace Optimizer.Core.Tests;

public sealed class CleanupDefinitionsTests
{
    [Fact]
    public void Default_LoadsAllTargets_WithVersion()
    {
        var missing = Path.Combine(Path.GetTempPath(), "optimizer-definitions-" + Guid.NewGuid().ToString("N") + ".json");

        var defs = CleanupDefinitions.Load(missing);

        Assert.Equal(37, defs.Targets.Count);
        Assert.False(string.IsNullOrWhiteSpace(defs.Version));
        Assert.Equal("기본", defs.Source);
        Assert.Null(defs.Warning);
    }

    [Fact]
    public void InvalidOverride_FallsBackToDefault()
    {
        var file = Path.Combine(Path.GetTempPath(), "optimizer-definitions-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(file, "{ \"version\": \"test\", \"targets\": [ { \"id\": \"broken\" } ] }");

        try
        {
            var defs = CleanupDefinitions.Load(file);

            Assert.Equal("기본", defs.Source);
            Assert.NotNull(defs.Warning);
            Assert.Equal(37, defs.Targets.Count);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void DuplicateIds_AreRejected()
    {
        var file = Path.Combine(Path.GetTempPath(), "optimizer-definitions-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(file, """
        {
          "version": "test",
          "targets": [
            { "id": "a.b", "name": "A", "description": "d", "kind": "directory", "risk": "low", "resolver": "paths", "paths": ["%TEMP%"] },
            { "id": "a.b", "name": "B", "description": "d", "kind": "directory", "risk": "low", "resolver": "paths", "paths": ["%TEMP%"] }
          ]
        }
        """);

        try
        {
            var defs = CleanupDefinitions.Load(file);

            Assert.Equal("기본", defs.Source);
            Assert.NotNull(defs.Warning);
            Assert.Equal(37, defs.Targets.Count);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void ProtectedRoot_IsRejected()
    {
        var file = Path.Combine(Path.GetTempPath(), "optimizer-definitions-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(file, """
        {
          "version": "test",
          "targets": [
            { "id": "x.bad", "name": "Bad", "description": "d", "kind": "directory", "risk": "low", "resolver": "paths", "paths": ["%LOCALAPPDATA%"] }
          ]
        }
        """);

        try
        {
            var defs = CleanupDefinitions.Load(file);

            Assert.Equal("기본", defs.Source);
            Assert.NotNull(defs.Warning);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void CacheTraversal_IsRejected()
    {
        var file = Path.Combine(Path.GetTempPath(), "optimizer-definitions-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(file, """
        {
          "version": "test",
          "targets": [
            {
              "id": "x.bad",
              "name": "Bad",
              "description": "d",
              "kind": "directory",
              "risk": "low",
              "resolver": "paths",
              "profileRoots": [ { "path": "%LOCALAPPDATA%\\Vendor", "rootIsProfile": false } ],
              "caches": [ "..\\..\\Windows" ]
            }
          ]
        }
        """);

        try
        {
            var defs = CleanupDefinitions.Load(file);

            Assert.Equal("기본", defs.Source);
            Assert.NotNull(defs.Warning);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void ResetOverride_MovesUserFileToBak()
    {
        var directory = Path.Combine(Path.GetTempPath(), "optimizer-definitions-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, "cleanup.json");
        File.WriteAllText(file, "{ \"version\": \"user\" }");

        try
        {
            var backup = CleanupDefinitions.ResetOverride(file);

            Assert.False(File.Exists(file));
            Assert.NotNull(backup);
            Assert.Equal(file + ".bak", backup);
            Assert.Equal("{ \"version\": \"user\" }", File.ReadAllText(backup!));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void ResetOverride_KeepsPreviousBackup_AndUsesTimestampedName()
    {
        var directory = Path.Combine(Path.GetTempPath(), "optimizer-definitions-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, "cleanup.json");
        File.WriteAllText(file, "new");
        File.WriteAllText(file + ".bak", "old");

        try
        {
            var backup = CleanupDefinitions.ResetOverride(file);

            Assert.NotNull(backup);
            Assert.NotEqual(file + ".bak", backup);
            Assert.EndsWith(".bak", backup);
            Assert.Equal("old", File.ReadAllText(file + ".bak"));
            Assert.Equal("new", File.ReadAllText(backup!));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void ResetOverride_WithoutUserFile_ReturnsNull()
    {
        var missing = Path.Combine(Path.GetTempPath(), "optimizer-definitions-" + Guid.NewGuid().ToString("N") + ".json");

        Assert.Null(CleanupDefinitions.ResetOverride(missing));
    }

    [Theory]
    [InlineData("2026.12.2", "기본", false, "정의 v2026.12.2 · 기본")]
    [InlineData("2026.12.1", "사용자", true, "정의 v2026.12.1 · 사용자")]
    [InlineData("2026.12.1", "사용자", false, "정의 v2026.12.1 · 사용자 · 재시작 후 기본 적용")]
    [InlineData("2026.12.2", "기본", true, "정의 v2026.12.2 · 기본 · 재시작 후 사용자 정의 적용")]
    public void Describe_ShowsRestartHint_WhenFileStateDiffersFromSource(
        string version,
        string source,
        bool hasOverrideFile,
        string expected)
    {
        Assert.Equal(expected, CleanupDefinitions.Describe(version, source, hasOverrideFile));
    }

    [Fact]
    public void ChromeDefinition_HasProfileRootAndCaches()
    {
        var missing = Path.Combine(Path.GetTempPath(), "optimizer-definitions-" + Guid.NewGuid().ToString("N") + ".json");

        var chrome = CleanupDefinitions.Load(missing).Targets.Single(t => t.Id == "chrome.cache");

        Assert.Contains(chrome.ProfileRoots, root => root.Path.Contains("Chrome", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("Cache", chrome.Caches);
    }

    [Fact]
    public void Catalog_ExpandsEnvironmentVariables()
    {
        var missing = Path.Combine(Path.GetTempPath(), "optimizer-definitions-" + Guid.NewGuid().ToString("N") + ".json");
        var target = CleanupCatalog.CreateAll(CleanupDefinitions.Load(missing).Targets)
            .Single(t => t.Id == "temp.user");

        // CI 러너는 %TEMP%가 8.3 짧은 이름(RUNNER~1)으로 확장될 수 있다.
        // Path.GetTempPath()의 긴 이름과 직접 비교하지 않고 확장 결과와 비교한다.
        var expected = Environment.ExpandEnvironmentVariables("%TEMP%")
            .TrimEnd(Path.DirectorySeparatorChar);

        Assert.Contains(target.ExistingPaths,
            path => string.Equals(path.TrimEnd(Path.DirectorySeparatorChar), expected, StringComparison.OrdinalIgnoreCase));
    }
}
