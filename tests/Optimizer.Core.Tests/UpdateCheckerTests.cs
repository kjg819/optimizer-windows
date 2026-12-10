using Optimizer.Core.Updates;

namespace Optimizer.Core.Tests;

public sealed class UpdateCheckerTests
{
    private static readonly Version Current = new(1, 2, 0);

    [Fact]
    public void ParseLatestRelease_NewerVersion_ReturnsUpdate()
    {
        const string json = """
        {
          "tag_name": "v1.3.0",
          "name": "Optimizer v1.3.0",
          "html_url": "https://github.com/kjg819/optimizer-windows/releases/tag/v1.3.0",
          "published_at": "2026-12-11T10:00:00Z"
        }
        """;

        var update = UpdateChecker.ParseLatestRelease(json, Current);

        Assert.NotNull(update);
        Assert.Equal(new Version(1, 3, 0), update.Version);
        Assert.Equal("v1.3.0", update.TagName);
        Assert.Equal("Optimizer v1.3.0", update.ReleaseName);
        Assert.Contains("/releases/tag/v1.3.0", update.ReleaseUrl);
        Assert.NotNull(update.PublishedAt);
    }

    [Fact]
    public void ParseLatestRelease_SameOrOlder_ReturnsNull()
    {
        const string same = """{ "tag_name": "v1.2.0", "html_url": "https://example.test" }""";
        const string older = """{ "tag_name": "v1.1.0", "html_url": "https://example.test" }""";

        Assert.Null(UpdateChecker.ParseLatestRelease(same, Current));
        Assert.Null(UpdateChecker.ParseLatestRelease(older, Current));
    }

    [Fact]
    public void ParseLatestRelease_InvalidTag_ReturnsNull()
    {
        const string json = """{ "tag_name": "nightly", "html_url": "https://example.test" }""";

        Assert.Null(UpdateChecker.ParseLatestRelease(json, Current));
    }

    [Theory]
    [InlineData("v1.2.3", "1.2.3")]
    [InlineData("1.2.3", "1.2.3")]
    [InlineData("v1.2.3-beta", "1.2.3")]
    public void TryParseTag_AcceptsCommonTags(string tag, string expected)
    {
        Assert.True(UpdateChecker.TryParseTag(tag, out var version));
        Assert.Equal(Version.Parse(expected), version);
    }
}
