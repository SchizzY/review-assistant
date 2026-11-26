using Microsoft.Extensions.AI;

namespace ReviewAssistant.Ai;

/// <summary>Bound from the "Ai" section of appsettings.json.</summary>
public sealed class AiOptions
{
    public const string SectionName = "Ai";

    /// <summary>Every model that should review the code. Two or more gives a cross-checked review.</summary>
    public List<ReviewerOptions> Reviewers { get; init; } = [];

    /// <summary>
    /// Optional: switch every enabled reviewer to this provider without editing the list,
    /// e.g. Ai__Provider=Mock for an offline demo or a CI run without a key.
    /// </summary>
    public ProviderKind? Provider { get; init; }
}

/// <summary>One reviewer = one provider + one model. A record, so a copy with another provider is one `with`.</summary>
public sealed record ReviewerOptions
{
    /// <summary>Turn a reviewer off without deleting it: "Enabled": false, or Ai__Reviewers__0__Enabled=false.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Friendly label shown in output, e.g. "claude" or "gpt".</summary>
    public string Name { get; init; } = "";

    /// <summary>Which adapter to use. See <see cref="ProviderKind"/>.</summary>
    public ProviderKind Provider { get; init; } = ProviderKind.OpenRouter;

    /// <summary>Provider-specific model id, e.g. "anthropic/claude-sonnet-5.5" on OpenRouter.</summary>
    public string Model { get; init; } = "";

    /// <summary>Upper bound on response length.</summary>
    public int MaxOutputTokens { get; init; } = 2048;

    /// <summary>
    /// How hard a reasoning model thinks before answering: None, Low, Medium, High or ExtraHigh.
    /// Thinking tokens count against <see cref="MaxOutputTokens"/>, so high effort can use the whole budget
    /// before any answer is written (finish reason "length"). Ignored by models that don't reason.
    /// </summary>
    public ReasoningEffort ReasoningEffort { get; init; } = ReasoningEffort.Low;

    /// <summary>Price in USD per million input tokens, for cost in traces. Optional; copy from the provider's price list.</summary>
    public decimal? InputUsdPerMillionTokens { get; init; }

    /// <summary>Price in USD per million output tokens (including reasoning tokens), for cost in traces. Optional.</summary>
    public decimal? OutputUsdPerMillionTokens { get; init; }
}

public enum ProviderKind
{
    OpenRouter,
    Anthropic,
    GitHubModels,
    /// <summary>Offline and deterministic: no key, no network, no cost. See MockChatClient.</summary>
    Mock,
}
