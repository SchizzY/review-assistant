namespace ReviewAssistant.Git;

/// <summary>One chunk of a change: part <see cref="Number"/> of <see cref="Total"/> (1-based).</summary>
public sealed record DiffPart(ChangeSet Changes, int Number, int Total)
{
    /// <summary>One line for the lead model: the part's files and sizes, without any code.</summary>
    public string Describe() =>
        $"Part {Number} of {Total}: " + string.Join(", ", Changes.Files
            .GroupBy(f => f.Path)
            .Select(g => $"{g.Key} ({g.First().Kind}, +{g.Sum(f => f.AddedLines)} -{g.Sum(f => f.RemovedLines)})"));
}

/// <summary>
/// Splits a change into chunks small enough for one model call, so a big diff never overflows the context window.
/// Whole files are packed together while they fit; a file too big for one chunk is split by hunk, and a hunk too
/// big for one chunk is split into slices of lines. Every line keeps its real line number, so findings still
/// point at the right place in the file.
/// </summary>
public static class DiffChunker
{
    public static IReadOnlyList<DiffPart> Split(ChangeSet changes, int maxChars)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxChars, 1);

        var pieces = changes.Files.SelectMany(f => SplitFile(f, maxChars));
        var chunks = Pack(pieces, FileSize, maxChars).ToList();
        return [.. chunks.Select((files, i) => new DiffPart(changes with { Files = files }, i + 1, chunks.Count))];
    }

    private static IEnumerable<FileChange> SplitFile(FileChange file, int maxChars)
    {
        if (FileSize(file) <= maxChars)
        {
            return [file];
        }
        var hunks = file.Hunks.SelectMany(h => SplitHunk(h, maxChars));
        return Pack(hunks, HunkSize, maxChars).Select(part => file with { Hunks = part });
    }

    private static IEnumerable<DiffHunk> SplitHunk(DiffHunk hunk, int maxChars)
    {
        if (HunkSize(hunk) <= maxChars)
        {
            yield return hunk;
            yield break;
        }

        var slices = Pack(hunk.Lines, LineSize, maxChars).ToList();
        for (var i = 0; i < slices.Count; i++)
        {
            var first = slices[i][0];
            yield return new DiffHunk(
                first.OldLine ?? hunk.OldStart,
                first.NewLine ?? hunk.NewStart,
                $"{hunk.Header} (part {i + 1} of {slices.Count})",
                slices[i]);
        }
    }

    /// <summary>Greedy packing in order: start a new group when the next item would push it over the budget.</summary>
    private static IEnumerable<List<T>> Pack<T>(IEnumerable<T> items, Func<T, int> size, int maxChars)
    {
        var group = new List<T>();
        var total = 0;
        foreach (var item in items)
        {
            var s = size(item);
            if (group.Count > 0 && total + s > maxChars)
            {
                yield return group;
                group = [];
                total = 0;
            }
            group.Add(item);
            total += s;
        }
        if (group.Count > 0)
        {
            yield return group;
        }
    }

    // Sizes approximate the characters DiffFormatter writes (line number and marker columns plus text).
    private static int LineSize(DiffLine line) => line.Text.Length + 9;
    private static int HunkSize(DiffHunk hunk) => hunk.Header.Length + 1 + hunk.Lines.Sum(LineSize);
    private static int FileSize(FileChange file) => file.Path.Length + 40 + file.Hunks.Sum(HunkSize);
}
