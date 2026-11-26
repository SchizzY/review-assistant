using System.ComponentModel;
using System.Text.Json.Serialization;
using Microsoft.Extensions.AI;
using ReviewAssistant.Review;

namespace ReviewAssistant.Tools;

/// <summary>The agent's decision about one finding it reports.</summary>
public sealed record KeepFinding(
    [property: JsonPropertyName("id"), Description("Id of the finding to report, e.g. \"p2-deepseek-1\".")] string Id,
    [property: JsonPropertyName("duplicates"), Description("Ids of other findings with the same root cause, merged into this one.")] string[]? Duplicates,
    [property: JsonPropertyName("severity"), Description("Only to change the reviewer's severity: blocker, major, minor or nit. Leave empty to keep it.")] string? Severity,
    [property: JsonPropertyName("note"), Description("Optional one-sentence note for the engineer, e.g. why you changed the severity.")] string? Note);

/// <summary>The agent's decision to leave a finding out.</summary>
public sealed record DropFinding(
    [property: JsonPropertyName("id"), Description("Id of the finding to leave out.")] string Id,
    [property: JsonPropertyName("reason"), Description("One sentence: why it is wrong or not worth reporting.")] string Reason);

/// <summary>What the agent submitted, validated against the raw findings.</summary>
public sealed record SubmittedReview(string Summary, IReadOnlyList<KeepFinding> Keep, IReadOnlyList<DropFinding> Drop);

/// <summary>
/// The output tool: the agent ends every review by calling submit_review. It chooses which raw findings to
/// report (merging duplicates, adjusting severity with a note) and which to drop (with a reason), and writes a
/// short summary. It can only refer to findings by id, so the artifact is built from what reviewers really
/// reported. Invalid submissions are rejected with the reason, so the agent can fix them and call again.
/// </summary>
public sealed class SubmitReviewTool(Func<IReadOnlyList<RawFinding>> findings)
{
    public const string Name = "submit_review";
    public const int MaxSummaryChars = 600;

    public SubmittedReview? Submitted { get; private set; }

    public AITool AsAITool() => AIFunctionFactory.Create(Submit, name: Name, description:
        "Submit the final review. Call once, after every part has been reviewed. Every finding id returned by the " +
        "review tools must appear exactly once: as a kept finding, as a duplicate of a kept finding, or as a dropped finding.");

    private string Submit(
        [Description("Two or three plain sentences for engineers skimming the review: the overall state of the change and the main risk. No lists, no file paths.")]
        string summary,
        [Description("Findings to report.")] KeepFinding[] keep,
        [Description("Findings to leave out, each with a reason. Empty if none.")] DropFinding[]? drop)
    {
        drop ??= [];
        var known = findings().Select(f => f.Id).ToHashSet();
        var problems = new List<string>();

        if (string.IsNullOrWhiteSpace(summary)) problems.Add("summary is empty");
        else if (summary.Length > MaxSummaryChars) problems.Add($"summary is {summary.Length} characters; keep it under {MaxSummaryChars}");

        var used = keep.SelectMany(k => new[] { k.Id }.Concat(k.Duplicates ?? [])).Concat(drop.Select(d => d.Id)).ToList();
        var unknown = used.Where(id => !known.Contains(id)).Distinct().ToList();
        var repeated = used.GroupBy(id => id).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        var missing = known.Except(used).ToList();
        if (unknown.Count > 0) problems.Add($"unknown ids: {string.Join(", ", unknown)}");
        if (repeated.Count > 0) problems.Add($"ids used more than once: {string.Join(", ", repeated)}");
        if (missing.Count > 0) problems.Add($"ids not accounted for (keep, merge or drop each): {string.Join(", ", missing)}");

        var badSeverity = keep.Where(k => !string.IsNullOrEmpty(k.Severity) && !Severity.All.Contains(k.Severity)).Select(k => k.Severity);
        if (badSeverity.Any()) problems.Add($"invalid severity: {string.Join(", ", badSeverity)} (use blocker, major, minor or nit)");
        if (drop.Any(d => string.IsNullOrWhiteSpace(d.Reason))) problems.Add("every dropped finding needs a reason");

        if (problems.Count > 0)
        {
            return $"Rejected: {string.Join("; ", problems)}. Fix these and call {Name} again.";
        }

        Submitted = new SubmittedReview(summary.Trim(), keep, drop);

        // Accepted: stop the tool loop here, so no extra model call is spent on a closing message.
        if (FunctionInvokingChatClient.CurrentContext is { } context) context.Terminate = true;
        return $"Accepted: {keep.Length} finding(s) reported, {drop.Length} dropped.";
    }
}
