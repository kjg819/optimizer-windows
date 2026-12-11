using System.IO;
using System.Text.RegularExpressions;
using Optimizer.Core.Checks;
using Optimizer.Core.Cleanup;
using Optimizer.Core.Settings;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>README의 기능 개수와 코드 카탈로그가 어긋나면 CI에서 실패한다.</summary>
public sealed class DocsConsistencyTests
{
    [Fact]
    public void Readme_Counts_MatchCatalogs()
    {
        var root = FindRepositoryRoot();
        var readme = File.ReadAllText(Path.Combine(root, "README.md"));

        AssertCount(readme, @"### 성능 최적화 — (\d+)개 항목",
            TweakCatalog.CreateAll().Count(tweak => !TweakCatalog.HiddenIds.Contains(tweak.Id)),
            "성능 최적화");

        var defaultDefinitions = CleanupDefinitions.Load(
            Path.Combine(Path.GetTempPath(), $"optimizer-missing-{Guid.NewGuid():N}.json"));

        AssertCount(readme, @"### 파일 정리 — (\d+)개 대상",
            CleanupCatalog.CreateAll(defaultDefinitions.Targets).Count,
            "파일 정리");

        AssertCount(readme, @"### Windows 설정 — (\d+)개 항목",
            SettingsCatalog.CreateAll().Count(tweak => !SettingsCatalog.HiddenIds.Contains(tweak.Id)),
            "Windows 설정");

        AssertCount(readme, @"### 시스템 검사 — (\d+)개 항목",
            SystemCheckCatalog.CreateAll().Count,
            "시스템 검사");
    }

    private static void AssertCount(string text, string pattern, int expected, string label)
    {
        var match = Regex.Match(text, pattern);
        Assert.True(match.Success, $"README에서 '{label}' 개수를 찾지 못했습니다.");

        var actual = int.Parse(match.Groups[1].Value);
        Assert.True(expected == actual,
            $"README {label}: {actual}개, 코드: {expected}개 — 문서를 갱신하세요.");
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        for (var depth = 0; depth < 10 && directory is not null; depth++)
        {
            if (File.Exists(Path.Combine(directory.FullName, "README.md")) &&
                File.Exists(Path.Combine(directory.FullName, "src", "Optimizer.Core", "Optimizer.Core.csproj")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("저장소 루트를 찾지 못했습니다.");
    }
}
