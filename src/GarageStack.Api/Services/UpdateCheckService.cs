using System.Text.Json;
using System.Text.Json.Serialization;
using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;

namespace GarageStack.Api.Services;

/// <param name="Enabled">UPDATE_CHECK_ENABLED: false keeps GarageStack from asking GitHub.</param>
/// <param name="CurrentVersion">The version this build was stamped with, or null when it has none.</param>
/// <param name="InstalledVersion">That version in full, for people: a preview build keeps its suffix.</param>
public sealed record UpdateCheckOptions(bool Enabled, ReleaseVersion? CurrentVersion, string? InstalledVersion = null);

/// <summary>What the menu shows: whether a newer release exists, and where to read about it.</summary>
public sealed record UpdateInfo(bool UpdateAvailable, string? LatestVersion, string? ReleaseUrl)
{
    public static readonly UpdateInfo None = new(false, null, null);
}

/// <summary>What is known about the releases, for the What's new dialog.</summary>
/// <param name="Status">Whether a newer release is out, or why that is not known.</param>
/// <param name="InstalledVersion">The version running, or null for a build that carries none.</param>
/// <param name="LatestVersion">The newest release, or null while GitHub has not answered.</param>
/// <param name="CheckedAt">When GitHub last answered.</param>
/// <param name="CheckFailed">Whether the last try got no answer; the rest is then from <paramref name="CheckedAt"/>.</param>
/// <param name="Releases">Newest first: every newer release, the installed one, and a few before it.</param>
/// <param name="Incomplete">Whether there are newer releases than fit in GitHub's answer.</param>
public sealed record UpdateOverview(
    UpdateStatus Status,
    string? InstalledVersion,
    string? LatestVersion,
    DateTime? CheckedAt,
    bool CheckFailed,
    IReadOnlyList<ReleaseOverview> Releases,
    bool Incomplete);

/// <summary>A release as the What's new dialog lists it, without what its notes tell only developers.</summary>
public sealed record ReleaseOverview(
    string Version,
    ReleaseAge Age,
    string? Title,
    DateTime PublishedAt,
    string Url,
    IReadOnlyList<string> Intro,
    IReadOnlyList<ReleaseSection> Sections);

[JsonConverter(typeof(UpdateStatusJsonConverter))]
public enum UpdateStatus
{
    /// <summary>UPDATE_CHECK_ENABLED is false: GitHub is never asked.</summary>
    Off,
    /// <summary>This build carries no version, so nothing can be compared with it.</summary>
    Unversioned,
    /// <summary>GitHub has not answered yet.</summary>
    Unknown,
    UpToDate,
    Available,
}

/// <summary>A release's place beside the version that is running.</summary>
[JsonConverter(typeof(ReleaseAgeJsonConverter))]
public enum ReleaseAge
{
    Newer,
    Installed,
    Older,
}

public sealed class UpdateStatusJsonConverter()
    : JsonStringEnumConverter<UpdateStatus>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

public sealed class ReleaseAgeJsonConverter()
    : JsonStringEnumConverter<ReleaseAge>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>
/// Asks GitHub once a day which GarageStack releases exist, and keeps their notes for the What's new
/// dialog. A build without a version (from source without APP_VERSION) never asks, since nothing can
/// be compared with it.
/// </summary>
public sealed class UpdateCheckService(
    IReleaseSource source,
    UpdateCheckOptions options,
    TimeProvider time,
    ILogger<UpdateCheckService> logger) : BackgroundService
{
    internal static readonly TimeSpan Interval = TimeSpan.FromDays(1);
    // A failed check (no internet yet after a power cut, say) is tried again sooner.
    internal static readonly TimeSpan RetryInterval = TimeSpan.FromHours(1);
    // Check now, pressed again and again, stays well under the 60 requests an hour GitHub allows an address.
    internal static readonly TimeSpan MinimumGap = TimeSpan.FromMinutes(2);
    /// <summary>How many releases before the installed one are worth looking back at.</summary>
    internal const int OlderReleases = 5;

    private sealed record State(IReadOnlyList<Release> Releases, DateTimeOffset? CheckedAt, DateTimeOffset? TriedAt, bool Failed);

    private readonly SemaphoreSlim _checking = new(1, 1);
    private volatile State _state = new([], null, null, false);

    // The version to compare with, or null when this install never asks.
    private ReleaseVersion? Comparable => options is { Enabled: true, CurrentVersion.IsKnown: true } ? options.CurrentVersion : null;

    /// <summary>The answer of the last check that reached GitHub.</summary>
    public UpdateInfo Latest =>
        Comparable is { } current && _state.Releases is [var latest, ..]
            ? Evaluate(current, latest.Version)
            : UpdateInfo.None;

    public UpdateOverview Overview
    {
        get
        {
            var installed = options.CurrentVersion is { IsKnown: true } known ? options.InstalledVersion ?? known.ToString() : null;
            if (Comparable is not { } current)
                return new UpdateOverview(
                    options.Enabled ? UpdateStatus.Unversioned : UpdateStatus.Off, installed, null, null, false, [], false);

            var state = _state;
            if (state.Releases is not [var latest, ..])
                return new UpdateOverview(UpdateStatus.Unknown, installed, null, null, state.Failed, [], false);

            var newer = state.Releases.TakeWhile(release => current.IsOlderThan(release.Version)).ToList();
            var rest = state.Releases.Skip(newer.Count).ToList();
            var hasInstalled = rest is [var first, ..] && first.Version == current;
            return new UpdateOverview(
                newer.Count > 0 ? UpdateStatus.Available : UpdateStatus.UpToDate,
                installed,
                latest.Version.ToString(),
                state.CheckedAt?.UtcDateTime,
                state.Failed,
                [
                    .. newer.Select(release => ToOverview(release, ReleaseAge.Newer)),
                    .. rest.Take(OlderReleases + (hasInstalled ? 1 : 0)).Select(release =>
                        ToOverview(release, release.Version == current ? ReleaseAge.Installed : ReleaseAge.Older)),
                ],
                rest.Count == 0);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled)
        {
            logger.LogInformation("Update check is switched off (UPDATE_CHECK_ENABLED)");
            return;
        }

        if (Comparable is null)
        {
            logger.LogInformation("Update check skipped: this build carries no version (set APP_VERSION when building)");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            bool reached;
            try
            {
                reached = await CheckAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                // An exception out of a BackgroundService stops the whole host; a failed update
                // check must never take the API down with it.
                logger.LogWarning(ex, "Update check failed");
                reached = false;
            }

            try
            {
                await Task.Delay(reached ? Interval : RetryInterval, time, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    /// <summary>
    /// Asks GitHub now, for someone who does not want to wait for the daily check. Asks nothing when
    /// this install never does, or when it asked a moment ago.
    /// </summary>
    public async Task<UpdateOverview> CheckNowAsync(CancellationToken ct)
    {
        if (Comparable is not null && !AskedJustNow()) await CheckAsync(ct, unlessJustAsked: true);
        return Overview;
    }

    private bool AskedJustNow() => _state.TriedAt is { } tried && time.GetUtcNow() - tried < MinimumGap;

    /// <param name="ct">Ends the wait for GitHub, or for a check that is already running.</param>
    /// <param name="unlessJustAsked">Leaves it at the answer of a check that ran while this one waited its turn.</param>
    /// <returns>Whether GitHub answered; the previous answer stays when it did not.</returns>
    internal async Task<bool> CheckAsync(CancellationToken ct, bool unlessJustAsked = false)
    {
        await _checking.WaitAsync(ct);
        try
        {
            if (unlessJustAsked && AskedJustNow()) return !_state.Failed;

            var releases = await source.GetReleasesAsync(ct);
            var now = time.GetUtcNow();
            if (releases is not { Count: > 0 })
            {
                _state = _state with { TriedAt = now, Failed = true };
                return false;
            }

            _state = new State(releases, now, now, false);
            if (Latest is { UpdateAvailable: true } update)
                logger.LogInformation("GarageStack {Latest} is available (running {Current})", update.LatestVersion, options.CurrentVersion);
            return true;
        }
        finally
        {
            _checking.Release();
        }
    }

    public override void Dispose()
    {
        _checking.Dispose();
        base.Dispose();
    }

    public static UpdateInfo Evaluate(ReleaseVersion current, ReleaseVersion latest) =>
        current.IsOlderThan(latest)
            ? new UpdateInfo(true, latest.ToString(), GitHubReleaseClient.ReleasePageUrl(latest))
            : UpdateInfo.None;

    private static ReleaseOverview ToOverview(Release release, ReleaseAge age) => new(
        release.Version.ToString(),
        age,
        release.Notes.Title,
        release.PublishedAt,
        GitHubReleaseClient.ReleasePageUrl(release.Version),
        release.Notes.Intro,
        release.Notes.Sections);
}
