# Prompts

Every prompt the app sends to a model lives here, versioned in git (our stand-in for a prompt registry such as
LangSmith). Code never hard-codes prompt text; it loads a file from this folder by id.

## Layout

```
prompts/
  agents/              system prompts for agents that orchestrate tools
    review_agent.md    lead review agent: calls review tools per diff part, writes the review
  review/              code review prompts, one file per reviewer style (each backs a review tool)
    claude_basic.md    single-pass review of a git diff
  qa/                  (later) QA / test-generation prompts
```

Name files `<style>.md` inside the folder for their task, e.g. `review/claude_basic.md`, `review/security.md`.
The id is the path without `.md`: `review/claude_basic`.

## File format

1. **Frontmatter** between `---` lines: `id`, `version`, `description`, `inputs`, `output`, `changelog`.
2. **Body**: the prompt text. `{{name}}` placeholders are filled from the listed `inputs` at runtime.

## Changing a prompt

- Bump `version` and add a `changelog` line on any change to the body that can change model behaviour.
- Re-run the eval set (`evals/`) and note the result in the commit message, so a prompt change and its effect on
  quality are reviewed together.
- To try a different approach, add a new file instead of editing one in place, so both can be compared.
