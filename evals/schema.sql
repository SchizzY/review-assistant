-- Schema for evals/evals.db.
--   Dataset tables are rebuilt from cases.json + cases/*.cs by:  --Workflow seed-evals
--   Run tables keep the history of eval runs (--Workflow eval) across reseeds, to compare prompts and models.
-- The JSON + .cs files are the source of truth for the dataset (reviewable in git); the .db is a local artifact.

PRAGMA foreign_keys = ON;

-- ---- Dataset (dropped and recreated on every seed) ------------------------------------------------------------
DROP TABLE IF EXISTS traps;
DROP TABLE IF EXISTS expected_findings;
DROP TABLE IF EXISTS eval_cases;
DROP TABLE IF EXISTS dataset_info;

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
    also_lines TEXT NOT NULL DEFAULT '[]',             -- JSON array: other lines where this root cause is correctly reported
    anchor   TEXT NOT NULL,
    category TEXT NOT NULL CHECK (category IN
             ('security', 'correctness', 'concurrency', 'reliability', 'performance', 'error-handling', 'maintainability')),
    severity TEXT NOT NULL CHECK (severity IN ('blocker', 'major', 'minor', 'nit')),
    summary  TEXT NOT NULL,
    keywords TEXT NOT NULL                            -- JSON array of strings, for loose matching
);

-- Lines a reviewer has falsely flagged before (e.g. from a real PR). A finding there is a known false positive.
CREATE TABLE traps (
    id      INTEGER PRIMARY KEY AUTOINCREMENT,
    case_id TEXT NOT NULL REFERENCES eval_cases (id) ON DELETE CASCADE,
    line    INTEGER NOT NULL CHECK (line > 0),
    anchor  TEXT NOT NULL,
    note    TEXT NOT NULL
);

CREATE INDEX ix_expected_findings_case ON expected_findings (case_id);

-- ---- Run history (kept across reseeds) ------------------------------------------------------------------------
-- One eval run: which skill, prompt and model, and the headline scores.
CREATE TABLE IF NOT EXISTS eval_runs (
    id                 TEXT PRIMARY KEY,              -- same id as results/evals/<id>/ and .traces/<id>-eval.jsonl
    started_at         TEXT NOT NULL,
    tool               TEXT NOT NULL,                 -- review skill, e.g. claude_basic
    prompts            TEXT NOT NULL,                 -- e.g. review/claude_basic@3
    models             TEXT NOT NULL,
    cases              INTEGER NOT NULL,
    expected           INTEGER NOT NULL,
    matched            INTEGER NOT NULL,              -- expected findings found (recall numerator)
    severity_exact     INTEGER NOT NULL,              -- matched with the expected severity
    control_findings   INTEGER NOT NULL,              -- any finding on a clean control (false positives)
    trap_hits          INTEGER NOT NULL,              -- findings on known false-positive lines
    extra_findings     INTEGER NOT NULL,              -- unmatched findings on bug cases (may be real, triage them)
    errors             INTEGER NOT NULL,
    cost_usd           REAL NOT NULL,
    notes              TEXT
);

-- Per case, per reviewer model: what matched and what didn't. findings_json keeps the raw report for triage.
CREATE TABLE IF NOT EXISTS eval_case_results (
    run_id         TEXT NOT NULL REFERENCES eval_runs (id) ON DELETE CASCADE,
    case_id        TEXT NOT NULL,
    reviewer       TEXT NOT NULL,
    expected       INTEGER NOT NULL,
    matched        INTEGER NOT NULL,
    severity_exact INTEGER NOT NULL,
    false_positive INTEGER NOT NULL,                  -- findings on a control, plus trap hits
    extra          INTEGER NOT NULL,
    error          TEXT,
    findings_json  TEXT NOT NULL,
    PRIMARY KEY (run_id, case_id, reviewer)
);
