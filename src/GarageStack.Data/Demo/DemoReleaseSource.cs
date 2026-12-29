using GarageStack.Core.Helpers;
using GarageStack.Core.Interfaces;
using GarageStack.Core.Models;

namespace GarageStack.Data.Demo;

/// <summary>
/// The releases the demo knows, so the What's new dialog has something to show without asking
/// GitHub. The demo runs the newest one until the Demo Controls bring two newer ones out. Written
/// as real notes are, developers' sections and pull request numbers included, so they take the same
/// way through <see cref="ReleaseNotesReader"/>.
/// </summary>
public sealed class DemoReleaseSource(TimeProvider time) : IReleaseSource
{
    /// <summary>The version the demo says it runs.</summary>
    public static readonly ReleaseVersion Installed = new(0, 43, 0, false);

    /// <summary>Whether the releases after <see cref="Installed"/> are out yet.</summary>
    public bool NewerOut { get; set; }

    public Task<IReadOnlyList<Release>?> GetReleasesAsync(CancellationToken ct = default)
    {
        var today = time.GetUtcNow().UtcDateTime.Date;
        return Task.FromResult<IReadOnlyList<Release>?>(
        [
            .. Samples
                .Where(sample => NewerOut || !Installed.IsOlderThan(sample.Version))
                .Select(sample => new Release(
                    sample.Version,
                    today.AddDays(-sample.DaysAgo).AddHours(9),
                    ReleaseNotesReader.Read(sample.Name, sample.Body))),
        ]);
    }

    private sealed record Sample(ReleaseVersion Version, int DaysAgo, string Name, string Body);

    private static readonly IReadOnlyList<Sample> Samples =
    [
        new(new(0, 44, 1, false), 1, "v0.44.1: Zero Chill",
            """
            ## Zero Chill

            > *35 °C in the shade, and the car swears it's freezing.*

            A small release of fixes, and lists that open a lot faster. Nothing to do.

            ## Bug Fixes

            - **A false 0 °C from a parked car** no longer counts as the outside temperature. The climate card says "No reading" until the car sends a real one (#981)
            - **A charge no longer looks endless** when the MG cloud stops sending charge data halfway (#988, #989)

            ## Performance

            - **The trip log and the charge history** load 30 rows at a time as you scroll (#980)

            ## Dependencies

            - **Chart.js** and **MapLibre** (#985)
            """),
        new(new(0, 44, 0, false), 4, "v0.44.0: Open and Shut Case",
            """
            ## Open and Shut Case

            > *The evidence: one door ajar, one boot up, one window glowing amber.*

            The car on your dashboard has learned to open up: it shows what stands open by standing open itself.

            ## Upgrade Notes

            - **One database migration** runs on start. Nothing to do
            - **Some notifications come later**: maintenance and registration now wait for 08:00 in the server's time zone. Docker Compose stays on UTC unless you set `TZ` in your `.env` (#972)

            ## Features

            - **Choose your car's drawing**: six to pick from under **Settings > Vehicle > Car model** (#969)
            - **What is open is drawn open**: doors swing out on their hinges, and the boot and bonnet go up (#970)

            ## Bug Fixes

            - **Enter saves** in the reminder, maintenance and climate schedule forms (#972)

            ## Internal

            - A new test fails on any text the app asks for that the English file lacks (#972)
            """),
        new(Installed, 6, "v0.43.0: All I Want for Christmas Is UI",
            """
            ## All I Want for Christmas Is UI

            Mostly polish: buttons that stay where you need them, words that fit on a small phone, and colours you can read.

            ## Features

            - **Name your car** under **Settings > Vehicle**, for a household with more than one (#963)

            ## Bug Fixes

            - **Signing out** also stops this device's push notifications (#964)
            - **A dialog's buttons** stay in view while its content scrolls (#965)

            ## Documentation

            - The screenshots show this release (#967)
            """),
        new(new(0, 42, 0, false), 7, "v0.42.0: The Forecast Awakens",
            """
            ## The Forecast Awakens

            This release is all about the planner.

            ## Upgrade Notes

            - **One database migration** runs on start. Nothing to do

            ## Features

            - **The next seven days** open the planner, with the weather when you have the forecast switched on (#948)
            """),
    ];
}
