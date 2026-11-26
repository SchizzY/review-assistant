using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;

namespace ReviewAssistant.Ai;

/// <summary>
/// Offline, deterministic provider for demos, tests and CI without an API key (Provider "Mock").
/// It implements the same <see cref="IChatClient"/> as the real providers, so nothing else in the app changes,
/// and it plays every role in the review flow:
/// - reviewer (JSON response format requested): applies fixed pattern rules to the added lines of the diff
///   and returns a report in the review output contract;
/// - lead agent (review tools offered): calls each review tool once per part, then submit_review keeping
///   every finding id;
/// - anything else (e.g. the smoke workflow): calls the first offered tool once, then answers in text.
/// Same input, same output: no randomness, no network, no cost.
/// </summary>
public sealed partial class MockChatClient(string model) : IChatClient
{
    private const string SubmitTool = "submit_review";
    private readonly ChatClientMetadata _metadata = new("mock", defaultModelId: model);

    // Pattern rules: deliberately simple and obvious. Severity follows the review prompt's table.
    private static readonly (Regex Pattern, string Severity, string Title, string Trigger, string Fix)[] Rules =
    [
        (SqlConcat(), "blocker", "SQL built by string concatenation",
            "Any caller-supplied value containing a quote, e.g. ' OR 1=1 --.", "Use a parameterized command (@name + Parameters.Add)."),
        (HardcodedPassword(), "blocker", "Credential hard-coded in source",
            "Anyone with read access to the repository or the build output.", "Load it from configuration or a secret store."),
        (BlockingResult(), "blocker", "Blocking on async code with .Result/.Wait()",
            "Called on a thread with a synchronization context (ASP.NET, UI), it deadlocks.", "Make the caller async and await the task."),
        (AsyncVoid(), "major", "async void method",
            "Any exception thrown after the first await crashes the process; callers can't await it.", "Return Task instead of void."),
        (EmptyCatch(), "major", "Exception swallowed by an empty catch",
            "Any failure in the try block is silently ignored and reported as success.", "Log and rethrow, or handle the specific exception."),
        (ThrowEx(), "minor", "throw ex resets the stack trace",
            "Any exception caught here loses its original throw site.", "Use throw; instead of throw ex;."),
        (NewHttpClient(), "minor", "HttpClient created per call",
            "Under load, sockets are exhausted.", "Reuse one HttpClient or use IHttpClientFactory."),
        (DateTimeNow(), "minor", "DateTime.Now used",
            "Local time jumps with daylight saving changes and differs per server.", "Use DateTime.UtcNow, or Stopwatch for timing."),
    ];

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var history = messages.ToList();
        var tools = options?.Tools?.OfType<AIFunction>().ToList() ?? [];

        var message =
            options?.ResponseFormat is ChatResponseFormatJson ? new ChatMessage(ChatRole.Assistant, Review(history))
            : tools.Any(t => t.Name == SubmitTool) ? Lead(history, tools)
            : tools.Count > 0 ? Generic(history, tools[0])
            : new ChatMessage(ChatRole.Assistant, $"[mock:{model}] received {history.LastOrDefault()?.Text.Length ?? 0} chars.");

        return Task.FromResult(new ChatResponse(message)
        {
            ModelId = model,
            FinishReason = message.Contents.OfType<FunctionCallContent>().Any() ? ChatFinishReason.ToolCalls : ChatFinishReason.Stop,
        });
    }

    /// <summary>Reviewer role: run the rules over the added lines ("   12 + code") of each file in the prompt.</summary>
    private static string Review(List<ChatMessage> history)
    {
        var prompt = history.LastOrDefault(m => m.Role == ChatRole.User)?.Text ?? "";
        var findings = new List<object>();
        var blocking = false;
        string? file = null;

        foreach (var raw in prompt.Split('\n'))
        {
            var line = raw.TrimEnd('\r');   // the diff is formatted with the platform's line endings
            if (FileHeader().Match(line) is { Success: true } header)
            {
                file = header.Groups["path"].Value;
                continue;
            }
            if (file is null || AddedLine().Match(line) is not { Success: true } added)
            {
                continue;
            }

            var code = added.Groups["code"].Value;
            foreach (var rule in Rules.Where(r => r.Pattern.IsMatch(code)))
            {
                findings.Add(new
                {
                    severity = rule.Severity, file, line = int.Parse(added.Groups["n"].Value), title = rule.Title,
                    trigger = rule.Trigger, evidence = $"`{code.Trim()}` (matched mock rule: {rule.Title})",
                    fix = rule.Fix, inferred = false,
                });
                blocking |= rule.Severity is "blocker" or "major";
                break;   // one finding per line
            }
        }

        return JsonSerializer.Serialize(new
        {
            verdict = blocking ? "FINDINGS" : "CLEAN",
            summary = $"[mock] {findings.Count} issue(s) found by fixed pattern rules.",
            findings,
            not_ours = Array.Empty<object>(),
            @checked = new[] { $"[mock] {Rules.Length} pattern rules over the added lines" },
        });
    }

    /// <summary>Lead role: review every part, then submit every finding id. Driven by what's already in the history.</summary>
    private static ChatMessage Lead(List<ChatMessage> history, List<AIFunction> tools)
    {
        var calls = history.SelectMany(m => m.Contents).OfType<FunctionCallContent>().ToList();
        var results = history.SelectMany(m => m.Contents).OfType<FunctionResultContent>().ToList();

        if (calls.Any(c => c.Name == SubmitTool))
        {
            return new ChatMessage(ChatRole.Assistant, "[mock] Review submitted.");
        }

        var reviewTool = tools.FirstOrDefault(t => t.Name != SubmitTool);
        if (reviewTool is not null && calls.Count == 0)
        {
            var request = history.LastOrDefault(m => m.Role == ChatRole.User)?.Text ?? "";
            var parts = PartCount().Match(request) is { Success: true } m ? int.Parse(m.Groups[1].Value) : 1;
            return new ChatMessage(ChatRole.Assistant, [.. Enumerable.Range(1, parts).Select(p =>
                (AIContent)new FunctionCallContent($"mock-review-{p}", reviewTool.Name, new Dictionary<string, object?> { ["part"] = p }))]);
        }

        var ids = results.SelectMany(r => FindingId().Matches(r.Result?.ToString() ?? "").Select(x => x.Groups[1].Value)).Distinct().ToList();
        var keep = ids.Select(id => new Dictionary<string, object?> { ["id"] = id }).ToList();
        return new ChatMessage(ChatRole.Assistant, [new FunctionCallContent("mock-submit", SubmitTool, new Dictionary<string, object?>
        {
            ["summary"] = $"[mock] Offline review: {ids.Count} finding(s) from fixed pattern rules, all kept. Not an AI judgement.",
            ["keep"] = keep,
            ["drop"] = new List<object>(),
        })]);
    }

    /// <summary>Any other tool use (e.g. the smoke workflow): call the first tool once, then answer with its result.</summary>
    private ChatMessage Generic(List<ChatMessage> history, AIFunction tool)
    {
        var results = history.SelectMany(m => m.Contents).OfType<FunctionResultContent>().ToList();
        return results.Count == 0
            ? new ChatMessage(ChatRole.Assistant, [new FunctionCallContent("mock-call-1", tool.Name)])
            : new ChatMessage(ChatRole.Assistant, $"[mock:{model}] Tool said: {string.Join(", ", results.Select(r => r.Result))}");
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var response = await GetResponseAsync(messages, options, cancellationToken);
        foreach (var update in response.ToChatResponseUpdates())
        {
            yield return update;
        }
    }

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceKey is null && serviceType == typeof(ChatClientMetadata) ? _metadata
        : serviceKey is null && serviceType.IsInstanceOfType(this) ? this
        : null;

    public void Dispose() { }

    [GeneratedRegex(@"^=== \w+: (?<path>.+?)(?: \(from .+\))?  \+\d+ -\d+$")] private static partial Regex FileHeader();
    [GeneratedRegex(@"^\s*(?<n>\d+) \+ (?<code>.*)$")] private static partial Regex AddedLine();
    [GeneratedRegex(@"split into (\d+) part")] private static partial Regex PartCount();
    [GeneratedRegex("\"id\"\\s*:\\s*\"(p\\d+-[^\"]+)\"")] private static partial Regex FindingId();

    [GeneratedRegex("\"\\s*(SELECT|INSERT|UPDATE|DELETE)\\b[^\"]*\"\\s*\\+|'\"\\s*\\+\\s*\\w+\\s*\\+\\s*\"'", RegexOptions.IgnoreCase)] private static partial Regex SqlConcat();
    [GeneratedRegex(@"(?i)password\s*=\s*[^;""\s]{3,}")] private static partial Regex HardcodedPassword();
    [GeneratedRegex(@"\.Result\b|\.Wait\(\)")] private static partial Regex BlockingResult();
    [GeneratedRegex(@"\basync\s+void\s+\w+\s*\((?!\s*object\s+sender)")] private static partial Regex AsyncVoid();
    [GeneratedRegex(@"catch\s*(\([^)]*\))?\s*\{\s*\}")] private static partial Regex EmptyCatch();
    [GeneratedRegex(@"\bthrow\s+\w+\s*;")] private static partial Regex ThrowEx();
    // Not on static fields: one shared HttpClient is the correct pattern.
    [GeneratedRegex(@"^(?!.*\bstatic\b).*new\s+HttpClient\s*\(")] private static partial Regex NewHttpClient();
    [GeneratedRegex(@"\bDateTime\.Now\b")] private static partial Regex DateTimeNow();
}
