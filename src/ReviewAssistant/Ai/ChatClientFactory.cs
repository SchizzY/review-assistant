using System.ClientModel;
using Anthropic;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using OpenAI;
using ReviewAssistant.Tracing;

namespace ReviewAssistant.Ai;

/// <summary>
/// The ONLY place that knows about concrete AI providers.
/// Everything else in the app depends on <see cref="IChatClient"/> and never changes
/// when you swap OpenRouter for Anthropic or GitHub Models.
/// </summary>
public sealed class ChatClientFactory(IConfiguration config, ILoggerFactory loggerFactory, Tracer tracer)
{
    // NAMES of the environment variables that hold each secret (the values come from .env,
    // the real environment, or user-secrets). Like os.environ["..."] / process.env.X.
    // Must match the names in .env.example.
    private const string OpenRouterKeyEnvVar = "OPENROUTER_API_KEY";
    private const string AnthropicKeyEnvVar = "ANTHROPIC_API_KEY";
    private const string GitHubTokenEnvVar = "GITHUB_TOKEN";

    // Endpoints can be overridden with these environment variables (or .env) without a rebuild.
    // Blank or unset = use the default. Not secrets, so they may also go in appsettings.json.
    private const string OpenRouterBaseUrlEnvVar = "OPENROUTER_BASE_URL";
    private const string GitHubModelsBaseUrlEnvVar = "GITHUB_MODELS_BASE_URL";
    private const string AnthropicBaseUrlEnvVar = "ANTHROPIC_BASE_URL";

    private const string DefaultOpenRouterBaseUrl = "https://openrouter.ai/api/v1";
    private const string DefaultGitHubModelsBaseUrl = "https://models.github.ai/inference";
    private const string DefaultAnthropicBaseUrl = "https://api.anthropic.com";

    public IChatClient Create(ReviewerOptions reviewer)
    {
        IChatClient inner = reviewer.Provider switch
        {
            ProviderKind.Mock => new MockChatClient(reviewer.Model),

            // OpenRouter and GitHub Models both speak the OpenAI wire format,
            // so they share the OpenAI adapter with a different endpoint and key.
            ProviderKind.OpenRouter => OpenAiCompatible(
                Endpoint(OpenRouterBaseUrlEnvVar, DefaultOpenRouterBaseUrl), RequireSecret(OpenRouterKeyEnvVar), reviewer.Model),
            ProviderKind.GitHubModels => OpenAiCompatible(
                Endpoint(GitHubModelsBaseUrlEnvVar, DefaultGitHubModelsBaseUrl), RequireSecret(GitHubTokenEnvVar), reviewer.Model),

            ProviderKind.Anthropic => new AnthropicClient
                {
                    ApiKey = RequireSecret(AnthropicKeyEnvVar),
                    BaseUrl = Endpoint(AnthropicBaseUrlEnvVar, DefaultAnthropicBaseUrl).OriginalString,
                }
                .AsIChatClient(reviewer.Model, reviewer.MaxOutputTokens),

            _ => throw new NotSupportedException($"Provider '{reviewer.Provider}' is not supported."),
        };

        // Middleware pipeline, applied to every provider the same way (like Express/Koa middleware).
        // Add retries, fallback, caching or OpenTelemetry here later without touching callers.
        return inner
            .AsBuilder()
            .UseLogging(loggerFactory)
            // Runs tool calls the model asks for (tools are registered in Workflows/WorkflowRegistry.cs)
            // and sends the results back, looping until the model gives a final answer.
            .UseFunctionInvocation(loggerFactory, configure: f =>
            {
                f.AllowConcurrentInvocation = true;    // several tool calls in one turn run in parallel
                f.MaximumIterationsPerRequest = 20;    // hard stop on model <-> tool round trips
            })
            .ConfigureOptions(o =>
            {
                // Defaults per reviewer; a caller's explicit value wins.
                o.MaxOutputTokens ??= reviewer.MaxOutputTokens;
                o.Reasoning ??= new ReasoningOptions { Effort = reviewer.ReasoningEffort };
            })
            // Innermost: traces each request actually sent to the provider (see Tracing/).
            .Use(client => new TracingChatClient(client, tracer, reviewer))
            .Build();
    }

    private static IChatClient OpenAiCompatible(Uri endpoint, string apiKey, string model) =>
        new OpenAIClient(new ApiKeyCredential(apiKey), new OpenAIClientOptions { Endpoint = endpoint })
            .GetChatClient(model)
            .AsIChatClient();

    private Uri Endpoint(string envVar, string defaultUrl)
    {
        var value = config[envVar] is { Length: > 0 } configured ? configured : defaultUrl;
        return Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
            ? uri
            : throw new InvalidOperationException($"'{envVar}' must be an absolute https URL, got '{value}'.");
    }

    private string RequireSecret(string key) =>
        config[key] is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException(
                $"Missing secret '{key}'. Add it to .env (see .env.example), set it as an environment variable, " +
                $"or run: dotnet user-secrets set {key} <value>");
}
