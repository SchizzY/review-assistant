-- Schema for evals/evals.db. The database is rebuilt from cases.json + cases/*.cs by:
--   dotnet run --project src/ReviewAssistant -- --Workflow seed-evals
-- The JSON + .cs files are the source of truth (reviewable in git); the .db is a generated artifact.

PRAGMA foreign_keys = ON;

CREATE TABLE dataset_info (
    key   TEXT PRIMARY KEY,
    value TEXT NOT NULL
);

-- One C# file to review.
CREATE TABLE eval_cases (
    id           TEXT PRIMARY KEY,
    title        TEXT NOT NULL,
    file_path    TEXT NOT NULL,                       -- relative to evals/
    language     TEXT NOT NULL DEFAULT 'csharp',
    code         TEXT NOT NULL,
    code_sha256  TEXT NOT NULL,                       -- detects edited case files between runs
    is_clean     INTEGER NOT NULL CHECK (is_clean IN (0, 1)),  -- 1 = control, no findings expected
    source_url   TEXT,
    source_title TEXT
);

-- What a good reviewer should report for a case.
CREATE TABLE expected_findings (
    id       INTEGER PRIMARY KEY AUTOINCREMENT,
    case_id  TEXT NOT NULL REFERENCES eval_cases (id) ON DELETE CASCADE,
    line     INTEGER NOT NULL CHECK (line > 0),       -- 1-based, resolved from anchor at seed time
    anchor   TEXT NOT NULL,
    category TEXT NOT NULL CHECK (category IN
             ('security', 'correctness', 'concurrency', 'reliability', 'performance', 'error-handling', 'maintainability')),
    severity TEXT NOT NULL CHECK (severity IN ('critical', 'high', 'medium', 'low')),
    summary  TEXT NOT NULL,
    keywords TEXT NOT NULL                            -- JSON array of strings, for loose matching
);

CREATE INDEX ix_expected_findings_case ON expected_findings (case_id);
