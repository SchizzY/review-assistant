using ReviewAssistant.Ai;
using ReviewAssistant.Prompts;

namespace ReviewAssistant.Tools;

/// <summary>Single-pass review using prompts/review/claude_basic.md.</summary>
public sealed class ClaudeBasicReviewTool(IReadOnlyList<Reviewer> reviewers, PromptLibrary prompts)
    : PromptReviewTool(reviewers, prompts)
{
    public override string Name => "claude_basic";

    public override string Description =>
        "Basic single-pass code review of one part of the change: correctness, concurrency, security, resource " +
        "and error-handling bugs on the changed lines. Runs every configured reviewer model and returns their " +
        "verdicts and findings (severity, file:line, trigger, evidence, fix) as JSON.";

    protected override string PromptId => "review/claude_basic";
}
