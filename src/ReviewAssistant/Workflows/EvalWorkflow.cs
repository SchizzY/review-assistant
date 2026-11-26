using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using ReviewAssistant.Evals;
using ReviewAssistant.Git;
using ReviewAssistant.Review;
using ReviewAssistant.Tools;
using ReviewAssistant.Tracing;

namespace ReviewAssistant.Workflows;

/// <summary>
/// Measures a review skill against the golden dataset (evals/). Each case is sent to the skill as a new file,
/// exactly as the review workflow would send one part, and the findings are scored by <see cref="EvalScorer"/>.
/// No lead agent: this measures the skill itself.
/// Usage: dotnet run --project src/ReviewAssistant -- --Workflow eval [--Eval:Tool claude_basic] [--Eval:Case sql] [--Eval:Notes "..."]
/// Writes results/evals/&lt;run-id&gt;/report.md + results.json and a row per run in evals/evals.db.
/// </summary>
public sealed class EvalWorkflow(IConfiguration config, IEnumerable<IReviewTool> tools, Tracer tracer) : IWorkflow
{
    /// <summary>At least 1: a semaphore of 0 would never let a case start, and the run would hang.</summary>
    private int MaxParallelCases => Math.Max(1, config.GetValue("Eval:MaxParallelCases", 4));

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var toolName = config["Eval:Tool"] is { Length: > 0 } t ? t : "claude_basic";
        var tool = tools.FirstOrDefault(x => x.Name == toolName)
            ?? throw new InvalidOperationException($"Unknown review tool '{toolName}'. Registered: {string.Join(", ", tools.Select(x => x.Name))}.");

        tracer.State("load");
        var evalsDir = EvalDataset.FindDir();
        EvalSeeder.Seed(evalsDir);   // keep evals.db in sync with cases.json before recording a run
        var (_, all) = EvalDataset.Load(evalsDir);
        var filter = config["Eval:Case"];
        var cases = all.Where(c => string.IsNullOrEmpty(filter) || c.Case.Id.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();
        Console.WriteLine($"Evaluating '{tool.Name}' on {cases.Count} case(s) ({cases.Count(c => c.IsClean)} clean controls).");

        tracer.State("review");
        using var gate = new SemaphoreSlim(MaxParallelCases);
        var results = await Task.WhenAll(cases.Select(async rc =>
        {
            await gate.WaitAsync(cancellationToken);
            try
            {
                using var span = tracer.Start("eval-case", rc.Case.Id);
                var outcomes = await tool.ReviewAsync(AsDiffPart(rc), cancellationToken);
                var scores = outcomes.Select(o => EvalScorer.Score(rc, o)).ToList();
                span.Set("matched", $"{scores.Sum(s => s.Matched)}/{scores.Sum(s => s.Expected)}");
                if (scores.Any(s => s.Error is not null)) span.Fail(string.Join(" | ", scores.Select(s => s.Error).OfType<string>()));
                return (Case: rc, Outcomes: outcomes, Scores: scores);
            }
            finally { gate.Release(); }
        }));

        tracer.State("report");
        var scores = results.SelectMany(r => r.Scores).ToList();
        var outcomes = results.SelectMany(r => r.Outcomes).ToList();
        var summary = new EvalSummary(
            RunId: tracer.RunId,
            Tool: tool.Name,
            Prompts: string.Join(", ", outcomes.Select(o => $"{o.PromptId}@{o.PromptVersion}").Distinct()),
            Models: string.Join(", ", outcomes.Select(o => o.Model).Distinct()),
            Cases: cases.Count,
            Expected: scores.Sum(s => s.Expected),
            Matched: scores.Sum(s => s.Matched),
            SeverityExact: scores.Sum(s => s.SeverityExact),
            Controls: scores.Count(s => s.IsClean),
            ControlsWithFindings: scores.Count(s => s.IsClean && s.FalsePositives - s.TrapHits > 0),
            ControlFindings: scores.Where(s => s.IsClean).Sum(s => s.FalsePositives - s.TrapHits),
            TrapHits: scores.Sum(s => s.TrapHits),
            Extra: scores.Sum(s => s.Extra),
            Errors: scores.Count(s => s.Error is not null),
            CostUsd: Math.Round(tracer.Totals().CostUsd, 6),
            Notes: config["Eval:Notes"]);

        var report = Markdown(summary, scores);
        Console.WriteLine();
        Console.Write(report);

        var dir = Path.Combine(Directory.GetCurrentDirectory(), "results", "evals", tracer.RunId);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "report.md"), report);
        File.WriteAllText(Path.Combine(dir, "results.json"), JsonSerializer.Serialize(new { summary, scores }, Json));
        Record(evalsDir, summary, scores);
        Console.WriteLine();
        Console.WriteLine($"Report: {Path.Combine(dir, "report.md")}");
        Console.WriteLine($"Run recorded in {Path.Combine(evalsDir, "evals.db")} (eval_runs, eval_case_results).");
        return summary.Errors > 0 ? 1 : 0;
    }

    /// <summary>The case file as a newly added file: every line is an added line with its real line number.</summary>
    private static DiffPart AsDiffPart(ResolvedCase rc)
    {
        var lines = rc.Code.TrimEnd('\n').Split('\n')
            .Select((text, i) => new DiffLine(LineKind.Added, null, i + 1, text))
            .ToList();
        var hunk = new DiffHunk(0, 1, $"@@ -0,0 +1,{lines.Count} @@", lines);
        var changes = new ChangeSet("evals", "eval-empty", "eval-empty", [new FileChange(rc.Case.File, null, ChangeKind.Added, [hunk])]);
        return new DiffPart(changes, 1, 1);
    }

    private static string Markdown(EvalSummary s, IReadOnlyList<CaseScore> scores)
    {
        var md = new StringBuilder();
        md.AppendLine($"## Eval {s.RunId}: {s.Tool} ({s.Prompts}; {s.Models})");
        md.AppendLine();
        md.AppendLine($"- Recall: {s.Matched}/{s.Expected} expected findings found ({Pct(s.Matched, s.Expected)})");
        md.AppendLine($"- Severity exact: {s.SeverityExact}/{s.Matched} of found ({Pct(s.SeverityExact, s.Matched)})");
        md.AppendLine($"- Clean controls with findings: {s.ControlsWithFindings}/{s.Controls} ({s.ControlFindings} false positive finding(s))");
        md.AppendLine($"- Known false positives (traps) hit: {s.TrapHits}");
        md.AppendLine($"- Extra findings on bug cases (triage: real or noise?): {s.Extra}");
        md.AppendLine($"- Errors: {s.Errors}. Cost: ${s.CostUsd}");
        md.AppendLine();
        md.AppendLine("| case | reviewer | found | severity | false pos. | extra | notes |");
        md.AppendLine("|---|---|---|---|---|---|---|");
        foreach (var c in scores.OrderBy(c => c.IsClean).ThenBy(c => c.CaseId))
        {
            var found = c.IsClean ? "control" : $"{c.Matched}/{c.Expected}";
            var notes = c.Error is not null ? $"ERROR: {c.Error}" : string.Join("; ", c.Notes);
            md.AppendLine($"| {c.CaseId} | {c.Reviewer} | {found} | {c.SeverityExact}/{c.Matched} | {c.FalsePositives} | {c.Extra} | {notes.Replace("|", "\\|")} |");
        }
        return md.ToString();
    }

    private static void Record(string evalsDir, EvalSummary s, IReadOnlyList<CaseScore> scores)
    {
        using var connection = EvalSeeder.Open(Path.Combine(evalsDir, "evals.db"));
        using var tx = connection.BeginTransaction();
        EvalSeeder.Execute(connection, tx,
            """
            INSERT INTO eval_runs (id, started_at, tool, prompts, models, cases, expected, matched, severity_exact,
                                   control_findings, trap_hits, extra_findings, errors, cost_usd, notes)
            VALUES ($id, $at, $tool, $prompts, $models, $cases, $expected, $matched, $sev, $ctrl, $traps, $extra, $errors, $cost, $notes)
            """,
            ("$id", s.RunId), ("$at", DateTimeOffset.UtcNow.ToString("O")), ("$tool", s.Tool), ("$prompts", s.Prompts),
            ("$models", s.Models), ("$cases", s.Cases), ("$expected", s.Expected), ("$matched", s.Matched),
            ("$sev", s.SeverityExact), ("$ctrl", s.ControlFindings), ("$traps", s.TrapHits), ("$extra", s.Extra),
            ("$errors", s.Errors), ("$cost", (double)s.CostUsd), ("$notes", s.Notes));
        foreach (var c in scores)
        {
            EvalSeeder.Execute(connection, tx,
                """
                INSERT INTO eval_case_results (run_id, case_id, reviewer, expected, matched, severity_exact, false_positive, extra, error, findings_json)
                VALUES ($run, $case, $reviewer, $expected, $matched, $sev, $fp, $extra, $error, $findings)
                """,
                ("$run", s.RunId), ("$case", c.CaseId), ("$reviewer", c.Reviewer), ("$expected", c.Expected),
                ("$matched", c.Matched), ("$sev", c.SeverityExact), ("$fp", c.FalsePositives), ("$extra", c.Extra),
                ("$error", c.Error), ("$findings", JsonSerializer.Serialize(c.Findings, Json)));
        }
        tx.Commit();
    }

    private static string Pct(int n, int d) => d == 0 ? "n/a" : $"{100.0 * n / d:F0}%";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private sealed record EvalSummary(
        string RunId, string Tool, string Prompts, string Models, int Cases, int Expected, int Matched, int SeverityExact,
        int Controls, int ControlsWithFindings, int ControlFindings, int TrapHits, int Extra, int Errors, decimal CostUsd, string? Notes);
}
