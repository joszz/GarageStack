using System.Net;
using GarageStack.Api.Services;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;
using GarageStack.Data.Demo;
using Microsoft.Extensions.Logging.Abstractions;

namespace GarageStack.Tests;

public class ReleaseVersionTests
{
    private static ReleaseVersion V(string text)
    {
        Assert.True(ReleaseVersion.TryParse(text, out var version), text);
        return version;
    }

    [Theory]
    [InlineData("v0.9.2", 0, 9, 2, false)]
    [InlineData("0.9.2", 0, 9, 2, false)]
    // MinVer's stamp on a build made after 0.9.2, with the commit as build metadata.
    [InlineData("0.9.3-preview.0.4+1a2b3c4", 0, 9, 3, true)]
    [InlineData("1.10.0+abc", 1, 10, 0, false)]
    public void TryParse_ReadsReleaseTagsAndMinVerStamps(string text, int major, int minor, int patch, bool preRelease)
    {
        Assert.Equal(new ReleaseVersion(major, minor, patch, preRelease), V(text));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("latest")]
    [InlineData("1.2")]
    [InlineData("v1.2.3.4")]
    public void TryParse_RejectsWhatIsNoVersion(string? text)
    {
        Assert.False(ReleaseVersion.TryParse(text, out _));
    }

    // A build from source without APP_VERSION; every release would look newer.
    [Fact]
    public void LocalBuild_IsNotAKnownVersion()
    {
        Assert.False(V("0.0.0-local").IsKnown);
        Assert.True(V("0.9.2").IsKnown);
    }

    [Theory]
    [InlineData("0.9.2", "0.9.3", true)]
    [InlineData("0.9.2", "0.9.2", false)]
    [InlineData("0.9.3", "0.9.2", false)]
    // Built from main after 0.9.2: already past it, but not yet 0.9.3.
    [InlineData("0.9.3-preview.0.4", "0.9.2", false)]
    [InlineData("0.9.3-preview.0.4", "0.9.3", true)]
    // Numbers, not text: 0.10.0 is newer than 0.9.9.
    [InlineData("0.9.9", "0.10.0", true)]
    public void IsOlderThan_ComparesLikeReleasesDo(string current, string latest, bool older)
    {
        Assert.Equal(older, V(current).IsOlderThan(V(latest)));
    }
}

public class GitHubReleaseClientTests
{
    private static GitHubReleaseClient Client(HttpMessageHandler handler) =>
        new(new FakeHttpClientFactory(handler), NullLogger<GitHubReleaseClient>.Instance);

    [Fact]
    public async Task GetReleases_ReadsVersionDateAndNotes()
    {
        var handler = new FakeHttpHandler("""
            [{ "tag_name": "v0.9.3", "name": "v0.9.3: Zero Chill", "published_at": "2026-12-28T21:11:40Z",
               "html_url": "https://example.com/elsewhere", "body": "## Features\r\n\r\n- One (#1)" }]
            """);

        var release = Assert.Single((await Client(handler).GetReleasesAsync(TestContext.Current.CancellationToken))!);

        Assert.Equal(new ReleaseVersion(0, 9, 3, false), release.Version);
        Assert.Equal(new DateTime(2026, 12, 28, 21, 11, 40, DateTimeKind.Utc), release.PublishedAt);
        Assert.Equal("Zero Chill", release.Notes.Title);
        Assert.Equal("One", Assert.Single(Assert.Single(release.Notes.Sections).Notes).Text);
        Assert.Equal(GitHubReleaseClient.ReleasesUri.ToString(), Assert.Single(handler.RequestUris));
    }

    // By number, not by date or as text, and only what is out and stable.
    [Fact]
    public async Task GetReleases_NewestVersionFirst_WithoutDraftsAndPreReleases()
    {
        const string date = "\"published_at\": \"2026-12-28T21:11:40Z\"";
        var releases = await Client(new FakeHttpHandler($$"""
            [{ "tag_name": "v0.9.4", {{date}} },
             { "tag_name": "v0.10.0", {{date}}, "name": null, "body": null },
             { "tag_name": "v0.12.0", {{date}}, "draft": true },
             { "tag_name": "v0.11.0", {{date}}, "prerelease": true },
             { "tag_name": "v0.11.0-rc1", {{date}}, "prerelease": false },
             { "tag_name": "nightly", {{date}} },
             { "tag_name": "v0.13.0", "published_at": null },
             "nonsense"]
            """)).GetReleasesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["0.10.0", "0.9.4"], releases!.Select(r => r.Version.ToString()));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "{}")]
    // Rate limited.
    [InlineData(HttpStatusCode.Forbidden, "{}")]
    // No release yet.
    [InlineData(HttpStatusCode.OK, "[]")]
    [InlineData(HttpStatusCode.OK, "{}")]
    [InlineData(HttpStatusCode.OK, """[{ "tag_name": "nightly" }]""")]
    [InlineData(HttpStatusCode.OK, "not json")]
    public async Task GetReleases_AnythingButReleases_IsNoAnswer(HttpStatusCode status, string body)
    {
        Assert.Null(await Client(new FakeHttpHandler(body, status)).GetReleasesAsync(TestContext.Current.CancellationToken));
    }

    private sealed class UnreachableHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            throw new HttpRequestException("No such host is known.");
    }

    [Fact]
    public async Task GetReleases_GitHubUnreachable_IsNoAnswer()
    {
        Assert.Null(await Client(new UnreachableHandler()).GetReleasesAsync(TestContext.Current.CancellationToken));
    }

    // The link the dialog opens is built from the version, never taken from GitHub's answer.
    [Fact]
    public void ReleasePageUrl_PointsAtTheReleaseOnGitHub()
    {
        Assert.Equal(
            "https://github.com/joszz/GarageStack/releases/tag/v0.9.3",
            GitHubReleaseClient.ReleasePageUrl(new ReleaseVersion(0, 9, 3, false)));
    }
}

public class UpdateCheckServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

    // Answers with each list in turn and then with the last one again; null is no answer.
    private sealed class FakeSource(params string[]?[] answers) : IReleaseSource
    {
        public int Calls { get; private set; }

        public Task<IReadOnlyList<Release>?> GetReleasesAsync(CancellationToken ct = default)
        {
            var versions = answers[Math.Min(Calls++, answers.Length - 1)];
            return Task.FromResult<IReadOnlyList<Release>?>(versions is null ? null : [.. versions.Select(Release)]);
        }

        private static Release Release(string text)
        {
            Assert.True(ReleaseVersion.TryParse(text, out var version));
            return new Release(version, Now.UtcDateTime.AddDays(-1), new ReleaseNotes($"About {text}", [], []));
        }
    }

    private static UpdateCheckService Service(
        IReleaseSource source, string running = "0.9.2", bool enabled = true, TimeProvider? time = null, string? installed = null)
    {
        Assert.True(ReleaseVersion.TryParse(running, out var current));
        return new UpdateCheckService(
            source,
            new UpdateCheckOptions(enabled, current, installed),
            time ?? new FixedTimeProvider(Now),
            NullLogger<UpdateCheckService>.Instance);
    }

    [Fact]
    public async Task Check_NewerRelease_OffersItWithItsReleasePage()
    {
        using var service = Service(new FakeSource(["0.9.3", "0.9.2"]));

        Assert.True(await service.CheckAsync(TestContext.Current.CancellationToken));

        Assert.Equal(
            new UpdateInfo(true, "0.9.3", "https://github.com/joszz/GarageStack/releases/tag/v0.9.3"),
            service.Latest);
    }

    [Fact]
    public async Task Check_SameRelease_OffersNothing()
    {
        using var service = Service(new FakeSource(["0.9.2"]));

        await service.CheckAsync(TestContext.Current.CancellationToken);

        Assert.Equal(UpdateInfo.None, service.Latest);
        Assert.Equal(UpdateStatus.UpToDate, service.Overview.Status);
    }

    // A day without internet should not hide a release the previous check found.
    [Fact]
    public async Task Check_GitHubUnreachable_KeepsThePreviousAnswer()
    {
        var ct = TestContext.Current.CancellationToken;
        var time = new FixedTimeProvider(Now);
        using var service = Service(new FakeSource(["0.9.3"], null), time: time);

        await service.CheckAsync(ct);
        time.Advance(TimeSpan.FromDays(1));
        Assert.False(await service.CheckAsync(ct));

        Assert.True(service.Latest.UpdateAvailable);
        var overview = service.Overview;
        Assert.Equal((UpdateStatus.Available, true, Now.UtcDateTime), (overview.Status, overview.CheckFailed, overview.CheckedAt));
    }

    // Every release in between counts: one of them may hold the upgrade note that matters.
    [Fact]
    public async Task Overview_ListsEveryNewerRelease_TheInstalledOne_AndAFewBeforeIt()
    {
        using var service = Service(new FakeSource(
            ["0.10.0", "0.9.4", "0.9.3", "0.9.2", "0.9.1", "0.9.0", "0.8.3", "0.8.2", "0.8.1", "0.8.0"]));

        await service.CheckAsync(TestContext.Current.CancellationToken);

        var overview = service.Overview;
        Assert.Equal((UpdateStatus.Available, "0.9.2", "0.10.0", false),
            (overview.Status, overview.InstalledVersion, overview.LatestVersion, overview.Incomplete));
        Assert.Equal(
            [
                ("0.10.0", ReleaseAge.Newer), ("0.9.4", ReleaseAge.Newer), ("0.9.3", ReleaseAge.Newer),
                ("0.9.2", ReleaseAge.Installed),
                ("0.9.1", ReleaseAge.Older), ("0.9.0", ReleaseAge.Older), ("0.8.3", ReleaseAge.Older),
                ("0.8.2", ReleaseAge.Older), ("0.8.1", ReleaseAge.Older),
            ],
            overview.Releases.Select(r => (r.Version, r.Age)));
        Assert.Equal("About 0.10.0", overview.Releases[0].Title);
        Assert.Equal("https://github.com/joszz/GarageStack/releases/tag/v0.10.0", overview.Releases[0].Url);
    }

    // Built from main after 0.9.2: no release is the installed one, and the full version is shown.
    [Fact]
    public async Task Overview_PreviewBuild_HasNoInstalledRelease()
    {
        using var service = Service(new FakeSource(["0.9.2", "0.9.1"]), "0.9.3-preview.0.4", installed: "0.9.3-preview.0.4");

        await service.CheckAsync(TestContext.Current.CancellationToken);

        var overview = service.Overview;
        Assert.Equal((UpdateStatus.UpToDate, "0.9.3-preview.0.4"), (overview.Status, overview.InstalledVersion));
        Assert.All(overview.Releases, r => Assert.Equal(ReleaseAge.Older, r.Age));
    }

    [Fact]
    public async Task Overview_InstalledIsOlderThanAnythingListed_SaysItIsIncomplete()
    {
        using var service = Service(new FakeSource(["0.12.0", "0.11.0"]));

        await service.CheckAsync(TestContext.Current.CancellationToken);

        Assert.True(service.Overview.Incomplete);
    }

    [Fact]
    public async Task Overview_NoAnswerYet_IsUnknown()
    {
        using var service = Service(new FakeSource([null]));
        Assert.Equal((UpdateStatus.Unknown, false), (service.Overview.Status, service.Overview.CheckFailed));

        await service.CheckAsync(TestContext.Current.CancellationToken);

        Assert.Equal((UpdateStatus.Unknown, true), (service.Overview.Status, service.Overview.CheckFailed));
    }

    [Fact]
    public async Task CheckNow_PressedAgainAndAgain_AsksGitHubOnceInAWhile()
    {
        var ct = TestContext.Current.CancellationToken;
        var time = new FixedTimeProvider(Now);
        var source = new FakeSource(["0.9.2"], ["0.9.3", "0.9.2"]);
        using var service = Service(source, time: time);

        await service.CheckNowAsync(ct);
        Assert.Equal(UpdateStatus.UpToDate, (await service.CheckNowAsync(ct)).Status);
        Assert.Equal(1, source.Calls);

        time.Advance(UpdateCheckService.MinimumGap);
        Assert.Equal(UpdateStatus.Available, (await service.CheckNowAsync(ct)).Status);
        Assert.Equal(2, source.Calls);
    }

    // Answers once it is told to, so two checks can run into each other.
    private sealed class SlowSource : IReleaseSource
    {
        public TaskCompletionSource<IReadOnlyList<Release>?> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Calls { get; private set; }

        public Task<IReadOnlyList<Release>?> GetReleasesAsync(CancellationToken ct = default)
        {
            Calls++;
            return Answer.Task;
        }
    }

    [Fact]
    public async Task CheckNow_WhileAnotherIsWaiting_SharesItsAnswer()
    {
        var ct = TestContext.Current.CancellationToken;
        var source = new SlowSource();
        using var service = Service(source);

        var first = service.CheckNowAsync(ct);
        var second = service.CheckNowAsync(ct);
        Assert.False(second.IsCompleted);
        source.Answer.SetResult([new Release(new ReleaseVersion(0, 9, 3, false), Now.UtcDateTime, new ReleaseNotes(null, [], []))]);

        Assert.All(await Task.WhenAll(first, second), overview => Assert.Equal(UpdateStatus.Available, overview.Status));
        Assert.Equal(1, source.Calls);
    }

    [Theory]
    [InlineData(false, "0.9.2", UpdateStatus.Off, "0.9.2")]
    [InlineData(true, "0.0.0-local", UpdateStatus.Unversioned, null)]
    public async Task SwitchedOffOrWithoutAVersion_NeverAsksGitHub(
        bool enabled, string running, UpdateStatus status, string? installed)
    {
        var ct = TestContext.Current.CancellationToken;
        var source = new FakeSource(["9.9.9"]);
        using var service = Service(source, running, enabled);

        await service.StartAsync(ct);
        await service.ExecuteTask!;
        var overview = await service.CheckNowAsync(ct);

        Assert.Equal(0, source.Calls);
        Assert.Equal(UpdateInfo.None, service.Latest);
        Assert.Equal((status, installed), (overview.Status, overview.InstalledVersion));
        Assert.Empty(overview.Releases);
    }
}

public class DemoReleaseSourceTests
{
    [Fact]
    public async Task NewerReleasesComeOutWithTheControls()
    {
        var ct = TestContext.Current.CancellationToken;
        var time = new FixedTimeProvider(new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero));
        var source = new DemoReleaseSource(time);
        using var service = new UpdateCheckService(
            source, new UpdateCheckOptions(true, DemoReleaseSource.Installed), time, NullLogger<UpdateCheckService>.Instance);

        await service.CheckAsync(ct);
        Assert.Equal(UpdateStatus.UpToDate, service.Overview.Status);
        Assert.Equal(ReleaseAge.Installed, service.Overview.Releases[0].Age);

        source.NewerOut = true;
        await service.CheckAsync(ct);
        Assert.Equal(2, service.Overview.Releases.Count(r => r.Age == ReleaseAge.Newer));
        // The samples are read as real notes are: nothing for developers, and upgrade notes to put on top.
        Assert.DoesNotContain(service.Overview.Releases.SelectMany(r => r.Sections), s => s.Kind == ReleaseSectionKind.Other);
        Assert.Contains(service.Overview.Releases.SelectMany(r => r.Sections), s => s.Kind == ReleaseSectionKind.Upgrade);
    }
}
