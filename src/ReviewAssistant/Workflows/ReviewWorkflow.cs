using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using ReviewAssistant.Ai;
using ReviewAssistant.Git;
using ReviewAssistant.Prompts;
using ReviewAssistant.Review;
using ReviewAssistant.Tools;
using ReviewAssistant.Tracing;

namespace ReviewAssistant.Workflows;

/// <summary>
/// Reviews the changed C# code since a baseline.
/// 1. Reads the diff and splits it into parts that each fit one model call.
/// 2. Gives the lead review agent (prompts/agents/review_agent.md) the part list and the review tools, nothing else.
/// 3. The agent calls a review tool per part; the tools run the reviewers on that part's code.
/// 4. The agent calls submit_review (the output tool) to keep, merge or drop findings by id and write a short summary.
/// 5. Writes summary.md (for engineers) and review.json (for automation) to --Output, default results/&lt;run-id&gt;/.
/// Usage: dotnet run --project src/ReviewAssistant -- --Workflow review --Repo &lt;path&gt; --Base &lt;revision&gt; [--Output &lt;dir&gt;]
/// Exit codes: 0 looks_good or needs_verification (only inferred blockers/majors), 3 needs_changes (a blocker or
/// major shown from the diff), 1 incomplete or error.
/// </summary>
public sealed class ReviewWorkflow(
    IConfiguration config, IReadOnlyList<Reviewer> reviewers, IEnumerable<IReviewTool> reviewTools, PromptLibrary prompts, Tracer tracer) : IWorkflow
{
    // Limits, overridable with --Review:<Name> <value> or a "Review" section in appsettings.json.
    /// <summary>Cost guard: largest whole diff (characters) reviewed at all.</summary>
    private int MaxDiffChars => config.GetValue("Review:MaxDiffChars", 400_000);
    /// <summary>Largest part per model call. ~16k chars is roughly 4-5k tokens of input, leaving the model room to think and answer, well inside any context window.</summary>
    private int MaxChunkChars => config.GetValue("Review:MaxChunkChars", 16_000);
    /// <summary>Review tool calls in flight at once, to stay under provider rate limits.</summary>
    private int MaxParallelCalls => config.GetValue("Review:MaxParallelCalls", 4);

    public Task<int> RunAsync(CancellationToken cancellationToken) =>
        ReviewAsync(ReviewTarget.FromConfig(config), cancellationToken);

    /// <summary>Reviews an explicit target (used by the demo workflow, which builds its own sample repo).</summary>
    public async Task<int> ReviewAsync(ReviewTarget target, CancellationToken cancellationToken)
    {
        // State machine: read-diff -> split -> review -> report -> done (any state can end in failed).
        try
        {
            var exitCode = await RunStatesAsync(target, cancellationToken);
            tracer.State(exitCode == 1 ? "failed" : "done");
            return exitCode;
        }
        catch
        {
            tracer.State("failed");
            throw;
        }
    }

    private async Task<int> RunStatesAsync(ReviewTarget target, CancellationToken cancellationToken)
    {
        tracer.State("read-diff");
        ChangeSet diff;
        using (var git = tracer.Start("git", $"diff {target.Baseline}"))
        {
            diff = await GitDiffReader.ReadAsync(target.Repo, target.Baseline, target.Exclude, cancellationToken);
            git.Set("files", diff.Files.Count);
            git.Set("chars", DiffFormatter.Size(diff));
        }
        Console.WriteLine($"Reviewing {diff.Files.Count} changed C# file(s) in {diff.RepoPath} since {diff.Baseline}.");
        if (diff.Files.Count == 0)
        {
            return Report(diff, [], [], null, [], []);   // nothing to review: no model calls, no cost
        }
        if (DiffFormatter.Size(diff) is var size && size > MaxDiffChars)
        {
            return Report(diff, [], [], null, [],
                [$"the diff is {size} characters, over the {MaxDiffChars} limit; review a smaller range"]);
        }

        tracer.State("split");
        var parts = DiffChunker.Split(diff, MaxChunkChars);
        Console.WriteLine($"Split into {parts.Count} part(s).");

        // Review tools get the diff from code; the agent only sees the part list and picks part numbers.
        // The output tool takes finding ids, so the agent curates findings but can't rewrite or invent them.
        var tools = reviewTools.ToList();
        var binder = new ReviewToolBinder(parts, MaxParallelCalls, tracer);
        var submit = new SubmitReviewTool(() => binder.RawFindings);
        var options = new ChatOptions { Tools = [.. binder.Bind(tools), submit.AsAITool()], ToolMode = ChatToolMode.RequireAny };

        var lead = reviewers[0];   // the lead agent is the first configured reviewer for now
        var systemPrompt = prompts.Load("agents/review_agent");
        var request =
            $"Review this change to a C# repository, measured against '{diff.Baseline}'. " +
            $"It has {diff.Files.Count} changed file(s), +{diff.Files.Sum(f => f.AddedLines)} -{diff.Files.Sum(f => f.RemovedLines)} lines, " +
            $"split into {parts.Count} part(s):\n" +
            string.Join("\n", parts.Select(p => "- " + p.Describe()));

        tracer.State("review");
        var errors = new List<string>();
        ChatResponse? reply = null;
        try
        {
            reply = await lead.Client.GetResponseAsync(
                [new ChatMessage(ChatRole.System, systemPrompt.Render(new Dictionary<string, string>())), new ChatMessage(ChatRole.User, request)],
                options, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Provider failure on the lead (outage, rejected key, rate limit): don't stop here. Run the review tools
            // directly so the run still completes with the reviewers' findings, or with a clear error if they fail too.
            errors.Add($"the review agent ({lead.Model}) failed, so findings are uncurated: {ProviderErrors.Describe(ex)}");
            tracer.State("fallback-review");
            await binder.ReviewRemainingAsync(tools, cancellationToken);
        }

        var reviewed = tools.SelectMany(t => binder.PartsReviewedBy(t.Name)).ToHashSet();
        var missing = parts.Select(p => p.Number).Where(n => !reviewed.Contains(n)).ToList();
        if (submit.Submitted is null && reply is not null)
        {
            errors.Add($"the review agent did not call {SubmitReviewTool.Name}; raw findings are reported uncurated. " +
                       $"Agent said: {Trim(reply.Text)}");
        }
        return Report(diff, parts, binder.Results, submit.Submitted, missing, errors);
    }

    /// <summary>Builds and writes summary.md + review.json, prints the summary, returns the exit code.</summary>
    private int Report(ChangeSet diff, IReadOnlyList<DiffPart> parts, IReadOnlyList<ReviewerOutcome> outcomes,
        SubmittedReview? submitted, IReadOnlyCollection<int> missing, IEnumerable<string> errors)
    {
        tracer.State("report");
        var t = tracer.Totals();
        var artifact = ReviewArtifact.Build(tracer.RunId, diff, parts, outcomes, submitted, missing,
            new ArtifactUsage(t.ModelCalls, t.InputTokens, t.OutputTokens, t.CostUsd, Math.Round(t.Seconds, 1)), errors);

        // --Output <dir> for CI (stable path); default results/<run-id>/ so runs don't overwrite each other.
        var dir = config["Output"] is { Length: > 0 } output
            ? Path.GetFullPath(output)
            : Path.Combine(Directory.GetCurrentDirectory(), "results", tracer.RunId);
        var (summaryPath, jsonPath) = artifact.Write(dir);

        // Console is the primary output (CI logs); the files are a convenience. --Review:PrintJson true prints
        // the JSON too (on by default in GitHub Actions, which also gets annotations and a job summary).
        var github = GitHubActions.IsRunning;
        Console.WriteLine();
        Console.Write(artifact.ToMarkdown());
        if (config.GetValue("Review:PrintJson", github))
        {
            Console.WriteLine();
            if (github) Console.WriteLine("::group::review.json (machine-readable result)");
            else Console.WriteLine("----- review.json -----");
            Console.WriteLine(artifact.ToJson());
            if (github) Console.WriteLine("::endgroup::");
        }
        if (github)
        {
            GitHubActions.Annotate(artifact);
            GitHubActions.AppendJobSummary(artifact.ToMarkdown(), artifact.ToJson());
        }
        Console.WriteLine();
        Console.WriteLine($"Summary: {summaryPath}");
        Console.WriteLine($"JSON:    {jsonPath}");
        return artifact.ExitCode;
    }

    private static string Trim(string text) => text.Length > 300 ? text[..300] + "..." : text.Trim();
}
