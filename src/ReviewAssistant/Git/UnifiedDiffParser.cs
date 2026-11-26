using System.Text.RegularExpressions;

namespace ReviewAssistant.Git;

/// <summary>
/// Parses `git diff` unified output into <see cref="FileChange"/>s.
/// Format reference: https://git-scm.com/docs/diff-format#generate_patch_text_with_p
/// </summary>
public static partial class UnifiedDiffParser
{
    [GeneratedRegex(@"^@@ -(?<old>\d+)(?:,\d+)? \+(?<new>\d+)(?:,\d+)? @@")]
    private static partial Regex HunkHeader();

    public static IReadOnlyList<FileChange> Parse(string diff)
    {
        var files = new List<FileChange>();
        FileBuilder? file = null;
        HunkBuilder? hunk = null;

        foreach (var line in diff.ReplaceLineEndings("\n").Split('\n'))
        {
            if (line.StartsWith("diff --git ", StringComparison.Ordinal))
            {
                Flush();
                file = new FileBuilder();
                continue;
            }
            if (file is null)
            {
                continue;
            }

            if (hunk is null)
            {
                // File header lines, before the first hunk.
                if (line.StartsWith("--- ", StringComparison.Ordinal)) file.OldPath = StripPrefix(line[4..]);
                else if (line.StartsWith("+++ ", StringComparison.Ordinal)) file.NewPath = StripPrefix(line[4..]);
                else if (line.StartsWith("rename from ", StringComparison.Ordinal)) { file.Renamed = true; file.OldPath = Unquote(line[12..]); }
                else if (line.StartsWith("rename to ", StringComparison.Ordinal)) file.NewPath = Unquote(line[10..]);
            }

            var header = HunkHeader().Match(line);
            if (header.Success)
            {
                file.CloseHunk(hunk);
                hunk = new HunkBuilder(int.Parse(header.Groups["old"].Value), int.Parse(header.Groups["new"].Value), line);
                continue;
            }

            if (hunk is null || line.Length == 0)
            {
                continue;
            }

            switch (line[0])
            {
                case '+': hunk.Add(LineKind.Added, line[1..]); break;
                case '-': hunk.Add(LineKind.Removed, line[1..]); break;
                case ' ': hunk.Add(LineKind.Context, line[1..]); break;
                // '\' = "\ No newline at end of file": metadata, not content.
            }
        }

        Flush();
        return files;

        void Flush()
        {
            if (file is null) return;
            file.CloseHunk(hunk);
            if (file.Build() is { } built) files.Add(built);
            file = null;
            hunk = null;
        }
    }

    /// <summary>"a/src/X.cs" -> "src/X.cs"; "/dev/null" -> null. Handles git's quoting of unusual names
    /// and the tab git appends after names that contain spaces.</summary>
    private static string? StripPrefix(string path)
    {
        path = Unquote(path.TrimEnd('	'));
        if (path == "/dev/null") return null;
        return path.Length > 2 && path[1] == '/' && path[0] is 'a' or 'b' ? path[2..] : path;
    }

    private static string Unquote(string path) =>
        path.Length >= 2 && path[0] == '"' && path[^1] == '"'
            ? Regex.Unescape(path[1..^1])
            : path;

    private sealed class FileBuilder
    {
        public string? OldPath;
        public string? NewPath;
        public bool Renamed;
        private readonly List<DiffHunk> _hunks = [];

        public void CloseHunk(HunkBuilder? hunk)
        {
            if (hunk is not null) _hunks.Add(hunk.Build());
        }

        public FileChange? Build()
        {
            // Binary files and mode-only changes have no paths/hunks worth reviewing.
            if (OldPath is null && NewPath is null) return null;

            var kind = NewPath is null ? ChangeKind.Deleted
                : OldPath is null ? ChangeKind.Added
                : Renamed ? ChangeKind.Renamed
                : ChangeKind.Modified;
            return new FileChange(NewPath ?? OldPath!, kind == ChangeKind.Renamed ? OldPath : null, kind, _hunks);
        }
    }

    private sealed class HunkBuilder(int oldStart, int newStart, string header)
    {
        private readonly List<DiffLine> _lines = [];
        private readonly int _oldStart = oldStart;
        private readonly int _newStart = newStart;
        private int _old = oldStart;
        private int _new = newStart;

        public void Add(LineKind kind, string text)
        {
            _lines.Add(kind switch
            {
                LineKind.Added => new DiffLine(kind, null, _new++, text),
                LineKind.Removed => new DiffLine(kind, _old++, null, text),
                _ => new DiffLine(kind, _old++, _new++, text),
            });
        }

        public DiffHunk Build() => new(_oldStart, _newStart, header, _lines);
    }
}
