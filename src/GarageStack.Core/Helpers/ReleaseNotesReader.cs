using System.Text.RegularExpressions;
using GarageStack.Core.Models;

namespace GarageStack.Core.Helpers;

/// <summary>
/// Reads a release's notes, written in Markdown under the headings of
/// documentation/RELEASING.md#release-notes, into what matters to someone running GarageStack. The
/// sections for developers (documentation, internal changes, dependencies), the tagline, the compare
/// link and the pull request numbers are left out; they stay on GitHub. A heading that is not known
/// is kept as it is written, so a new one shows up instead of vanishing, and a warning box is an
/// upgrade note wherever it stands.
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
        private enum Quote { None, LeftOut, Box }

        private readonly Section _intro = new(ReleaseSectionKind.Other, null, 1);
        private readonly List<Section> _sections = [];
        private string _title;
        // Null while in a section that is left out.
        private Section? _current;
        // The level of the heading that is left out, as long as the text is under it.
        private int? _leftOutLevel;
        private Quote _quote;
        // Where the text goes on once a box has ended.
        private Section? _afterBox;
        private List<string>? _code;
        private int _codeIndent;

        public Reading(string title)
        {
            _title = title;
            _current = _intro;
        }

        public void Add(string line)
        {
            var quoted = line.TrimStart().StartsWith('>') && (_code is null || _quote != Quote.None);
            if (quoted) line = Unquote(line);
            else if (_quote != Quote.None) EndQuote();

            if (quoted && _quote == Quote.None)
            {
                StartQuote(line);
                if (_quote == Quote.Box) return;
            }
            if (_quote == Quote.LeftOut) return;

            AddText(line);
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

        private void StartQuote(string text)
        {
            if (BoxLine().Match(text.Trim()) is not { Success: true } box)
            {
                // Under the title it is the tagline; anywhere else it says something.
                _quote = _current is null || _current == _intro ? Quote.LeftOut : Quote.None;
                return;
            }

            _quote = Quote.Box;
            _afterBox = _current;
            // What must be read before an upgrade is one of its notes, wherever the box stands. A
            // note or a tip belongs to the text around it.
            if (box.Groups[1].Value.ToUpperInvariant() is "IMPORTANT" or "WARNING" or "CAUTION")
                _current = Open(ReleaseSectionKind.Upgrade, null, 2);
            _current?.Break();
        }

        private void EndQuote()
        {
            EndCode();
            if (_quote == Quote.Box)
            {
                _current?.Break();
                _current = _afterBox;
            }
            _quote = Quote.None;
        }

        private void AddText(string line)
        {
            var text = line.Trim();

            if (text.StartsWith("```", StringComparison.Ordinal))
            {
                if (_code is null)
                {
                    _code = [];
                    _codeIndent = line.Length - line.TrimStart().Length;
                }
                else EndCode();
                return;
            }
            if (_code is not null)
            {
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

            if (_quote == Quote.Box)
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

        // One section of each kind: a box above the upgrade notes and the notes themselves are one.
        private Section Open(ReleaseSectionKind kind, string? heading, int level)
        {
            var section = kind == ReleaseSectionKind.Other ? null : _sections.Find(s => s.Kind == kind);
            if (section is null)
            {
                section = new Section(kind, heading, level);
                _sections.Add(section);
            }
            section.Break();
            return section;
        }

        private void EndCode()
        {
            if (_code is { Count: > 0 } lines) _current?.Add(ReleaseNoteKind.Code, string.Join('\n', lines));
            _code = null;
        }
    }

    private sealed class Section(ReleaseSectionKind kind, string? heading, int level)
    {
        private readonly List<ReleaseNote> _notes = [];
        // Whether the next line of text belongs to the last note, or an empty line ended it.
        private bool _open;

        public ReleaseSectionKind Kind => kind;

        public string? Heading => heading;

        public int Level => level;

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
