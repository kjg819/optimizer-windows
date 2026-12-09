using Optimizer.Core.Checks;

namespace Optimizer.Core.Tests;

public sealed class SystemCheckTests
{
    [Fact]
    public void Catalog_HasChecks_WithUniqueIds()
    {
        var checks = SystemCheckCatalog.CreateAll();

        Assert.Equal(57, checks.Count);
        Assert.Equal(checks.Count, checks.Select(c => c.Id).Distinct().Count());
        Assert.All(checks, c =>
        {
            Assert.False(string.IsNullOrWhiteSpace(c.Title));
            Assert.False(string.IsNullOrWhiteSpace(c.Description));
            Assert.False(string.IsNullOrWhiteSpace(c.CategoryLabel));
        });
    }

    [Fact]
    public void Catalog_CoversAllCategories()
    {
        var categories = SystemCheckCatalog.CreateAll()
            .Select(c => c.Category)
            .Distinct()
            .ToList();

        Assert.Equal(Enum.GetValues<CheckCategory>().Length, categories.Count);
    }

    /// <summary>기본 테스트에서는 건너뛰고, OPTIMIZER_INTEGRATION=1 일 때만 실제 검사를 실행한다.</summary>
    [Fact]
    public async Task AllChecks_Run_ReturnDefinedStatus()
    {
        if (Environment.GetEnvironmentVariable("OPTIMIZER_INTEGRATION") != "1")
        {
            return;
        }

        foreach (var check in SystemCheckCatalog.CreateAll())
        {
            var result = await check.RunAsync();

            Assert.True(Enum.IsDefined(result.Status), $"{check.Id}: {result.Status}");
            Assert.False(string.IsNullOrWhiteSpace(result.Evidence), check.Id);

            if (result.Status is CheckStatus.Warn or CheckStatus.Fail)
            {
                Assert.False(string.IsNullOrWhiteSpace(result.Advice), $"{check.Id} 개선 조언 누락");
            }
        }
    }
}
