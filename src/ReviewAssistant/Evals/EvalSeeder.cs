using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace ReviewAssistant.Evals;

/// <summary>
/// Rebuilds evals/evals.db from evals/schema.sql, evals/cases.json and evals/cases/*.cs.
/// Deterministic and idempotent: the old database is deleted and recreated every time.
/// </summary>
public static class EvalSeeder
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public sealed record Result(string DatabasePath, int Cases, int CleanCases, int ExpectedFindings);

    public static Result Seed(string evalsDir)
    {
        var manifestPath = Path.Combine(evalsDir, "cases.json");
        var manifest = JsonSerializer.Deserialize<EvalManifest>(File.ReadAllText(manifestPath), JsonOptions)
            ?? throw new InvalidOperationException($"{manifestPath} is empty.");

        var duplicate = manifest.Cases.GroupBy(c => c.Id).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            throw new InvalidOperationException($"Duplicate case id '{duplicate.Key}' in cases.json.");
        }

        var dbPath = Path.Combine(evalsDir, "evals.db");
        SqliteConnection.ClearAllPools();   // release any pooled handle so the file can be deleted
        File.Delete(dbPath);

        using var connection = new SqliteConnection($"Data Source={dbPath}");
        connection.Open();
        Execute(connection, null, File.ReadAllText(Path.Combine(evalsDir, "schema.sql")));

        // One transaction: either the whole dataset is written or none of it.
        using var tx = connection.BeginTransaction();
        Execute(connection, tx, "INSERT INTO dataset_info (key, value) VALUES ('version', $v), ('seeded_at_utc', $t)",
            ("$v", manifest.Version), ("$t", DateTimeOffset.UtcNow.ToString("O")));

        var findings = 0;
        foreach (var c in manifest.Cases)
        {
            var codePath = Path.Combine(evalsDir, c.File);
            if (!File.Exists(codePath))
            {
                throw new InvalidOperationException($"Case '{c.Id}': file '{c.File}' not found.");
            }
            var code = File.ReadAllText(codePath).ReplaceLineEndings("\n");
            var lines = code.Split('\n');

            Execute(connection, tx,
                """
                INSERT INTO eval_cases (id, title, file_path, code, code_sha256, is_clean, source_url, source_title)
                VALUES ($id, $title, $file, $code, $sha, $clean, $url, $srcTitle)
                """,
                ("$id", c.Id), ("$title", c.Title), ("$file", c.File), ("$code", code),
                ("$sha", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code))).ToLowerInvariant()),
                ("$clean", c.Expected.Count == 0 ? 1 : 0),
                ("$url", c.Source?.Url), ("$srcTitle", c.Source?.Title));

            foreach (var f in c.Expected)
            {
                Execute(connection, tx,
                    """
                    INSERT INTO expected_findings (case_id, line, anchor, category, severity, summary, keywords)
                    VALUES ($case, $line, $anchor, $category, $severity, $summary, $keywords)
                    """,
                    ("$case", c.Id), ("$line", ResolveLine(c, f.Anchor, lines)), ("$anchor", f.Anchor),
                    ("$category", f.Category), ("$severity", f.Severity), ("$summary", f.Summary),
                    ("$keywords", JsonSerializer.Serialize(f.Keywords)));
                findings++;
            }
        }

        tx.Commit();
        return new Result(dbPath, manifest.Cases.Count, manifest.Cases.Count(c => c.Expected.Count == 0), findings);
    }

    /// <summary>The anchor must appear on exactly one line, so the expected line number is unambiguous.</summary>
    private static int ResolveLine(EvalCase c, string anchor, string[] lines)
    {
        var matches = lines.Select((text, i) => (text, line: i + 1)).Where(l => l.text.Contains(anchor, StringComparison.Ordinal)).ToList();
        return matches.Count == 1
            ? matches[0].line
            : throw new InvalidOperationException(
                $"Case '{c.Id}': anchor '{anchor}' matched {matches.Count} lines in {c.File}; it must match exactly one.");
    }

    private static void Execute(SqliteConnection connection, SqliteTransaction? tx, string sql, params (string Name, object? Value)[] parameters)
    {
        using var command = connection.CreateCommand();
        command.Transaction = tx;
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }
        command.ExecuteNonQuery();
    }
}
