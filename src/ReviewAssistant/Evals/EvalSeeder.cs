using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace ReviewAssistant.Evals;

/// <summary>
/// Rebuilds the dataset tables of evals/evals.db from evals/schema.sql, cases.json and cases/*.cs.
/// Deterministic and idempotent. The eval run history tables are kept (see schema.sql).
/// </summary>
public static class EvalSeeder
{
    public sealed record Result(string DatabasePath, int Cases, int CleanCases, int ExpectedFindings, int Traps);

    public static Result Seed(string evalsDir)
    {
        var (manifest, cases) = EvalDataset.Load(evalsDir);

        var dbPath = Path.Combine(evalsDir, "evals.db");
        using var connection = Open(dbPath);
        Execute(connection, null, File.ReadAllText(Path.Combine(evalsDir, "schema.sql")));

        // One transaction: either the whole dataset is written or none of it.
        using var tx = connection.BeginTransaction();
        Execute(connection, tx, "INSERT INTO dataset_info (key, value) VALUES ('version', $v), ('seeded_at_utc', $t)",
            ("$v", manifest.Version), ("$t", DateTimeOffset.UtcNow.ToString("O")));

        foreach (var rc in cases)
        {
            var c = rc.Case;
            Execute(connection, tx,
                """
                INSERT INTO eval_cases (id, title, file_path, code, code_sha256, is_clean, source_url, source_title)
                VALUES ($id, $title, $file, $code, $sha, $clean, $url, $srcTitle)
                """,
                ("$id", c.Id), ("$title", c.Title), ("$file", c.File), ("$code", rc.Code),
                ("$sha", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rc.Code))).ToLowerInvariant()),
                ("$clean", rc.IsClean ? 1 : 0),
                ("$url", c.Source?.Url), ("$srcTitle", c.Source?.Title));

            foreach (var (f, line, alsoAt) in rc.Expected)
            {
                Execute(connection, tx,
                    """
                    INSERT INTO expected_findings (case_id, line, also_lines, anchor, category, severity, summary, keywords)
                    VALUES ($case, $line, $also, $anchor, $category, $severity, $summary, $keywords)
                    """,
                    ("$case", c.Id), ("$line", line), ("$also", JsonSerializer.Serialize(alsoAt)), ("$anchor", f.Anchor), ("$category", f.Category),
                    ("$severity", f.Severity), ("$summary", f.Summary), ("$keywords", JsonSerializer.Serialize(f.Keywords)));
            }

            foreach (var (t, line) in rc.Traps)
            {
                Execute(connection, tx, "INSERT INTO traps (case_id, line, anchor, note) VALUES ($case, $line, $anchor, $note)",
                    ("$case", c.Id), ("$line", line), ("$anchor", t.Anchor), ("$note", t.Note));
            }
        }

        tx.Commit();
        return new Result(dbPath, cases.Count, cases.Count(c => c.IsClean), cases.Sum(c => c.Expected.Count), cases.Sum(c => c.Traps.Count));
    }

    public static SqliteConnection Open(string dbPath)
    {
        var connection = new SqliteConnection($"Data Source={dbPath}");
        connection.Open();
        return connection;
    }

    public static void Execute(SqliteConnection connection, SqliteTransaction? tx, string sql, params (string Name, object? Value)[] parameters)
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
