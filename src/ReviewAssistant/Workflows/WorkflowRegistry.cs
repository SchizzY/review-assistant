using System.ComponentModel;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace ReviewAssistant.Workflows;

/// <summary>
/// THE place to register workflows and the tools models may call.
/// Like including routers in a FastAPI app: add a line here, and the rest of the app picks it up.
/// </summary>
public static class WorkflowRegistry
{
    public static IServiceCollection AddWorkflows(this IServiceCollection services)
    {
        // ---- Workflows --------------------------------------------------------------
        // Each one becomes runnable as: dotnet run --project src/ReviewAssistant -- --Workflow <name>
        services.AddWorkflow<SmokeTestWorkflow>("smoke", "Say hello to every configured reviewer (checks keys and providers).");
        services.AddWorkflow<SeedEvalsWorkflow>("seed-evals", "Rebuild evals/evals.db from evals/cases.json (no API key needed).");
        services.AddWorkflow<DiffWorkflow>("diff", "Show changed C# code since a baseline: --Repo <path> --Base <revision> (no AI).");
        // services.AddWorkflow<CodeReviewWorkflow>("review", "...");   // next

        // ---- Tools ------------------------------------------------------------------
        // Plain C# methods exposed to models as callable functions. The [Description]
        // attributes become the tool/parameter descriptions the model sees, and the
        // JSON schema is generated from the method signature.
        // Workflows receive these via IEnumerable<AITool> and pass them in ChatOptions.Tools;
        // the UseFunctionInvocation() middleware in ChatClientFactory runs the calls.
        services.AddSingleton<AITool>(AIFunctionFactory.Create(Tools.GetUtcNow));

        services.AddSingleton<WorkflowRunner>();
        return services;
    }

    /// <summary>
    /// Registers a workflow under a name. It is a "keyed" service, so it (and whatever it depends on,
    /// e.g. AI clients needing API keys) is only created when that workflow is actually run.
    /// </summary>
    private static void AddWorkflow<TWorkflow>(this IServiceCollection services, string name, string description)
        where TWorkflow : class, IWorkflow
    {
        services.AddKeyedTransient<IWorkflow, TWorkflow>(name);
        services.AddSingleton(new WorkflowInfo(name, description));
    }

    /// <summary>Tool implementations. Move to their own files once there are more than a few.</summary>
    private static class Tools
    {
        [Description("Returns the current UTC date and time in ISO 8601 format.")]
        public static string GetUtcNow() => DateTimeOffset.UtcNow.ToString("O");
    }
}
