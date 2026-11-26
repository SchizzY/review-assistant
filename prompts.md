# Prompt Log

Prompts given to Claude Code while building this project, recorded automatically by a `UserPromptSubmit` hook.

## 2026-11-26 (recording started)

Okay from here onwards I want you to record my prompts to you.

Just in this thread.

We will commit the prompts to the repo as well. Since it's a requirement

## 2026-11-26 15:51:35

Fantastic, Okay we'll start with research. I have not written C# professionally ever so this is new to me. 

I did a quick google and two frameworks caught my eye for my version of langgraph (python/typescript)

So I came from Typescript mainly, python recently. My knowledge lives there.

Here are some official options

• Microsoft Agent Framework. This is Microsoft's unified successor to Semantic Kernel and AutoGen. It natively supports graph-based workflows where agents and functions connect via typed edges, offering human-in-the-loop approvals, durable execution, and OpenTelemetry observability directly in C#.
• Microsoft Semantic Kernel. Available via NuGet (Microsoft.SemanticKernel), this framework uses a plugin and planner architecture with built-in memory abstractions. It also includes an experimental Process Framework for building stateful, step-by-step workflows in .NET.

I avoided tryAGI which is a community langgraph port for now - it sounds interesting but enterprise isn't a game. Let's keep it proven and tested.

## 2026-11-26 15:56:34

I planned on openrouter. Since it can use anthopic API key, my fear is when/if we want to change providers down the line or since this is a review product having it all on a single provider for review instead of multiple could still allow cracks. Look at pstack for instance it won't do a final review without 2 or more providers. As an example from xSI

No where I could see focused on Anthropic SDK but rather ability to use claude api.

## 2026-11-26 15:58:28

openrouter has ZDR and it becomes a single failure however is there more adapters we can change quickly?

We could write a generic adapter and from that single point if we want to change models or modules from openrouter -> anthropic SDK it's all contained in a single area while the rest works as it had before?

## 2026-11-26 16:01:49

Okay nice, well since we're not using VS, we need to scaffold a basic .net C# project. Please keep it boiler plate to start a hello world. 

Also to confirm `Microsoft.Extensions.AI.OpenAI` works natively with co-pilot right? Say they want to start with co-pilot and then move over?

## 2026-11-26 16:09:50

Okay let's build out the model initialization. 

Mind building on some boiler plate and throwing some documentation my way to read up about it?

## 2026-11-26 16:11:12

Also some advice/info on what type of folder structure we're looking to work with. Used to fastAPI, main -> router -> controller -> resource

TypeScript bazillion different ways.

## 2026-11-26 16:17:53

```
    private const string OpenRouterKey = "OPENROUTER_API_KEY";
    private const string AnthropicKey = "ANTHROPIC_API_KEY";
    private const string GitHubToken = "GITHUB_TOKEN";
```

Let's go ahead and create the .env - like in python having env_local and ts .env.example do we have the same for C#?

## 2026-11-26 16:49:23

we need to update these to use the env's

```
    private const string OpenRouterKey = "OPENROUTER_API_KEY";
    private const string AnthropicKey = "ANTHROPIC_API_KEY";
    private const string GitHubToken = "GITHUB_TOKEN";
```

## 2026-11-26 16:51:35

```
    private static readonly Uri OpenRouterEndpoint = new("https://openrouter.ai/api/v1");
    private static readonly Uri GitHubModelsEndpoint = new("https://models.github.ai/inference");
```

env's as well please to make it easier to update and redeploy faster if they change.

## 2026-11-26 16:53:49

Okay then we need to build a workflow file, this is where we'll specify the workflows, where we'll register tool calls and such later on down the line.

## 2026-11-26 19:21:56

Confirming this is the same as us creating that first chain?

## 2026-11-26 19:23:05

For now, let's also remove the mock stuff. I'll be providing a real open router key later on.

Just so the workspace can remain clean and I can understand what is real and what we've just mocked.

## 2026-11-26 19:26:07

Okay, I got a real API key in here, For now, let's use a deep sea flash model so to keep it cheap.

## 2026-11-26 19:30:26

All right, usually I think now we'd be wanting to create a golden data set.

However, that may be quite tough. I think if you could just scour Stack Overflow for some good coding examples that we can create like an eval data set on.

Let's create a seed for this so we can create a SQLite database for something like this.

## 2026-11-26 19:38:18

`Analyzes a local C# repository and focuses on changed code since a baseline of your choice`

Okay so we're we'll use a local git repo. We'll need it to do a git diff

So we'll need a way to feed in the git diff of a project. For now let's just get the input done here. 

We'll start very basic and just have the diff be checked.

## 2026-11-26 19:41:59

Nice, okay so let's init git here, have we been making commits? if not that's fine commit what we have. We'll make a few more changes then check the diff viewer okay.
