using System.Net.Http.Headers;
using System.Text.Json;

namespace Optimizer.Core.Updates;

/// <summary>새 릴리스 정보.</summary>
public sealed record UpdateInfo(
    Version Version,
    string TagName,
    string ReleaseName,
    string ReleaseUrl,
    DateTimeOffset? PublishedAt);

/// <summary>GitHub 최신 릴리스를 읽기 전용으로 확인한다. 다운로드·설치는 하지 않는다.</summary>
public sealed class UpdateChecker
{
    public const string LatestReleaseApi =
        "https://api.github.com/repos/kjg819/optimizer-windows/releases/latest";

    private static readonly HttpClient Client = CreateClient();

    public async Task<UpdateInfo?> CheckAsync(Version currentVersion, CancellationToken ct = default)
    {
        using var response = await Client.GetAsync(LatestReleaseApi, ct);
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync(ct);
        return ParseLatestRelease(json, currentVersion);
    }

    /// <summary>GitHub API 응답에서 현재 버전보다 새로운 릴리스만 골라낸다.</summary>
    public static UpdateInfo? ParseLatestRelease(string json, Version currentVersion)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        if (!root.TryGetProperty("tag_name", out var tagElement) ||
            !TryParseTag(tagElement.GetString(), out var version) ||
            version <= currentVersion)
        {
            return null;
        }

        var url = root.TryGetProperty("html_url", out var urlElement)
            ? urlElement.GetString()
            : null;

        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        var name = root.TryGetProperty("name", out var nameElement)
            ? nameElement.GetString()
            : null;

        DateTimeOffset? published = null;
        if (root.TryGetProperty("published_at", out var publishedElement) &&
            DateTimeOffset.TryParse(publishedElement.GetString(), out var parsed))
        {
            published = parsed;
        }

        return new UpdateInfo(
            version,
            tagElement.GetString() ?? $"v{version}",
            string.IsNullOrWhiteSpace(name) ? $"v{version}" : name,
            url,
            published);
    }

    /// <summary>`v1.2.3`, `1.2.3`, `v1.2.3-beta` 같은 태그를 Version으로 읽는다.</summary>
    public static bool TryParseTag(string? tag, out Version version)
    {
        version = new Version(0, 0);

        if (string.IsNullOrWhiteSpace(tag))
        {
            return false;
        }

        var text = tag.Trim().TrimStart('v', 'V');
        var dash = text.IndexOf('-');
        if (dash >= 0)
        {
            text = text[..dash];
        }

        if (!Version.TryParse(text, out var parsed))
        {
            return false;
        }

        version = parsed;
        return true;
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Optimizer", "1.0"));
        client.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }
}
