namespace ReviewAssistant.Evals;

// Shape of evals/cases.json. Records are C#'s equivalent of Pydantic models / TS types:
// immutable data with value equality, deserialized by System.Text.Json.

public sealed record EvalManifest(int Version, string? Notes, List<EvalCase> Cases);

public sealed record EvalCase(string Id, string File, string Title, EvalSource? Source, List<ExpectedFinding> Expected);

public sealed record EvalSource(string Url, string Title);

public sealed record ExpectedFinding(string Anchor, string Category, string Severity, string Summary, List<string> Keywords);
