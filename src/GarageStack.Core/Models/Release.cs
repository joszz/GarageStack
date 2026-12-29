using System.Text.Json;
using System.Text.Json.Serialization;
using GarageStack.Core.Helpers;

namespace GarageStack.Core.Models;

/// <summary>A published GarageStack release and what its notes say to someone running it.</summary>
public sealed record Release(ReleaseVersion Version, DateTime PublishedAt, ReleaseNotes Notes);

/// <param name="Title">The release's name without its version ("Zero Chill"), or null when it has none.</param>
/// <param name="Intro">The paragraphs above the first section.</param>
/// <param name="Sections">The sections in the order they were written, without the ones for developers.</param>
public sealed record ReleaseNotes(string? Title, IReadOnlyList<string> Intro, IReadOnlyList<ReleaseSection> Sections);

/// <summary>
/// A part of the notes. Its heading is kept as written for a kind that is not known, and null for the others.
/// </summary>
public sealed record ReleaseSection(ReleaseSectionKind Kind, string? Heading, IReadOnlyList<ReleaseNote> Notes);

/// <summary>One line of a section. Its text keeps Markdown's inline marks (bold, code, links).</summary>
public sealed record ReleaseNote(ReleaseNoteKind Kind, string Text);

/// <summary>What a section of the release notes is about (documentation/RELEASING.md#release-notes).</summary>
[JsonConverter(typeof(ReleaseSectionKindJsonConverter))]
public enum ReleaseSectionKind
{
    /// <summary>What an upgrade asks of someone, or changes for them.</summary>
    Upgrade,
    Features,
    Fixes,
    Security,
    Performance,
    /// <summary>A heading this version does not know, shown as it was written rather than lost.</summary>
    Other,
}

[JsonConverter(typeof(ReleaseNoteKindJsonConverter))]
public enum ReleaseNoteKind
{
    Item,
    /// <summary>An item under the one before it.</summary>
    SubItem,
    /// <summary>A line that groups the items after it.</summary>
    Heading,
    Paragraph,
    /// <summary>A block of commands or configuration, its lines kept.</summary>
    Code,
}

public sealed class ReleaseSectionKindJsonConverter()
    : JsonStringEnumConverter<ReleaseSectionKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

public sealed class ReleaseNoteKindJsonConverter()
    : JsonStringEnumConverter<ReleaseNoteKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);
