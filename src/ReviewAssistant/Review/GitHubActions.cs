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
        // Errors only for findings that fail the gate; inferred blockers/majors and minor/nit findings are warnings.
        foreach (var group in artifact.Findings.GroupBy(f => Severity.Blocks(f.Severity, f.Inferred) ? "error" : "warning"))
        {
            foreach (var f in group.Take(MaxPerLevel))   // findings are already sorted most severe first
            {
                var title = $"[{f.Severity}] {f.Title}";
                var message = $"{f.Trigger}\nFix: {f.Fix}{(f.Inferred ? "\n(inferred)" : "")}";
                Console.WriteLine($"::{group.Key} file={Property(f.File)},line={f.Line},title={Property(title)}::{Data(message)}");
            }
        }
    }

    /// <summary>GitHub rejects a step summary over 1 MiB; leave room for the markdown around the JSON.</summary>
    private const int MaxJsonChars = 900_000;

    /// <summary>
    /// Adds the human summary to the run's Summary tab, followed by the JSON in a collapsed &lt;details&gt; dropdown,
    /// so both can be read on the page without downloading the artifact zip.
    /// </summary>
    public static void AppendJobSummary(string markdown, string json)
    {
        if (Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY") is not { Length: > 0 } path)
        {
            return;
        }

        var body = json.Length <= MaxJsonChars
            ? json
            : json[..MaxJsonChars] + "\n... (truncated; the full file is in the ai-review artifact)";
        // A fence longer than any backtick run in the JSON, so finding text can't close the code block early.
        var fence = new string('`', Math.Max(3, LongestBacktickRun(body) + 1));

        File.AppendAllText(path,
            markdown + Environment.NewLine +
            "<details><summary>review.json (machine-readable result)</summary>" + Environment.NewLine + Environment.NewLine +
            fence + "json" + Environment.NewLine + body + Environment.NewLine + fence + Environment.NewLine + Environment.NewLine +
            "</details>" + Environment.NewLine);
    }

    private static int LongestBacktickRun(string text)
    {
        int longest = 0, current = 0;
        foreach (var c in text)
        {
            current = c == '`' ? current + 1 : 0;
            longest = Math.Max(longest, current);
        }
        return longest;
    }

    // Workflow commands are line-based, so values must be escaped. Finding text comes from a model reading
    // untrusted code: escaping also stops it from injecting extra commands (e.g. a "\n::set-output" in a title).
    private static string Data(string value) =>
        value.Replace("%", "%25").Replace("\r", "%0D").Replace("\n", "%0A");

    private static string Property(string value) =>
        Data(value).Replace(":", "%3A").Replace(",", "%2C");
}
