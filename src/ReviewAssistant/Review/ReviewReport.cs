using System.Text.Json.Serialization;

namespace ReviewAssistant.Review;

// The JSON a review prompt must return (see "Output contract" in prompts/review/claude_basic.md).
// [JsonPropertyName] pins the wire names, and the same types generate the JSON schema sent to the model.

public sealed record ReviewReport(
    [property: JsonPropertyName("verdict")] string Verdict,
    [property: JsonPropertyName("summary")] string Summary,
    [property: JsonPropertyName("findings")] List<ReviewFinding> Findings,
    [property: JsonPropertyName("not_ours")] List<NotOursNote> NotOurs,
    [property: JsonPropertyName("checked")] List<string> Checked);

public sealed record ReviewFinding(
    [property: JsonPropertyName("severity")] string Severity,
    [property: JsonPropertyName("file")] string File,
    [property: JsonPropertyName("line")] int Line,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("trigger")] string Trigger,
    [property: JsonPropertyName("evidence")] string Evidence,
    [property: JsonPropertyName("fix")] string Fix,
    [property: JsonPropertyName("inferred")] bool Inferred);

public sealed record NotOursNote(
    [property: JsonPropertyName("file")] string File,
    [property: JsonPropertyName("line")] int Line,
    [property: JsonPropertyName("note")] string Note);

/// <summary>One reviewer's result on one part of the diff: a report, or the error that stopped it.</summary>
public sealed record ReviewerOutcome(string Reviewer, string Model, string PromptId, int PromptVersion, int Part, ReviewReport? Report, string? Error);

public static class Severity
{
    public static readonly string[] All = ["blocker", "major", "minor", "nit"];

    /// <summary>Only these make the verdict FINDINGS (superagent's precision bar).</summary>
    public static bool IsBlocking(string severity) => severity is "blocker" or "major";

    /// <summary>
    /// Whether a finding fails the review gate: a blocker or major the reviewer could show from the diff.
    /// Inferred findings (they depend on code the reviewer couldn't see) never block; they are listed to verify
    /// (superagent rule: an inferred finding never triggers work on its own).
    /// </summary>
    public static bool Blocks(string severity, bool inferred) => IsBlocking(severity) && !inferred;

    public static int Rank(string severity) => Array.IndexOf(All, severity) is var i and >= 0 ? i : All.Length;
}
