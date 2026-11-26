using Microsoft.Extensions.AI;

namespace ReviewAssistant.Ai;

/// <summary>A configured reviewer ready to use: its label plus the provider-agnostic client.</summary>
public sealed record Reviewer(string Name, string Model, IChatClient Client);
