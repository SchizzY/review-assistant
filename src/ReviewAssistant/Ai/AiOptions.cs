namespace ReviewAssistant.Ai;

/// <summary>Bound from the "Ai" section of appsettings.json.</summary>
public sealed class AiOptions
{
    public const string SectionName = "Ai";

    /// <summary>Every model that should review the code. Two or more gives a cross-checked review.</summary>
    public List<ReviewerOptions> Reviewers { get; init; } = [];
}

/// <summary>One reviewer = one provider + one model.</summary>
public sealed class ReviewerOptions
{
    /// <summary>Friendly label shown in output, e.g. "claude" or "gpt".</summary>
    public string Name { get; init; } = "";

    /// <summary>Which adapter to use. See <see cref="ProviderKind"/>.</summary>
    public ProviderKind Provider { get; init; } = ProviderKind.OpenRouter;

    /// <summary>Provider-specific model id, e.g. "anthropic/claude-sonnet-5.5" on OpenRouter.</summary>
    public string Model { get; init; } = "";

    /// <summary>Upper bound on response length.</summary>
    public int MaxOutputTokens { get; init; } = 2048;
}

public enum ProviderKind
{
    OpenRouter,
    Anthropic,
    GitHubModels,
}
