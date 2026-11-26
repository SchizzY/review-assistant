namespace ReviewAssistant.Review;

/// <summary>
/// GitHub Actions output, used only when running there (GITHUB_ACTIONS=true):
/// - workflow-command annotations, which GitHub shows on the PR's changed lines and on the run page;
/// - the human summary appended to the run's Summary tab ($GITHUB_STEP_SUMMARY).
/// Docs: https://docs.github.com/actions/reference/workflow-commands-for-github-actions
/// </summary>
public static class GitHubActions
{
    /// <summary>GitHub shows at most 10 annotations of each level per step; extra ones are dropped, so send the most severe.</summary>
    private const int MaxPerLevel = 10;

    public static bool IsRunning => Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";

    public static void Annotate(ReviewArtifact artifact)
    {
        foreach (var group in artifact.Findings.GroupBy(f => Severity.IsBlocking(f.Severity) ? "error" : "warning"))
        {
            foreach (var f in group.Take(MaxPerLevel))   // findings are already sorted most severe first
            {
                var title = $"[{f.Severity}] {f.Title}";
                var message = $"{f.Trigger}\nFix: {f.Fix}{(f.Inferred ? "\n(inferred)" : "")}";
                Console.WriteLine($"::{group.Key} file={Property(f.File)},line={f.Line},title={Property(title)}::{Data(message)}");
            }
        }
    }

    public static void AppendJobSummary(string markdown)
    {
        if (Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY") is { Length: > 0 } path)
        {
            File.AppendAllText(path, markdown + Environment.NewLine);
        }
    }

    // Workflow commands are line-based, so values must be escaped. Finding text comes from a model reading
    // untrusted code: escaping also stops it from injecting extra commands (e.g. a "\n::set-output" in a title).
    private static string Data(string value) =>
        value.Replace("%", "%25").Replace("\r", "%0D").Replace("\n", "%0A");

    private static string Property(string value) =>
        Data(value).Replace(":", "%3A").Replace(",", "%2C");
}
