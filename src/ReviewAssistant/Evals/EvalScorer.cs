using ReviewAssistant.Review;

namespace ReviewAssistant.Evals;

/// <summary>How one reviewer did on one case.</summary>
public sealed record CaseScore(
    string CaseId,
    string Reviewer,
    bool IsClean,
    int Expected,
    int Matched,
    int SeverityExact,
    int FalsePositives,   // any finding on a clean control, plus findings on known false-positive (trap) lines
    int TrapHits,
    int Extra,            // unmatched findings on a bug case that aren't traps: may be real issues, triage them
    string? Error,
    IReadOnlyList<string> Notes,
    IReadOnlyList<ReviewFinding> Findings);

/// <summary>
/// Scores a reviewer's findings against a case's expected findings. A finding matches an expected finding
/// when it points within <see cref="LineTolerance"/> lines of its line or one of its also_at lines
/// (the file is the case's only file).
/// Each finding can match at most one expected finding.
/// </summary>
public static class EvalScorer
{
    public const int LineTolerance = 2;

    public static CaseScore Score(ResolvedCase rc, ReviewerOutcome outcome)
    {
        var findings = outcome.Report?.Findings ?? [];
        var unused = findings.ToList();
        var notes = new List<string>();
        int matched = 0, severityExact = 0;

        foreach (var (expected, line, alsoAt) in rc.Expected)
        {
            var accepted = alsoAt.Prepend(line).ToList();
            int Distance(ReviewFinding f) => accepted.Min(l => Math.Abs(f.Line - l));
            var hit = unused
                .Where(f => Distance(f) <= LineTolerance)
                .OrderBy(Distance)
                .FirstOrDefault();
            if (hit is null)
            {
                notes.Add($"missed line {line} ({expected.Severity}): {expected.Summary}");
                continue;
            }
            unused.Remove(hit);
            matched++;
            if (hit.Severity == expected.Severity) severityExact++;
            else notes.Add($"line {line}: severity {hit.Severity}, expected {expected.Severity}");
        }

        // Traps use a tighter window (±1) than expected findings (±LineTolerance) on purpose: a trap marks one known
        // false-positive line, and a wider window could swallow a real finding a couple of lines away.
        var trapHits = unused.Where(f => rc.Traps.Any(t => Math.Abs(f.Line - t.Line) <= 1)).ToList();
        foreach (var f in trapHits) notes.Add($"known false positive at line {f.Line}: {f.Title}");

        // Filter by reference, not Except(): findings are records with value equality, and Except() is a set
        // operation, so two identical findings would collapse into one and undercount false positives/extras.
        var trapSet = trapHits.ToHashSet(ReferenceEqualityComparer.Instance);
        var rest = unused.Where(f => !trapSet.Contains(f)).ToList();
        if (rc.IsClean)
        {
            foreach (var f in rest) notes.Add($"false positive on clean control, line {f.Line} ({f.Severity}): {f.Title}");
        }
        else
        {
            foreach (var f in rest) notes.Add($"extra at line {f.Line} ({f.Severity}): {f.Title}");
        }

        return new CaseScore(rc.Case.Id, outcome.Reviewer, rc.IsClean, rc.Expected.Count, matched, severityExact,
            FalsePositives: trapHits.Count + (rc.IsClean ? rest.Count : 0),
            TrapHits: trapHits.Count,
            Extra: rc.IsClean ? 0 : rest.Count,
            outcome.Error, notes, findings);
    }
}
