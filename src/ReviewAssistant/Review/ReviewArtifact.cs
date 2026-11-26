using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using ReviewAssistant.Git;
using ReviewAssistant.Tools;

namespace ReviewAssistant.Review;

// The two outputs of a review run:
//   summary.md   short, for engineers to skim
//   review.json  versioned, for automation (CI gates, PR comments, dashboards, the eval harness)
// Both are built from the same ReviewArtifact, so they can never disagree.

// Shape rules: verdict and summary first; every key always present (arrays may be empty) except the optional
// per-finding "reviewer_severity" and "note"; nothing repeated per finding that can be stated once at the top.
public sealed record ReviewArtifact(
    [property: JsonPropertyName("schema_version")] int SchemaVersion,
    [property: JsonPropertyName("verdict")] string Verdict,
    [property: JsonPropertyName("summary")] string Summary,
    [property: JsonPropertyName("counts")] Dictionary<string, int> Counts,
    [property: JsonPropertyName("findings")] List<ArtifactFinding> Findings,
    [property: JsonPropertyName("dropped")] List<ArtifactDropped> Dropped,
    [property: JsonPropertyName("not_ours")] List<ArtifactNotOurs> NotOurs,
    [property: JsonPropertyName("errors")] List<string> Errors,
    [property: JsonPropertyName("change")] ArtifactChange Change,
    [property: JsonPropertyName("coverage")] ArtifactCoverage Coverage,
    [property: JsonPropertyName("reviewed_with")] ArtifactReviewedWith ReviewedWith,
    [property: JsonPropertyName("curated")] bool Curated,
    [property: JsonPropertyName("usage")] ArtifactUsage Usage,
    [property: JsonPropertyName("run_id")] string RunId,
    [property: JsonPropertyName("generated_at")] DateTimeOffset GeneratedAt)
{
    public const int CurrentSchemaVersion = 2;

    /// <summary>Exit code for CI: 0 looks_good, 3 needs_changes, 1 incomplete.</summary>
    [JsonIgnore]
    public int ExitCode => Verdict switch { "looks_good" or "needs_verification" => 0, "needs_changes" => 3, _ => 1 };

    /// <summary>
    /// Builds the artifact from the raw reviewer outcomes and, if the agent submitted one, its curation.
    /// Without a submission every raw finding is reported as-is and <see cref="Curated"/> is false.
    /// </summary>
    public static ReviewArtifact Build(
        string runId, ChangeSet diff, IReadOnlyList<DiffPart> parts, IReadOnlyList<ReviewerOutcome> outcomes,
        SubmittedReview? submitted, IReadOnlyCollection<int> missingParts, ArtifactUsage usage, IEnumerable<string> extraErrors)
    {
        var raw = outcomes.SelectMany(RawFinding.From).ToDictionary(f => f.Id);
        var keep = submitted?.Keep ?? [.. raw.Keys.Select(id => new KeepFinding(id, null, null, null))];

        var findings = keep
            .Select(k =>
            {
                var primary = raw[k.Id];
                var f = primary.Finding;
                var severity = string.IsNullOrEmpty(k.Severity) ? f.Severity : k.Severity;
                return new ArtifactFinding(
                    Id: "",
                    Severity: severity,
                    ReviewerSeverity: severity == f.Severity ? null : f.Severity,   // only when the agent changed it
                    File: f.File, Line: f.Line, Title: f.Title, Trigger: f.Trigger, Evidence: f.Evidence, Fix: f.Fix,
                    Inferred: f.Inferred,
                    Note: string.IsNullOrWhiteSpace(k.Note) ? null : k.Note,
                    FoundBy: [k.Id, .. k.Duplicates ?? []]);   // raw ids encode part and reviewer, e.g. "p1-deepseek-1"
            })
            .OrderBy(f => Severity.Rank(f.Severity)).ThenBy(f => f.File, StringComparer.Ordinal).ThenBy(f => f.Line)
            .Select((f, i) => f with { Id = $"F{i + 1}" })
            .ToList();

        var dropped = (submitted?.Drop ?? [])
            .Select(d => new ArtifactDropped(d.Id, raw[d.Id].Finding.Severity, raw[d.Id].Finding.File, raw[d.Id].Finding.Line, raw[d.Id].Finding.Title, d.Reason))
            .ToList();

        var errors = outcomes.Where(o => o.Error is not null).Select(o => $"part {o.Part}, {o.Reviewer}: {o.Error}")
            .Concat(missingParts.Select(p => $"part {p} was not reviewed"))
            .Concat(extraErrors)
            .ToList();

        // needs_changes: a blocker/major shown from the diff. needs_verification: only inferred blockers/majors
        // (listed, but they don't fail the gate). incomplete: something wasn't reviewed.
        var verdict = findings.Any(f => Severity.Blocks(f.Severity, f.Inferred)) ? "needs_changes"
            : errors.Count > 0 ? "incomplete"
            : findings.Any(f => Severity.IsBlocking(f.Severity)) ? "needs_verification"
            : "looks_good";

        // Nothing reached a reviewer (no changes, or the diff was refused): there is nothing for the agent to curate.
        var nothingReviewed = parts.Count == 0;
        var summary = submitted?.Summary
            ?? (nothingReviewed && errors.Count > 0 ? $"The change was not reviewed: {errors[0]}."
              : nothingReviewed ? $"No C# files changed since {diff.Baseline}; nothing to review."
              : "The review agent did not submit a curated review, so these are the reviewers' raw findings, unfiltered.");

        return new ReviewArtifact(
            CurrentSchemaVersion, verdict, summary,
            Severity.All.ToDictionary(s => s, s => findings.Count(f => f.Severity == s)),
            findings, dropped,
            [.. outcomes.SelectMany(o => (o.Report?.NotOurs ?? []).Select(n => new ArtifactNotOurs(n.File, n.Line, n.Note)))],
            errors,
            new ArtifactChange(diff.Baseline, diff.BaselineCommit, diff.Files.Count,
                diff.Files.Sum(f => f.AddedLines), diff.Files.Sum(f => f.RemovedLines)),
            new ArtifactCoverage(parts.Count, [.. missingParts]),
            new ArtifactReviewedWith(
                [.. outcomes.Select(o => $"{o.PromptId}@{o.PromptVersion}").Distinct()],
                [.. outcomes.Select(o => o.Model).Distinct()]),
            submitted is not null || nothingReviewed,
            usage with { CostUsd = Math.Round(usage.CostUsd, 6) },
            runId, DateTimeOffset.UtcNow);
    }

    /// <summary>The short human summary: verdict, the agent's overview, one line per finding, coverage.</summary>
    public string ToMarkdown()
    {
        var label = Verdict switch
        {
            "needs_changes" => "Needs changes",
            "needs_verification" => "Needs verification",
            "looks_good" => "Looks good",
            _ => "Incomplete",
        };
        var counts = string.Join(", ", Counts.Where(c => c.Value > 0).Select(c => $"{c.Value} {c.Key}"));
        var md = new StringBuilder();
        md.AppendLine($"## Review: {label}{(counts.Length > 0 ? $" ({counts})" : "")}");
        md.AppendLine();
        md.AppendLine(Summary);

        Section("Must fix", Findings.Where(f => Severity.Blocks(f.Severity, f.Inferred)));
        Section("Verify (inferred: depends on code the reviewer couldn't see)",
            Findings.Where(f => Severity.IsBlocking(f.Severity) && f.Inferred));
        Section("Should fix", Findings.Where(f => f.Severity == "minor"));
        Section("Nits", Findings.Where(f => f.Severity == "nit"));

        md.AppendLine();
        md.Append(Coverage.Parts == 0
            ? "Coverage: nothing was sent to a reviewer."
            : $"Coverage: {Coverage.Parts - Coverage.Missing.Count}/{Coverage.Parts} part(s), {string.Join(", ", ReviewedWith.Prompts)}, {string.Join(", ", ReviewedWith.Models)}.");
        if (Dropped.Count > 0) md.Append($" {Dropped.Count} finding(s) dropped as not valid (see review.json).");
        if (!Curated) md.Append(" Not curated by the review agent.");
        md.AppendLine();
        foreach (var e in Errors) md.AppendLine($"- Error: {e}");
        return md.ToString();

        void Section(string title, IEnumerable<ArtifactFinding> items)
        {
            var list = items.ToList();
            if (list.Count == 0) return;
            md.AppendLine();
            md.AppendLine($"**{title}**");
            foreach (var f in list)
            {
                md.AppendLine($"- [{f.Severity}] `{f.File}:{f.Line}` {f.Title}{(f.Inferred ? " (inferred)" : "")}. Fix: {f.Fix}");
            }
        }
    }

    /// <summary>Writes summary.md and review.json to <paramref name="dir"/> and returns their paths.</summary>
    public (string Summary, string Json) Write(string dir)
    {
        Directory.CreateDirectory(dir);
        var summaryPath = Path.Combine(dir, "summary.md");
        var jsonPath = Path.Combine(dir, "review.json");
        File.WriteAllText(summaryPath, ToMarkdown());
        File.WriteAllText(jsonPath, ToJson());
        return (summaryPath, jsonPath);
    }

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,   // optional fields are omitted, not null
        // Write backticks, quotes and angle brackets as themselves instead of \u0060-style escapes. Safe here:
        // the JSON is never inlined into HTML or JS (the job summary puts it inside a fenced code block).
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
}

public sealed record ArtifactChange(
    [property: JsonPropertyName("baseline")] string Baseline,
    [property: JsonPropertyName("baseline_commit")] string BaselineCommit,
    [property: JsonPropertyName("files")] int Files,
    [property: JsonPropertyName("lines_added")] int LinesAdded,
    [property: JsonPropertyName("lines_removed")] int LinesRemoved);

public sealed record ArtifactFinding(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("severity")] string Severity,
    [property: JsonPropertyName("reviewer_severity")] string? ReviewerSeverity,
    [property: JsonPropertyName("file")] string File,
    [property: JsonPropertyName("line")] int Line,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("trigger")] string Trigger,
    [property: JsonPropertyName("evidence")] string Evidence,
    [property: JsonPropertyName("fix")] string Fix,
    [property: JsonPropertyName("inferred")] bool Inferred,
    [property: JsonPropertyName("note")] string? Note,
    [property: JsonPropertyName("found_by")] List<string> FoundBy);

public sealed record ArtifactDropped(
    [property: JsonPropertyName("raw_id")] string RawId,
    [property: JsonPropertyName("severity")] string Severity,
    [property: JsonPropertyName("file")] string File,
    [property: JsonPropertyName("line")] int Line,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("reason")] string Reason);

public sealed record ArtifactNotOurs(
    [property: JsonPropertyName("file")] string File,
    [property: JsonPropertyName("line")] int Line,
    [property: JsonPropertyName("note")] string Note);

public sealed record ArtifactCoverage(
    [property: JsonPropertyName("parts")] int Parts,
    [property: JsonPropertyName("missing")] List<int> Missing);

public sealed record ArtifactReviewedWith(
    [property: JsonPropertyName("prompts")] List<string> Prompts,
    [property: JsonPropertyName("models")] List<string> Models);

public sealed record ArtifactUsage(
    [property: JsonPropertyName("model_calls")] int ModelCalls,
    [property: JsonPropertyName("input_tokens")] long InputTokens,
    [property: JsonPropertyName("output_tokens")] long OutputTokens,
    [property: JsonPropertyName("cost_usd")] decimal CostUsd,
    [property: JsonPropertyName("duration_seconds")] double DurationSeconds);
