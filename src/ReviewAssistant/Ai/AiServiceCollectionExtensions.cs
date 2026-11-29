using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ReviewAssistant.Ai;

public static class AiServiceCollectionExtensions
{
    /// <summary>Registers the configured reviewers. Call once from Program.cs.</summary>
    public static IServiceCollection AddReviewers(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<AiOptions>(config.GetSection(AiOptions.SectionName));
        services.AddSingleton<ChatClientFactory>();

        services.AddSingleton<IReadOnlyList<Reviewer>>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<AiOptions>>().Value;
            var enabled = options.Reviewers
                .Where(r => r.Enabled)
                .Select(r => options.Provider is { } provider ? r with { Provider = provider } : r)
                .ToList();
            if (enabled.Count == 0)
            {
                throw new InvalidOperationException(options.Reviewers.Count == 0
                    ? "No reviewers configured. Add at least one under Ai:Reviewers in appsettings.json."
                    : "Every reviewer is disabled. Set \"Enabled\": true on at least one under Ai:Reviewers.");
            }

            var factory = sp.GetRequiredService<ChatClientFactory>();
            // Mock runs are labelled as such everywhere (output, JSON, traces), so they can't pass for a real model.
            return enabled
                .Select(r => new Reviewer(r.Name, r.Provider == ProviderKind.Mock ? $"mock ({r.Model})" : r.Model, factory.Create(r)))
                .ToList();
        });

        return services;
    }
}
