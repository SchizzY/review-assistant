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
            if (options.Reviewers.Count == 0)
            {
                throw new InvalidOperationException("No reviewers configured. Add at least one under Ai:Reviewers in appsettings.json.");
            }

            var factory = sp.GetRequiredService<ChatClientFactory>();
            return options.Reviewers
                .Select(r => new Reviewer(r.Name, r.Model, factory.Create(r)))
                .ToList();
        });

        return services;
    }
}
