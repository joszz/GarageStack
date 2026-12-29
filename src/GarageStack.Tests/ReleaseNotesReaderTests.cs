using System.Text.RegularExpressions;
using GarageStack.Core.Helpers;
using GarageStack.Core.Models;

namespace GarageStack.Tests;

public class ReleaseNotesReaderTests
{
    // The shape every release has had since v0.5.0, under the headings of documentation/RELEASING.md.
    private const string Usual = """
        ## Baby, It's 14 °C Outside

        > *I really can't stay. (The schedule says 07:25.)*

        The overview now tells you how warm it is in the car.

        ## Upgrade Notes

        - **One database migration** runs on start (AddClimateScheduleSkip). Nothing to do
        - **A new notification, on by default**: "Climate starts soon" (#975)

        ## Features

        - **Skip one climate run**: the planner has **Skip** and **Undo** (#975, #976)

        ## Bug Fixes

        **In the app**

        - **Enter saves** in the forms (#972)

        ## Documentation

        - The screenshots show this release (#978)

        ## Internal

        - A unit test that failed now and then no longer does (#974)

        ## Dependencies

        - **Vue** and its companions (#983)

        Thanks to @someone for the report.

        **Full Changelog**: https://github.com/joszz/GarageStack/compare/v0.44.0...v0.45.0
        """;

    private static ReleaseNote Item(string text) => new(ReleaseNoteKind.Item, text);

    [Fact]
    public void Read_KeepsWhatMattersToSomeoneRunningIt()
    {
        var notes = ReleaseNotesReader.Read("v0.45.0: Baby, It's 14 °C Outside", Usual);

        Assert.Equal("Baby, It's 14 °C Outside", notes.Title);
        Assert.Equal(["The overview now tells you how warm it is in the car."], notes.Intro);
        Assert.Equal(
            [ReleaseSectionKind.Upgrade, ReleaseSectionKind.Features, ReleaseSectionKind.Fixes],
            notes.Sections.Select(s => s.Kind));
        Assert.All(notes.Sections, s => Assert.Null(s.Heading));
    }

    [Fact]
    public void Read_LeavesOutPullRequestNumbersAtTheEndOnly()
    {
        var notes = ReleaseNotesReader.Read("v0.45.0", Usual);

        Assert.Equal(
            [
                // Brackets that are no pull request stay.
                Item("**One database migration** runs on start (AddClimateScheduleSkip). Nothing to do"),
                Item("**A new notification, on by default**: \"Climate starts soon\""),
            ],
            notes.Sections.Single(s => s.Kind == ReleaseSectionKind.Upgrade).Notes);
        Assert.Equal(
            [Item("**Skip one climate run**: the planner has **Skip** and **Undo**")],
            notes.Sections.Single(s => s.Kind == ReleaseSectionKind.Features).Notes);
    }

    [Theory]
    [InlineData("One (#1)", "One")]
    [InlineData("One (#1, #2).", "One.")]
    [InlineData("One (#681, closes #680)", "One")]
    [InlineData("One (#818, fixes #685)", "One")]
    [InlineData("One (#774, by @some-one)", "One")]
    [InlineData("One (#861 to #864)", "One")]
    [InlineData("One (#1, #333-#339, #341)", "One")]
    [InlineData("One (since #1) two", "One (since #1) two")]
    [InlineData("One (#1 made this worse)", "One (#1 made this worse)")]
    public void Read_KnowsEveryWayAPullRequestIsNamed(string line, string text)
    {
        var section = Assert.Single(ReleaseNotesReader.Read("v1.0.0", $"## Features\n- {line}").Sections);

        Assert.Equal([Item(text)], section.Notes);
    }

    [Fact]
    public void Read_ABoldLineGroupsTheItemsUnderIt()
    {
        var notes = ReleaseNotesReader.Read("v0.45.0", Usual);

        Assert.Equal(
            [new ReleaseNote(ReleaseNoteKind.Heading, "In the app"), Item("**Enter saves** in the forms")],
            notes.Sections.Single(s => s.Kind == ReleaseSectionKind.Fixes).Notes);
    }

    [Theory]
    [InlineData("Security", ReleaseSectionKind.Security)]
    [InlineData("Performance", ReleaseSectionKind.Performance)]
    [InlineData("BUG FIXES", ReleaseSectionKind.Fixes)]
    // v0.14.0's.
    [InlineData("🎆🎇 Upgrade Notes: Docker Compose users, read this FIRST! 🎇🎆", ReleaseSectionKind.Upgrade)]
    public void Read_KnowsTheHeadings(string heading, ReleaseSectionKind kind)
    {
        var section = Assert.Single(ReleaseNotesReader.Read("v1.0.0", $"## {heading}\n\n- One").Sections);

        Assert.Equal((kind, null), (section.Kind, section.Heading));
    }

    // A new heading shows up as it is written instead of vanishing.
    [Fact]
    public void Read_KeepsAHeadingItDoesNotKnow()
    {
        var section = Assert.Single(ReleaseNotesReader.Read("v1.0.0: One", "## Known Issues\n- One").Sections);

        Assert.Equal((ReleaseSectionKind.Other, "Known Issues"), (section.Kind, section.Heading));
        Assert.Equal([Item("One")], section.Notes);
    }

    // v0.14.0's and v0.20.0's: what to do before updating stood in a box, inside the upgrade notes or
    // above every heading. A quote under the title is only the tagline.
    [Theory]
    [InlineData("## Upgrade Notes\n\n", "")]
    [InlineData("## One\n\n> *A tagline*\n\n", "\n## Upgrade Notes\n")]
    [InlineData("## Internal\n\n- Two\n\n", "\n## Upgrade Notes\n")]
    public void Read_AWarningBoxIsAnUpgradeNoteWhereverItStands(string before, string after)
    {
        var notes = ReleaseNotesReader.Read("v0.14.0: One", before + """
            > [!CAUTION]
            > ### The project name is now fixed
            >
            > It decides which database is used.
            >
            > **Do this BEFORE you update:**
            >
            > 1. Run `docker compose ls`.
            > 2. **Another name?** Add it to your `.env` first:
            >
            >    ```bash
            >    COMPOSE_PROJECT_NAME=mg
            >      indented
            >    ```
            >
            > - **Your data is safe** (#651)

            """ + after + "\n- **One database migration** runs on start\n\n## Features\n\n- Three");

        Assert.Equal([ReleaseSectionKind.Upgrade, ReleaseSectionKind.Features], notes.Sections.Select(s => s.Kind));
        Assert.Equal(
            [
                new(ReleaseNoteKind.Heading, "The project name is now fixed"),
                new(ReleaseNoteKind.Paragraph, "It decides which database is used."),
                new(ReleaseNoteKind.Heading, "Do this BEFORE you update:"),
                new(ReleaseNoteKind.Paragraph, "1. Run `docker compose ls`."),
                new(ReleaseNoteKind.Paragraph, "2. **Another name?** Add it to your `.env` first:"),
                new(ReleaseNoteKind.Code, "COMPOSE_PROJECT_NAME=mg\n  indented"),
                Item("**Your data is safe**"),
                Item("**One database migration** runs on start"),
            ],
            notes.Sections[0].Notes);
        Assert.Empty(notes.Intro);
    }

    [Fact]
    public void Read_ATipOrAQuoteInASection_StaysInIt()
    {
        var section = Assert.Single(
            ReleaseNotesReader.Read("v1.0.0", "## Features\n\n- One\n\n> [!TIP]\n> Two\n\n> Three\n\n- Four").Sections);

        Assert.Equal(ReleaseSectionKind.Features, section.Kind);
        Assert.Equal(["One", "Two", "Three", "Four"], section.Notes.Select(n => n.Text));
    }

    // The name may be only the tag, as `gh release create` leaves it without --title.
    [Fact]
    public void Read_ATitleInTheNotesOnly_IsStillTheTitle()
    {
        var notes = ReleaseNotesReader.Read("v0.45.1", "## Zero Chill\n\n> *A tagline*\n\nA small release.\n\n## Bug Fixes\n\n- One");

        Assert.Equal("Zero Chill", notes.Title);
        Assert.Equal(["A small release."], notes.Intro);
        Assert.Equal(ReleaseSectionKind.Fixes, Assert.Single(notes.Sections).Kind);
    }

    [Fact]
    public void Read_ASmallerHeadingDividesItsSection_AndStaysOutWithOneThatDoes()
    {
        var notes = ReleaseNotesReader.Read(
            "v1.0.0", "## Features\n### On the map\n- One\n## Internal\n### Tooling\n- Two\n## Known issues\n- Three");

        Assert.Equal([ReleaseSectionKind.Features, ReleaseSectionKind.Other], notes.Sections.Select(s => s.Kind));
        Assert.Equal([new(ReleaseNoteKind.Heading, "On the map"), Item("One")], notes.Sections[0].Notes);
        Assert.Equal([Item("Three")], notes.Sections[1].Notes);
    }

    // Whatever a smaller heading says, it takes nothing out of the upgrade notes.
    [Theory]
    [InlineData("Dependencies")]
    [InlineData("Documentation")]
    [InlineData("Security")]
    [InlineData("Upgrade Notes for Unraid")]
    public void Read_ASmallerHeadingInTheUpgradeNotes_KeepsWhatIsUnderIt(string heading)
    {
        var notes = ReleaseNotesReader.Read(
            "v1.0.0: One", $"## One\n\n## Upgrade Notes\n- Two\n\n### {heading}\n- Three\n\n## Features\n- Four");

        Assert.Equal([ReleaseSectionKind.Upgrade, ReleaseSectionKind.Features], notes.Sections.Select(s => s.Kind));
        Assert.Equal([Item("Two"), new(ReleaseNoteKind.Heading, heading), Item("Three")], notes.Sections[0].Notes);
    }

    // v0.4.0 and older had their sections one level down, under a title that covers them all.
    [Fact]
    public void Read_SectionsOneLevelDown_AreStillSections()
    {
        var notes = ReleaseNotesReader.Read(
            "v0.4.0", "## What's new\n\n> [!WARNING]\n> Zero\n\n### Upgrade Notes\n- One\n### Bug fixes\n- Two\n### Documentation\n- Three");

        Assert.Equal([ReleaseSectionKind.Upgrade, ReleaseSectionKind.Fixes], notes.Sections.Select(s => s.Kind));
        Assert.Equal(["Zero", "One"], notes.Sections[0].Notes.Select(n => n.Text));
        Assert.Equal([Item("Two")], notes.Sections[1].Notes);
    }

    // Only the tagline goes: a quote in italics. Another quote up there may be a warning.
    [Theory]
    [InlineData("> *A tagline.*\n\n> Back up first.")]
    [InlineData("> *A tagline.*\n>\n> Back up first.")]
    [InlineData("> _A tagline._\n\nBack up first.")]
    public void Read_AQuoteAboveTheSections_IsLeftOutOnlyWhenItIsTheTagline(string intro)
    {
        var notes = ReleaseNotesReader.Read("v1.0.0: One", $"## One\n\n{intro}\n\n## Features\n- Two");

        Assert.Equal(["Back up first."], notes.Intro);
    }

    // A block that never ends would take every section after it along.
    [Theory]
    [InlineData("```make```")]
    [InlineData("> ```bash\n> make\n> ```")]
    [InlineData("~~~\n## make\n~~~")]
    [InlineData("````\n```\nmake\n````")]
    public void Read_ABlockEndsWhereItEndsOnGitHub(string block)
    {
        foreach (var heading in new[] { "Internal", "Features" })
        {
            var notes = ReleaseNotesReader.Read("v1.0.0: One", $"## {heading}\n\n{block}\n\n## Upgrade Notes\n- Two");

            Assert.Equal([Item("Two")], notes.Sections.Single(s => s.Kind == ReleaseSectionKind.Upgrade).Notes);
        }
    }

    [Fact]
    public void Read_AHeadingInAQuote_StaysInTheQuote()
    {
        var section = Assert.Single(
            ReleaseNotesReader.Read("v1.0.0: One", "## Upgrade Notes\n\n> ## Internal\n> One\n\n- Two").Sections);

        Assert.Equal([new(ReleaseNoteKind.Heading, "Internal"), new(ReleaseNoteKind.Paragraph, "One"), Item("Two")], section.Notes);
    }

    // The guide and the reader name the same headings, so notes written by the one are read by the other.
    [Fact]
    public async Task Read_KnowsEveryHeadingInTheReleaseGuide()
    {
        var guide = await File.ReadAllTextAsync(
            RepositoryFiles.PathOf("documentation/RELEASING.md"), TestContext.Current.CancellationToken);
        var list = guide[guide.IndexOf("### Release notes", StringComparison.Ordinal)..];
        var headings = Regex.Matches(list[..list.IndexOf("### Commit Convention", StringComparison.Ordinal)], @"^\d+\. \*\*(.+?)\*\*", RegexOptions.Multiline)
            .Select(match => match.Groups[1].Value)
            .ToList();
        var read = headings.ToLookup(heading =>
            ReleaseNotesReader.Read("v1.0.0: One", $"## One\n\n## {heading}\n\n- Two").Sections is [var section] ? section.Kind : (ReleaseSectionKind?)null);

        Assert.Empty(read[ReleaseSectionKind.Other]);
        Assert.Equal(["Documentation", "Internal", "Dependencies", "Full Changelog"], read[null]);
        Assert.Equal(["Upgrade Notes"], read[ReleaseSectionKind.Upgrade]);
        Assert.Equal(9, headings.Count);
    }

    [Fact]
    public void Read_ItemsUnderItemsAndWrappedLines()
    {
        var notes = ReleaseNotesReader.Read("v0.17.0", """
            ## Features

            - **Offline.** Without a connection
              the app opens on the car as last loaded
              (#608, #611)
              - **Map tiles kept.** The streets around the car
            - Another

            A closing word.
            """);

        Assert.Equal(
            [
                Item("**Offline.** Without a connection the app opens on the car as last loaded"),
                new(ReleaseNoteKind.SubItem, "**Map tiles kept.** The streets around the car"),
                Item("Another"),
                new(ReleaseNoteKind.Paragraph, "A closing word."),
            ],
            Assert.Single(notes.Sections).Notes);
    }

    // What looks like Markdown inside a block of commands is part of the commands.
    [Theory]
    [InlineData("\n```")]
    [InlineData("")]
    public void Read_KeepsABlockOfCommandsAsItIs(string end)
    {
        var notes = ReleaseNotesReader.Read("v1.0.0", $"## Upgrade Notes\n\n- Run this:\n\n```bash\n# first\n\ndocker compose pull (#1){end}");

        Assert.Equal(
            [Item("Run this:"), new(ReleaseNoteKind.Code, "# first\n\ndocker compose pull (#1)")],
            Assert.Single(notes.Sections).Notes);
    }

    [Fact]
    public void Read_ABlockInASectionLeftOut_StaysOut()
    {
        Assert.Empty(ReleaseNotesReader.Read("v1.0.0", "## Internal\n```\nmake\n```").Sections);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("v0.29.0", "")]
    [InlineData("v0.29.0", "## Features\n\n## Internal\n- One")]
    public void Read_NothingToTell_IsEmpty(string? name, string? body)
    {
        var notes = ReleaseNotesReader.Read(name, body);

        Assert.Null(notes.Title);
        Assert.Empty(notes.Intro);
        Assert.Empty(notes.Sections);
    }

    [Fact]
    public void Read_WindowsLineEndings()
    {
        var notes = ReleaseNotesReader.Read("v1.0.0: One", "## One\r\n\r\nHello\r\n\r\n## Features\r\n- Two (#1)\r\n");

        Assert.Equal(["Hello"], notes.Intro);
        Assert.Equal([Item("Two")], Assert.Single(notes.Sections).Notes);
    }
}
