using System.ClientModel;

namespace ReviewAssistant.Ai;

/// <summary>Turns provider exceptions into one actionable line (no secrets: only status codes and messages).</summary>
public static class ProviderErrors
{
    public static string Describe(Exception ex) => ex switch
    {
        ClientResultException { Status: 401 } => "HTTP 401: the API key was rejected. Check the key in .env or the CI secret.",
        ClientResultException { Status: 402 or 403 } e => $"HTTP {e.Status}: the provider refused the request; usually the key's credit or spending limit is used up.",
        ClientResultException { Status: 404 } => "HTTP 404: unknown model or endpoint. Check Ai:Reviewers Model and the *_BASE_URL settings.",
        ClientResultException { Status: 429 } => "HTTP 429: rate limited by the provider. Retry later or lower Review:MaxParallelCalls.",
        ClientResultException { Status: >= 500 } e => $"HTTP {e.Status}: the provider had an internal error or outage. Retry later.",
        ClientResultException e => $"HTTP {e.Status}: {e.Message}",
        HttpRequestException e => $"network error reaching the provider: {e.Message}",
        TaskCanceledException => "the provider did not answer in time (timeout).",
        _ => $"{ex.GetType().Name}: {ex.Message}",
    };
}
