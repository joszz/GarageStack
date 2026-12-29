using System.Text.RegularExpressions;
using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>
/// Reads a release's notes, written in Markdown under the headings of
/// documentation/RELEASING.md#release-notes, into what matters to someone running GarageStack. The
/// sections for developers (documentation, internal changes, dependencies), the tagline, the compare
/// link and the pull request numbers are left out; they stay on GitHub. Only what is known to be for
/// developers goes: a heading that is not known is kept as it is written, so a new one shows up instead
/// of vanishing, a smaller heading never takes anything out of the section it stands in, and a warning
/// box is an upgrade note wherever it stands.
/// </summary>
public static partial class ReleaseNotesReader
{
    private static readonly Dictionary<string, ReleaseSectionKind> Shown = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Features"] = ReleaseSectionKind.Features,
        ["New features"] = ReleaseSectionKind.Features,
        ["Bug Fixes"] = ReleaseSectionKind.Fixes,
        ["Security"] = ReleaseSectionKind.Security,
        ["Performance"] = ReleaseSectionKind.Performance,
    };

    private static readonly HashSet<string> LeftOut = new(StringComparer.OrdinalIgnoreCase)
    {
        "Documentation", "Internal", "Dependencies", "Full Changelog",
    };

    [GeneratedRegex(@"^(#{1,6})\s+(.+?)\s*#*$")]
    private static partial Regex HeadingLine();

    [GeneratedRegex(@"^(\s*)[-*+]\s+(.+)$")]
    private static partial Regex ItemLine();

    [GeneratedRegex(@"^\d+[.)]\s")]
    private static partial Regex StepLine();

    // A line that is bold from end to end groups the items under it.
    [GeneratedRegex(@"^\*\*([^*]+)\*\*:?$")]
    private static partial Regex BoldLine();

    // GitHub's boxes: "> [!CAUTION]", with the rest of the quote as its text.
    [GeneratedRegex(@"^\[!([A-Za-z]+)\]$")]
    private static partial Regex BoxLine();

    // The tagline is a quote in italics from end to end.
    [GeneratedRegex(@"^(?:\*[^*]+\*|_[^_]+_)$")]
    private static partial Regex ItalicLine();

    // The start of a block of commands. With more backticks after them it is a line of text.
    [GeneratedRegex(@"^(`{3,}|~{3,})[^`]*$")]
    private static partial Regex FenceLine();

    // "(#980)", "(#988, #989)", "(#861 to #864)", "(#681, closes #680)" or "(#774, by @someone)" at
    // the end: where a change came from, which only a developer looks up.
    [GeneratedRegex(@"\s*\(#\d+(?:(?:,\s*(?:(?:closes|fixes|by)\s+)?|\s*-\s*|\s+to\s+)[#@][\w-]+)*\)(?=\.?$)")]
    private static partial Regex PullRequests();

    [GeneratedRegex(@"^v?\d+\.\d+\.\d+\S*?(?::\s*|\s+-\s+|\s+|$)")]
    private static partial Regex VersionPrefix();

    /// <param name="name">The release's name on GitHub: "v0.45.1: Zero Chill", or only its version.</param>
    /// <param name="body">Its notes, in Markdown.</param>
    public static ReleaseNotes Read(string? name, string? body)
    {
        var reading = new Reading(VersionPrefix().Replace(name?.Trim() ?? string.Empty, string.Empty).Trim());
        foreach (var line in (body ?? string.Empty).ReplaceLineEndings("\n").Split('\n'))
            reading.Add(line);
        return reading.Finish();
    }

    private sealed class Reading
    {
        private readonly Section _intro = new(ReleaseSectionKind.Other, null);
        private readonly List<Section> _sections = [];
        private string _title;
        // Null while in a section that is left out.
        private Section? _current;
        // The level of the heading that is left out, as long as the text is under it.
        private int? _leftOutLevel;
        private bool _inQuote;
        private bool _inBox;
        // Where the text goes on once a box has ended.
        private Section? _afterBox;
        private List<string>? _code;
        private string _fence = string.Empty;
        private int _codeIndent;

        public Reading(string title)
        {
            _title = title;
            _current = _intro;
        }

        public void Add(string line)
        {
            // In a block of commands a ">" is part of them, unless the block itself stands in a quote.
            if (!line.TrimStart().StartsWith('>') || (_code is not null && !_inQuote))
            {
                if (_inQuote) EndQuote();
                AddText(line);
                return;
            }

            _inQuote = true;
            line = Unquote(line);
            if (_inBox) AddText(line);
            else if (BoxLine().Match(line.Trim()) is { Success: true } box) StartBox(box.Groups[1].Value);
            else if (!IsLeftOut(line.Trim())) AddText(line);
        }

        public ReleaseNotes Finish()
        {
            EndCode();
            return new ReleaseNotes(
                _title.Length > 0 ? _title : null,
                [.. _intro.Finish().Select(note => note.Text)],
                [.. _sections
                    .Select(section => new ReleaseSection(section.Kind, section.Heading, section.Finish()))
                    .Where(section => section.Notes.Count > 0)]);
        }

        private static string Unquote(string line)
        {
            var text = line.TrimStart()[1..];
            return text.StartsWith(' ') ? text[1..] : text;
        }

        // A quoted line goes with the section it stands in, and above the sections only when it is the
        // tagline: any other quote there says something.
        private bool IsLeftOut(string quotedText) =>
            _current is null || (_current == _intro && ItalicLine().IsMatch(quotedText));

        private void StartBox(string kind)
        {
            _inBox = true;
            _afterBox = _current;
            // What must be read before an upgrade is one of its notes, wherever the box stands. A
            // note or a tip belongs to the text around it.
            if (kind.ToUpperInvariant() is "IMPORTANT" or "WARNING" or "CAUTION")
                _current = Open(ReleaseSectionKind.Upgrade, null, null);
            _current?.Break();
        }

        private void EndQuote()
        {
            EndCode();
            if (_inBox)
            {
                _current?.Break();
                _current = _afterBox;
            }
            _inBox = _inQuote = false;
        }

        private void AddText(string line)
        {
            var text = line.Trim();

            if (_code is null && FenceLine().Match(text) is { Success: true } fence)
            {
                _code = [];
                _fence = fence.Groups[1].Value;
                _codeIndent = line.Length - line.TrimStart().Length;
                return;
            }
            if (_code is not null)
            {
                if (text.StartsWith(_fence, StringComparison.Ordinal) && text.All(c => c == _fence[0]))
                {
                    EndCode();
                    return;
                }
                // As far to the left as the block itself, which may stand under an item.
                var indent = Math.Min(_codeIndent, line.Length - line.TrimStart().Length);
                _code.Add(line[indent..].TrimEnd());
                return;
            }

            if (HeadingLine().Match(text) is { Success: true } heading)
                AddHeading(heading.Groups[1].Length, heading.Groups[2].Value);
            else
                _current?.AddLine(line, text);
        }

        private void AddHeading(int level, string heading)
        {
            // Now and then dressed up: "Upgrade Notes: Docker Compose users, read this first".
            ReleaseSectionKind? kind = heading.Contains("Upgrade Notes", StringComparison.OrdinalIgnoreCase)
                ? ReleaseSectionKind.Upgrade
                : Shown.TryGetValue(heading, out var shown) ? shown : null;
            var leftOut = LeftOut.Contains(heading);
            // Under a section that is shown a smaller heading only divides it, whatever it says: what
            // stands under "Dependencies" in the Upgrade Notes is an upgrade note too.
            var divides = _current is { Kind: not ReleaseSectionKind.Other } section && level > section.Level
                && (kind != ReleaseSectionKind.Upgrade || section.Kind == ReleaseSectionKind.Upgrade);

            if (_inQuote || divides)
                _current?.Add(ReleaseNoteKind.Heading, heading);
            else if (kind is { } known)
            {
                _current = Open(known, null, level);
                _leftOutLevel = null;
            }
            else if (leftOut)
            {
                _current = null;
                _leftOutLevel = level;
            }
            // The notes open with the release's own title, above a word about it. Its name may lack one.
            else if (_sections.Count == 0 && _current == _intro
                && (_title.Length == 0 || heading.Equals(_title, StringComparison.OrdinalIgnoreCase)))
                _title = heading;
            // A smaller heading divides the section it stands in, and stays out with one that does.
            else if (_current is null ? level > _leftOutLevel : _current != _intro && level > _current.Level)
                _current?.Add(ReleaseNoteKind.Heading, heading);
            else
            {
                _current = Open(ReleaseSectionKind.Other, heading, level);
                _leftOutLevel = null;
            }
        }

        // One section of each kind: a box above the upgrade notes and the notes themselves are one. A
        // box has no level of its own.
        private Section Open(ReleaseSectionKind kind, string? heading, int? level)
        {
            var section = kind == ReleaseSectionKind.Other ? null : _sections.Find(s => s.Kind == kind);
            if (section is null)
            {
                section = new Section(kind, heading);
                _sections.Add(section);
            }
            section.Level = level ?? section.Level;
            section.Break();
            return section;
        }

        private void EndCode()
        {
            if (_code is { Count: > 0 } lines) _current?.Add(ReleaseNoteKind.Code, string.Join('\n', lines));
            _code = null;
        }
    }

    private sealed class Section(ReleaseSectionKind kind, string? heading)
    {
        private readonly List<ReleaseNote> _notes = [];
        // Whether the next line of text belongs to the last note, or an empty line ended it.
        private bool _open;

        public ReleaseSectionKind Kind => kind;

        public string? Heading => heading;

        /// <summary>The level of the heading it was last opened by.</summary>
        public int Level { get; set; }

        public void Break() => _open = false;

        public void Add(ReleaseNoteKind note, string text)
        {
            _notes.Add(new ReleaseNote(note, text));
            _open = note is not (ReleaseNoteKind.Code or ReleaseNoteKind.Heading);
        }

        public void AddLine(string line, string text)
        {
            if (text.Length == 0)
            {
                Break();
                return;
            }

            // A picture, and the link that compares two tags.
            if (text.StartsWith("![", StringComparison.Ordinal)
                || text.StartsWith("**Full Changelog**", StringComparison.OrdinalIgnoreCase))
                return;

            if (ItemLine().Match(line) is { Success: true } item)
            {
                var nested = item.Groups[1].Length >= 2 && _notes.Count > 0;
                Add(nested ? ReleaseNoteKind.SubItem : ReleaseNoteKind.Item, item.Groups[2].Value.Trim());
            }
            else if (BoldLine().Match(text) is { Success: true } bold)
                Add(ReleaseNoteKind.Heading, bold.Groups[1].Value);
            // A numbered step is a line of its own that keeps its number, for text that refers to it.
            else if (_open && !StepLine().IsMatch(text))
                _notes[^1] = _notes[^1] with { Text = $"{_notes[^1].Text} {text}" };
            else
                Add(ReleaseNoteKind.Paragraph, text);
        }

        public IReadOnlyList<ReleaseNote> Finish() =>
        [
            .. _notes.Select(note => note.Kind == ReleaseNoteKind.Code
                ? note
                : note with { Text = PullRequests().Replace(note.Text, string.Empty) }),
        ];
    }
}
