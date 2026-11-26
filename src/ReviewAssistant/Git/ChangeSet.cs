namespace ReviewAssistant.Git;

// The parsed result of `git diff`: what the reviewer will look at.

/// <summary>All changed C# files between a baseline and the working tree. <see cref="BaselineCommit"/> is the resolved SHA.</summary>
public sealed record ChangeSet(string RepoPath, string Baseline, string BaselineCommit, IReadOnlyList<FileChange> Files);

public enum ChangeKind { Modified, Added, Deleted, Renamed }

/// <summary>One changed file. <see cref="Path"/> is the new path (old path for deletions), relative to the repo root.</summary>
public sealed record FileChange(string Path, string? OldPath, ChangeKind Kind, IReadOnlyList<DiffHunk> Hunks)
{
    public int AddedLines => Hunks.Sum(h => h.Lines.Count(l => l.Kind == LineKind.Added));
    public int RemovedLines => Hunks.Sum(h => h.Lines.Count(l => l.Kind == LineKind.Removed));
}

/// <summary>One "@@ -a,b +c,d @@" block of a unified diff.</summary>
public sealed record DiffHunk(int OldStart, int NewStart, string Header, IReadOnlyList<DiffLine> Lines);

public enum LineKind { Context, Added, Removed }

/// <summary>
/// One diff line. <see cref="NewLine"/> is the 1-based line number in the new file (null for removed lines);
/// <see cref="OldLine"/> is the line number in the baseline (null for added lines). Findings point at NewLine.
/// </summary>
public sealed record DiffLine(LineKind Kind, int? OldLine, int? NewLine, string Text);
