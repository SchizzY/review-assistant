using System.ClientModel;

namespace ReviewAssistant.Ai;

/// <summary>
/// Turns provider exceptions into one actionable line: our hint for the status code plus the provider's own
/// explanation (trimmed). No secrets: only status codes and the provider's error text.
/// </summary>
public static class ProviderErrors
{
    private const int MaxDetailChars = 300;

    public static string Describe(Exception ex) => ex switch
    {
        ClientResultException { Status: 401 } e => With(e, "HTTP 401: the API key was rejected. Check the key in .env or the CI secret."),
        ClientResultException { Status: 402 or 403 } e => With(e, $"HTTP {e.Status}: the provider refused the request; usually the key's credit or spending limit is used up."),
        ClientResultException { Status: 404 } e => With(e, "HTTP 404: the model or endpoint is not available. Check Ai:Reviewers Model, the *_BASE_URL settings and the provider account's settings."),
        ClientResultException { Status: 429 } e => With(e, "HTTP 429: rate limited by the provider. Retry later or lower Review:MaxParallelCalls."),
        ClientResultException { Status: >= 500 } e => With(e, $"HTTP {e.Status}: the provider had an internal error or outage. Retry later."),
        ClientResultException e => With(e, $"HTTP {e.Status}."),
        HttpRequestException e => $"network error reaching the provider: {e.Message}",
        TaskCanceledException => "the provider did not answer in time (timeout).",
        _ => $"{ex.GetType().Name}: {ex.Message}",
    };

    /// <summary>The SDK's message is "HTTP 404 (: )" followed by the provider's body; keep the body, on one line.</summary>
    private static string With(ClientResultException e, string hint)
    {
        var lines = e.Message.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var detail = string.Join(' ', lines.Skip(1));
        if (detail.Length == 0) return hint;
        if (detail.Length > MaxDetailChars) detail = detail[..MaxDetailChars] + "...";
        return $"{hint} Provider says: {detail}";
    }
}
