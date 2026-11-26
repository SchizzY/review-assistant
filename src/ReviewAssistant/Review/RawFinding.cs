namespace ReviewAssistant.Review;

/// <summary>
/// A finding exactly as one reviewer reported it, with a stable id ("p2-deepseek-1" = part 2, reviewer
/// "deepseek", first finding). The lead agent refers to findings by id when it submits the review,
/// so it can keep, merge or drop them but never rewrite or invent them.
/// </summary>
public sealed record RawFinding(string Id, ReviewerOutcome Source, ReviewFinding Finding)
{
    public static IEnumerable<RawFinding> From(ReviewerOutcome outcome) =>
        (outcome.Report?.Findings ?? []).Select((f, i) => new RawFinding($"p{outcome.Part}-{outcome.Reviewer}-{i + 1}", outcome, f));
}
