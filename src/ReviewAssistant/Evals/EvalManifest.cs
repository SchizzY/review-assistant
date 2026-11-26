namespace ReviewAssistant.Evals;

// Shape of evals/cases.json. Records are C#'s equivalent of Pydantic models / TS types:
// immutable data with value equality, deserialized by System.Text.Json.

public sealed record EvalManifest(int Version, string? Notes, List<EvalCase> Cases);

public sealed record EvalCase(string Id, string File, string Title, EvalSource? Source, List<ExpectedFinding> Expected, List<EvalTrap>? Traps);

public sealed record EvalSource(string Url, string Title);

/// <summary><see cref="AlsoAt"/>: anchors of other lines where the same root cause is correctly reported (e.g. the loop vs the write).</summary>
public sealed record ExpectedFinding(string Anchor, string Category, string Severity, string Summary, List<string> Keywords, List<string>? AlsoAt);

/// <summary>A line a reviewer has falsely flagged before. A finding there counts as a known false positive.</summary>
public sealed record EvalTrap(string Anchor, string Note);
