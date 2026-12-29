using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data.Services;

namespace GarageStack.Api.Services;

/// <summary>
/// Asks GitHub for GarageStack's releases and their notes. Drafts and pre-releases are left out, so
/// what it answers is always stable.
/// </summary>
public sealed class GitHubReleaseClient(IHttpClientFactory httpClientFactory, ILogger<GitHubReleaseClient> logger) : IReleaseSource
{
    public const string HttpClientName = "github";
    public const string Repository = "joszz/GarageStack";

    /// <summary>The last hundred, the most one request gets, so months of releases fit in the one a day.</summary>
    public static readonly Uri ReleasesUri = new($"https://api.github.com/repos/{Repository}/releases?per_page=100");

    // A hundred releases with their notes and files come to about half a megabyte.
    private const long MaxAnswerBytes = 4 * 1024 * 1024;

    /// <summary>The releases page of <paramref name="version"/>, built here rather than taken from GitHub's answer.</summary>
    public static string ReleasePageUrl(ReleaseVersion version) => $"https://github.com/{Repository}/releases/tag/{version.Tag}";

    /// <returns>The releases, newest version first, or null when GitHub has none or could not be asked.</returns>
    public async Task<IReadOnlyList<Release>?> GetReleasesAsync(CancellationToken ct = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, ReleasesUri);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            using var response = await httpClientFactory.CreateClient(HttpClientName).SendAsync(request, ct);

            if (!response.IsSuccessStatusCode)
            {
                if (response.StatusCode != HttpStatusCode.NotFound)
                    logger.LogInformation("Update check: GitHub answered {StatusCode}", (int)response.StatusCode);
                return null;
            }

            using var json = await UpstreamJson.ReadDocumentAsync(response, MaxAnswerBytes, ct);
            var releases = json.RootElement.ValueKind == JsonValueKind.Array
                ? json.RootElement.EnumerateArray().Select(Read).OfType<Release>().ToList()
                : [];
            if (releases.Count == 0)
            {
                logger.LogInformation("Update check: GitHub lists no release with a version tag");
                return null;
            }

            // By version, not by date: a fix for an older version may come out after a newer one.
            return [.. releases.OrderByDescending(release => release.Version.Order)];
        }
        catch (Exception ex) when ((ex is HttpRequestException or JsonException or TaskCanceledException) && !ct.IsCancellationRequested)
        {
            // No internet, a blocked host, a timeout: nothing to tell the user, and nothing wrong here.
            logger.LogInformation("Update check: GitHub could not be reached ({Reason})", ex.GetType().Name);
            return null;
        }
    }

    // Null for a draft, a pre-release, or a tag that is no version.
    private static Release? Read(JsonElement release)
    {
        if (release.ValueKind != JsonValueKind.Object
            || IsTrue(release, "draft")
            || IsTrue(release, "prerelease")
            || !ReleaseVersion.TryParse(Text(release, "tag_name"), out var version)
            || version.IsPreRelease
            || !release.TryGetProperty("published_at", out var published)
            || published.ValueKind != JsonValueKind.String
            || !published.TryGetDateTimeOffset(out var publishedAt))
            return null;

        return new Release(version, publishedAt.UtcDateTime, ReleaseNotesReader.Read(Text(release, "name"), Text(release, "body")));
    }

    private static string? Text(JsonElement release, string property) =>
        release.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool IsTrue(JsonElement release, string property) =>
        release.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.True;
}
