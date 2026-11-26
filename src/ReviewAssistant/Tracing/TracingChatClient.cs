using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;
using ReviewAssistant.Ai;

namespace ReviewAssistant.Tracing;

/// <summary>
/// Middleware that records every request actually sent to a provider: duration, tokens, cost, finish reason,
/// which tools the model asked to call, and errors. Sits innermost in the pipeline (see ChatClientFactory),
/// so each round trip of a tool loop is its own span.
/// </summary>
public sealed class TracingChatClient(IChatClient inner, Tracer tracer, ReviewerOptions reviewer) : DelegatingChatClient(inner)
{
    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var list = messages as IList<ChatMessage> ?? messages.ToList();
        using var span = tracer.Start("model", $"{reviewer.Name}: {list.Count} msg(s), {list.Sum(m => m.Text.Length)} chars", reviewer.Model);
        if (options?.Tools is { Count: > 0 } tools) span.Set("tools_offered", string.Join(", ", tools.Select(t => t.Name)));
        if (options?.Reasoning?.Effort is { } effort) span.Set("reasoning_effort", effort);
        if (options?.MaxOutputTokens is { } max) span.Set("max_output_tokens", max);
        try
        {
            var response = await base.GetResponseAsync(list, options, cancellationToken);
            Record(span, response);
            return response;
        }
        catch (Exception ex)
        {
            span.Fail(ex);
            throw;
        }
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var span = tracer.Start("model", $"{reviewer.Name}: streaming", reviewer.Model);
        var updates = new List<ChatResponseUpdate>();
        await foreach (var update in base.GetStreamingResponseAsync(messages, options, cancellationToken))
        {
            updates.Add(update);
            yield return update;
        }
        Record(span, updates.ToChatResponse());
    }

    private void Record(TraceSpan span, ChatResponse response)
    {
        span.SetUsage(response.Usage?.InputTokenCount, response.Usage?.OutputTokenCount,
            reviewer.InputUsdPerMillionTokens, reviewer.OutputUsdPerMillionTokens);
        span.Set("finish_reason", response.FinishReason);

        var calls = response.Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>().ToList();
        if (calls.Count > 0)
        {
            span.Set("tool_calls", string.Join("; ", calls.Select(c =>
                $"{c.Name}({string.Join(", ", (c.Arguments ?? new Dictionary<string, object?>()).Select(a => $"{a.Key}={a.Value}"))})")));
        }
        if (response.Text.Length > 0) span.Set("output", response.Text);
        if (calls.Count == 0 && string.IsNullOrWhiteSpace(response.Text)) span.Fail($"empty reply (finish reason: {response.FinishReason})");
    }
}
