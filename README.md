# Review Assistant for .NET

A .NET 8 console app that reviews the C# code changed since a baseline (a commit, branch or tag) using Claude.
It prints a short summary and writes a machine-readable `review.json`.

## Prerequisites

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- `git` on your PATH
- An [OpenRouter API key](https://openrouter.ai/keys). You don't need one for the offline demo.

## Quick start (no key needed)

Run this from the repository root:

```
dotnet run --project src/ReviewAssistant -- --Workflow demo --Ai:Provider Mock
```

This reviews a small sample change (`samples/`) with the offline Mock provider, which is deterministic and needs no network.

## Set up your API key

Copy `.env.example` to `.env` and fill in your key. `.env` is gitignored.

```
OPENROUTER_API_KEY=sk-or-...
```

You can also set it as an environment variable, or keep it in user-secrets:

```
dotnet user-secrets set OPENROUTER_API_KEY sk-or-... --project src/ReviewAssistant
```

To check that the key and model work:

```
dotnet run --project src/ReviewAssistant -- --Workflow smoke
```

## Review your changes before opening a PR

```
dotnet run --project src/ReviewAssistant -- --Workflow review --Repo <path-to-repo> --Base main
```

- `--Repo`: the git repository to review. Defaults to the current folder.
- `--Base`: what to compare against, such as `main`, `origin/main`, a commit SHA or `HEAD~1`. Defaults to `HEAD`, which means your uncommitted changes.
- `--Output <folder>`: where to write the results. Defaults to `results/<run-id>/`.

To see which changes would be reviewed, without calling any AI:

```
dotnet run --project src/ReviewAssistant -- --Workflow diff --Repo <path-to-repo> --Base main
```

### Output

| File | What it is |
|---|---|
| `summary.md` | A short summary for people, also printed to the console |
| `review.json` | The machine-readable result: verdict, findings, coverage, models and cost |
| `.traces/<run-id>.jsonl` | Every step, model call and tool call, with token counts and cost |

### Exit codes

| Code | Verdict | Meaning |
|---|---|---|
| `0` | `looks_good` | No problems found |
| `0` | `needs_verification` | Possible serious issues that depend on code the reviewer couldn't see. Check them yourself. |
| `3` | `needs_changes` | At least one confirmed blocker or major issue |
| `1` | `incomplete` | Part of the review failed, for example because the provider was down or the key was rejected. The results files are still written. |

## Configuration

Settings live in `src/ReviewAssistant/appsettings.json`. Secrets never go there.

```json
"Ai": {
  "Reviewers": [
    { "Name": "claude", "Provider": "OpenRouter", "Model": "anthropic/claude-haiku-5.5" },
    { "Name": "deepseek", "Enabled": false, "Provider": "OpenRouter", "Model": "deepseek/deepseek-v4.1-flash" }
  ]
}
```

- **Turn a reviewer on or off:** set `"Enabled": true` or `false`.
- **Switch every reviewer to one provider:** use `--Ai:Provider <name>`, or set `Ai__Provider=<name>` in `.env` or the environment. You don't need to edit the file.
- **Providers:** `OpenRouter`, `Anthropic` (direct Claude API, `ANTHROPIC_API_KEY`), `GitHubModels` (`GITHUB_TOKEN`) and `Mock` (offline).
- **Skip files:** add glob patterns to `Review:Exclude`.

Any setting can be overridden on the command line (`--Section:Key value`) or with an environment variable (`Section__Key=value`).

## Run it in CI

`.github/workflows/review.yml` reviews every pull request that is ready for review (drafts are skipped), plus every later push to it:

1. It checks out the trusted base branch (`tool/`) and the PR's code (`target/`). The PR's code is only read as data and is never built or run, so the API key can't leak to it.
2. It works out the baseline: the point where the PR branched off.
3. It builds the reviewer and runs `--Workflow review --Repo ../target --Base <baseline>`.
4. Findings show up as annotations on the PR. The summary and JSON appear in the job summary, and the files are uploaded as an artifact.
5. The job fails when the verdict is `needs_changes` or `incomplete`.

Setup: add a repository secret called `OPENROUTER_API_KEY` (Settings → Secrets and variables → Actions).

## Evals

The golden dataset in `evals/` measures how accurately the review prompt finds bugs.

```
dotnet run --project src/ReviewAssistant -- --Workflow seed-evals   # build evals/evals.db (no key)
dotnet run --project src/ReviewAssistant -- --Workflow eval         # score the review prompt
```

## Project layout

| Path | What's there |
|---|---|
| `src/ReviewAssistant/` | The app: `Workflows/`, `Tools/`, `Ai/` (providers), `Git/`, `Review/`, `Evals/`, `Tracing/` |
| `prompts/` | Versioned prompts for the review agent and reviewers |
| `evals/` | Golden dataset and scoring |
| `samples/` | A sample project and change for the demo |
| `.github/workflows/` | The CI review |

If you pass a workflow name that doesn't exist (for example `--Workflow help`), the app prints the list of available workflows.
