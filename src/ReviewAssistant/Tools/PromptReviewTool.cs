using System.Text.Json;
using Microsoft.Extensions.AI;
using ReviewAssistant.Ai;
using ReviewAssistant.Git;
using ReviewAssistant.Prompts;
using ReviewAssistant.Review;

namespace ReviewAssistant.Tools;

/// <summary>
/// Base for review tools that run one prompt from prompts/review/ over one part of a diff, with every configured
/// reviewer. A new review style is a new prompt file plus a few-line subclass (see <see cref="ClaudeBasicReviewTool"/>).
/// </summary>
public abstract class PromptReviewTool(IReadOnlyList<Reviewer> reviewers, PromptLibrary prompts) : IReviewTool
{
    public abstract string Name { get; }
    public abstract string Description { get; }

    /// <summary>Prompt file id, e.g. "review/claude_basic".</summary>
    protected abstract string PromptId { get; }

    public async Task<IReadOnlyList<ReviewerOutcome>> ReviewAsync(DiffPart part, CancellationToken cancellationToken)
    {
        var prompt = prompts.Load(PromptId);
        var text = prompt.Render(new Dictionary<string, string>
        {
            ["baseline"] = part.Changes.Baseline,
            ["part"] = part.Number.ToString(),
            ["parts"] = part.Total.ToString(),
            ["diff"] = DiffFormatter.Format(part.Changes),
        });

        // Reviewers run in parallel and independently: none sees another's output.
        return await Task.WhenAll(reviewers.Select(async reviewer =>
        {
            var (report, error) = await ReviewWithRetryAsync(reviewer, text, cancellationToken);
            return new ReviewerOutcome(reviewer.Name, reviewer.Model, prompt.Id, prompt.Version, part.Number, report, error);
        }));
    }

    /// <summary>
    /// One retry for a reply that's empty or not valid JSON. If the first call ran out of output tokens
    /// (usually spent on thinking), the retry turns reasoning off: repeating the same request would fail the same way.
    /// </summary>
    private static async Task<(ReviewReport? Report, string? Error)> ReviewWithRetryAsync(
        Reviewer reviewer, string text, CancellationToken cancellationToken)
    {
        var first = await ReviewOnceAsync(reviewer, text, reasoning: null, cancellationToken);
        if (first.Report is not null || !first.Retryable)
        {
            return (first.Report, first.Error);
        }

        var reasoning = first.OutOfTokens ? new ReasoningOptions { Effort = ReasoningEffort.None } : null;
        var retry = await ReviewOnceAsync(reviewer, text, reasoning, cancellationToken);
        return (retry.Report, retry.Error is null ? null : $"{retry.Error} (after retry; first attempt: {first.Error})");
    }

    private static async Task<(ReviewReport? Report, string? Error, bool Retryable, bool OutOfTokens)> ReviewOnceAsync(
        Reviewer reviewer, string text, ReasoningOptions? reasoning, CancellationToken cancellationToken)
    {
        try
        {
            // The ReviewReport type is sent as a JSON schema the provider enforces. No tools here, so a reviewer can't recurse.
            // Reasoning null = the reviewer's configured effort (set in ChatClientFactory).
            var response = await reviewer.Client.GetResponseAsync<ReviewReport>(
                text, new ChatOptions { Temperature = 0, Reasoning = reasoning }, useJsonSchemaResponseFormat: true,
                cancellationToken: cancellationToken);

            var outOfTokens = response.FinishReason == ChatFinishReason.Length;
            if (string.IsNullOrWhiteSpace(response.Text))
            {
                return (null, $"the reply was empty (finish reason: {response.FinishReason?.ToString() ?? "unknown"}).", true, outOfTokens);
            }

            // Parse it ourselves (not TryGetResult) so a bad reply produces a useful error.
            ReviewReport? report;
            try
            {
                report = JsonSerializer.Deserialize<ReviewReport>(response.Text);
            }
            catch (JsonException ex)
            {
                var raw = response.Text.Length > 300 ? response.Text[..300] + "..." : response.Text;
                return (null, $"the reply was not valid review JSON ({ex.Message}). It began: {raw}", true, outOfTokens);
            }
            if (report is null)
            {
                return (null, "the reply was empty.", true, outOfTokens);
            }
            if (Validate(report) is { } problem)
            {
                return (null, problem, false, false);
            }

            // The verdict follows from the findings (FINDINGS = any blocker or major), so set it here
            // rather than trusting the model to apply the rule.
            var findings = report.Findings.OrderBy(f => Severity.Rank(f.Severity)).ToList();
            var verdict = findings.Any(f => Severity.IsBlocking(f.Severity)) ? "FINDINGS" : "CLEAN";
            return (report with { Verdict = verdict, Findings = findings }, null, false, false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // One call failing (outage, bad key, timeout) must not sink the other reviewers.
            return (null, ProviderErrors.Describe(ex), false, false);
        }
    }

    /// <summary>Rejects replies that break the output contract instead of passing bad data on.</summary>
    private static string? Validate(ReviewReport report)
    {
        if (report.Verdict is not ("CLEAN" or "FINDINGS"))
        {
            return $"invalid verdict '{report.Verdict}'.";
        }
        if (report.Findings.FirstOrDefault(f => !Severity.All.Contains(f.Severity)) is { } bad)
        {
            return $"invalid severity '{bad.Severity}' on {bad.File}:{bad.Line}.";
        }
        return null;
    }
}
