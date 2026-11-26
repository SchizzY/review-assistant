using System.Text.Json;

namespace ReviewAssistant.Evals;

/// <summary>A case with its code loaded and every anchor resolved to a 1-based line number.</summary>
public sealed record ResolvedCase(
    EvalCase Case,
    string Code,
    IReadOnlyList<(ExpectedFinding Finding, int Line, IReadOnlyList<int> AlsoAt)> Expected,
    IReadOnlyList<(EvalTrap Trap, int Line)> Traps)
{
    public bool IsClean => Expected.Count == 0;
}

/// <summary>Loads and validates evals/cases.json + evals/cases/*.cs. Shared by the seeder and the eval runner.</summary>
public static class EvalDataset
{
    // cases.json uses snake_case keys (also_at); single-word keys match either way.
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true, PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    /// <summary>Walks up from the current folder to find evals/cases.json, so it works from any subfolder of the repo.</summary>
    public static string FindDir()
    {
        for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory()); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "evals");
            if (File.Exists(Path.Combine(candidate, "cases.json")))
            {
                return candidate;
            }
        }
        throw new InvalidOperationException("Could not find evals/cases.json. Run from inside the repository.");
    }

    public static (EvalManifest Manifest, IReadOnlyList<ResolvedCase> Cases) Load(string evalsDir)
    {
        var manifestPath = Path.Combine(evalsDir, "cases.json");
        var manifest = JsonSerializer.Deserialize<EvalManifest>(File.ReadAllText(manifestPath), JsonOptions)
            ?? throw new InvalidOperationException($"{manifestPath} is empty.");

        if (manifest.Cases is null or { Count: 0 })
        {
            throw new InvalidOperationException($"{manifestPath} has no \"cases\".");
        }

        var duplicate = manifest.Cases.GroupBy(c => c.Id).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            throw new InvalidOperationException($"Duplicate case id '{duplicate.Key}' in cases.json.");
        }

        var cases = manifest.Cases.Select(c =>
        {
            var codePath = Path.Combine(evalsDir, c.File);
            if (!File.Exists(codePath))
            {
                throw new InvalidOperationException($"Case '{c.Id}': file '{c.File}' not found.");
            }
            var code = File.ReadAllText(codePath).ReplaceLineEndings("\n");
            var lines = code.Split('\n');
            return new ResolvedCase(c, code,
                [.. c.Expected.Select(f => (f, ResolveLine(c, f.Anchor, lines),
                    (IReadOnlyList<int>)[.. (f.AlsoAt ?? []).Select(a => ResolveLine(c, a, lines))]))],
                [.. (c.Traps ?? []).Select(t => (t, ResolveLine(c, t.Anchor, lines)))]);
        }).ToList();

        return (manifest, cases);
    }

    /// <summary>The anchor must appear on exactly one line, so the line number is unambiguous.</summary>
    private static int ResolveLine(EvalCase c, string anchor, string[] lines)
    {
        var matches = lines.Select((text, i) => (text, line: i + 1)).Where(l => l.text.Contains(anchor, StringComparison.Ordinal)).ToList();
        return matches.Count == 1
            ? matches[0].line
            : throw new InvalidOperationException(
                $"Case '{c.Id}': anchor '{anchor}' matched {matches.Count} lines in {c.File}; it must match exactly one.");
    }
}
