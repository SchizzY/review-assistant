# Solution notes

## Library choice

We went with `Microsoft.Extensions.AI`, Microsoft's official package, which they still keep up to date regularly.
It seems to have been a decent choice. Given more time, I would have researched this more and looked at a few more of my
options, maybe even checked whether a community package was being maintained regularly by well-known people in the community.

## How it works

1. `git diff` from the chosen baseline (`--Base`, default `HEAD`) gives the changed `.cs` files. Paths in `Review:Exclude` are skipped.
2. The diff is split into parts of at most 16,000 characters, so one large change doesn't overload the model.
3. A lead agent (Claude) sees only the list of parts. It calls a review tool (`claude_basic`) for each part, then calls
   `submit_review` to keep, merge or drop the findings and write a short summary.
4. The app writes `summary.md` and `review.json`, prints the summary, and records a trace of every step with token counts and cost.

The review prompt lives in `prompts/review/claude_basic.md` and is versioned in the file itself.

## The quality guard

The guard I chose is that every reviewer reply is checked before it's used:

- The reply has to match a JSON schema (structured output). If it's empty or isn't valid JSON, the app retries once.
- The verdict and every severity must be one of the allowed values, or the reply is rejected with an error instead of being passed on.
- The verdict ("needs changes" or not) is worked out in code from the findings, not taken from the model.

There are some smaller checks too:
- `submit_review` rejects unknown, repeated or missing finding IDs.
- Findings the model marks as "inferred" (depending on code it couldn't see) don't fail the review.
- The report says which parts were actually reviewed.

## Moving from Copilot to Claude

The rest of the code only talks to the `IChatClient` interface from `Microsoft.Extensions.AI`. The one place that knows
about providers is `Ai/ChatClientFactory.cs`, which creates the client for each provider:

- `OpenRouter`: Claude and other models through one key (what we use).
- `Anthropic`: the Claude API directly.
- `GitHubModels`: the GitHub Models endpoint, the Copilot-style option. **This one has never been tested against a live endpoint.**
- `Mock`: offline and deterministic, for demos and runs without a key. It matches a fixed list of code patterns. It isn't a real review.

A team on a Copilot-style setup could start on `GitHubModels` and move to Claude by changing the `Provider` and `Model`
of a reviewer in config. No code changes are needed. Adding a completely new provider means adding it to the `ProviderKind` list and adding one
case to the factory. Nothing else in the app changes.

## Enabling and disabling providers

- Each reviewer in `appsettings.json` (`Ai:Reviewers`) has `"Enabled": true` or `false`.
- `Ai__Provider=<name>` (in `.env` or the environment) or `--Ai:Provider <name>` switches every enabled reviewer to one
  provider without editing the file. For example, `Ai__Provider=Mock` for offline runs.
- Keys come only from `.env`, environment variables, user-secrets or the CI secret, never from the config file.

## Trade-offs

- **OpenRouter instead of the Anthropic API directly.** One key gives access to many models, which made comparing models
  easy. The downside is that the code diff goes through a third party. I set the account to zero-data-retention providers only.
- **Claude Haiku with thinking off.** It was chosen for speed and cost: about 17 seconds and $0.0024 on the sample project.
  A bigger model, or thinking on, might find more, but it would be slower and cost more.
- **Inferred findings don't fail the review.** This cuts false failures, but a real problem could be marked as "verify" instead of "must fix".
- **CI security.** CI uses `pull_request_target`, so the review runs with the settings from `main` and the PR's code is
  only read as data, so the API key can't reach it. The side effect is that a PR's config changes only apply after it's merged.
- **The sample project is our own**, with bugs planted on purpose. On the demo, Claude Haiku found all 6 planted bugs
  and also raised 2 false positives.

## Understanding the code

OOP isn't something I deal with very often, so this project is a bit confusing to some degree, especially managing the
files and knowing whether the quality of the code is at a respectable level.

Given more time, I would have gone through each file more rigorously and understood everything end to end in a lot more
detail.

## Given more time

### CI and providers

I would have liked to adapt the CI pipeline or workflow to use more providers, to test which is the most efficient.
Thankfully, GitHub was good enough for this.

### Testing on a real project

I'd have liked to find an existing C# project where I could push this a bit more to its limits, rather than only
reviewing our own code, where we sabotaged certain files on purpose so it would respond with "needs changes".

### Traces

One thing I'm happy we built is the traces, but I would have drilled down into it more. It's a little messy. It gets the
job done, but I would definitely have worked harder on it.

### The golden dataset

A pretty big focal point of an AI project is the quality of the data you work with: your evaluation dataset, or
"golden dataset". I took a pretty rough approach by telling Claude to go to Stack Overflow and find some common issues.
That isn't a great evaluation harness, but it's a start. Otherwise, I would have found existing projects, checked their
code reviews, found something more attuned to this project, and created a much better quality golden dataset to work with.

### The agent's skills

I would have wanted to make the skills we built for the agent a lot better. I would have liked QA agents that crawl more
of the code base, and, if we had a VM, have it run on the VM and do its own proofing.

I would also have wanted different models to attack different parts of the code base. Generally, you want two to three
models to go through a code base, so something like a workflow or a graph that uses different models with different
skills to get different parts of the code base quite refined.
