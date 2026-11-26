using System.Collections.Concurrent;
using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.AI;
using ReviewAssistant.Git;
using ReviewAssistant.Review;
using ReviewAssistant.Tracing;

namespace ReviewAssistant.Tools;

/// <summary>
/// Turns review tools into functions the lead model can call, bound to one split-up diff.
/// The model passes only a part number; the code for that part is supplied here, so the lead's context
/// holds the part list and the findings, never the diff itself.
/// </summary>
public sealed class ReviewToolBinder(IReadOnlyList<DiffPart> parts, int maxParallelCalls, Tracer tracer)
{
    private readonly ConcurrentDictionary<(string Tool, int Part), Lazy<Task<IReadOnlyList<ReviewerOutcome>>>> _calls = new();
    private readonly SemaphoreSlim _gate = new(maxParallelCalls);

    /// <summary>Every completed result, ordered by tool then part. Printed by the workflow straight from the reviewers.</summary>
    public IReadOnlyList<ReviewerOutcome> Results =>
        [.. _calls.OrderBy(c => c.Key.Tool).ThenBy(c => c.Key.Part)
            .Select(c => c.Value.Value)
            .Where(t => t.IsCompletedSuccessfully)
            .SelectMany(t => t.Result)];

    /// <summary>Every raw finding so far, with the ids the agent uses in submit_review.</summary>
    public IReadOnlyList<RawFinding> RawFindings => [.. Results.SelectMany(RawFinding.From)];

    /// <summary>What the agent sees from one reviewer: findings with ids, so it can refer to them in submit_review.</summary>
    private static object LeadView(ReviewerOutcome o) => new
    {
        reviewer = o.Reviewer,
        part = o.Part,
        error = o.Error,
        summary = o.Report?.Summary,
        findings = RawFinding.From(o).Select(r => new
        {
            id = r.Id, severity = r.Finding.Severity, file = r.Finding.File, line = r.Finding.Line, title = r.Finding.Title,
            trigger = r.Finding.Trigger, evidence = r.Finding.Evidence, fix = r.Finding.Fix, inferred = r.Finding.Inferred,
        }),
        not_ours = o.Report?.NotOurs,
    };

    /// <summary>Part numbers each tool has reviewed, to report coverage.</summary>
    public IReadOnlySet<int> PartsReviewedBy(string tool) =>
        _calls.Keys.Where(k => k.Tool == tool).Select(k => k.Part).ToHashSet();

    public List<AITool> Bind(IEnumerable<IReviewTool> tools) =>
        [.. tools.Select(tool => (AITool)AIFunctionFactory.Create(
            async ([Description("Which part of the change to review: a number from the part list, starting at 1.")] int part,
                   CancellationToken cancellationToken) => await CallAsync(tool, part, cancellationToken),
            name: tool.Name,
            description: tool.Description))];

    /// <summary>
    /// Fallback when the lead agent fails (e.g. the provider rejects it): run every tool on every part it hasn't
    /// reviewed yet, directly, so the run still ends with the reviewers' findings (uncurated).
    /// </summary>
    public async Task ReviewRemainingAsync(IEnumerable<IReviewTool> tools, CancellationToken cancellationToken) =>
        await Task.WhenAll(tools.SelectMany(tool => Enumerable.Range(1, parts.Count)
            .Where(part => !_calls.ContainsKey((tool.Name, part)))
            .Select(part => CallAsync(tool, part, cancellationToken))));

    private async Task<string> CallAsync(IReviewTool tool, int part, CancellationToken cancellationToken)
    {
        using var span = tracer.Start("tool", $"{tool.Name}(part={part})");
        if (part < 1 || part > parts.Count)
        {
            span.Fail($"part {part} out of range 1..{parts.Count}");
            return $"Error: part {part} does not exist. Valid parts are 1 to {parts.Count}.";
        }
        span.Set("cached", _calls.ContainsKey((tool.Name, part)));

        // One review per (tool, part): a repeated or concurrent call shares the first result instead of paying again.
        var call = _calls.GetOrAdd((tool.Name, part), _ => new Lazy<Task<IReadOnlyList<ReviewerOutcome>>>(async () =>
        {
            await _gate.WaitAsync(cancellationToken);   // cap model calls in flight (rate limits)
            try { return await tool.ReviewAsync(parts[part - 1], cancellationToken); }
            finally { _gate.Release(); }
        }));
        var outcomes = await call.Value;
        var errors = outcomes.Where(o => o.Error is not null).Select(o => $"{o.Reviewer}: {o.Error}").ToList();
        if (errors.Count > 0) span.Fail(string.Join(" | ", errors));
        span.Set("findings", outcomes.Sum(o => o.Report?.Findings.Count ?? 0));
        return JsonSerializer.Serialize(outcomes.Select(LeadView));
    }
}
