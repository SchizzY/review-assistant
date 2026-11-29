using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using ReviewAssistant.Prompts;
using ReviewAssistant.Tools;

namespace ReviewAssistant.Workflows;

/// <summary>
/// THE place to register workflows and the tools models may call.
/// Like including routers in a FastAPI app: add a line here, and the rest of the app picks it up.
/// Tool implementations live in the Tools/ folder.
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
        services.AddWorkflow<ReviewWorkflow>("review", "AI review of changed C# code since a baseline: --Repo <path> --Base <revision>.");
        services.AddWorkflow<DemoWorkflow>("demo", "Review a bundled sample change (samples/); add --Ai:Provider Mock to run offline.");
        services.AddWorkflow<EvalWorkflow>("eval", "Score a review skill against the golden dataset in evals/: [--Eval:Tool claude_basic] [--Eval:Case <filter>].");

        // ---- Review tools -----------------------------------------------------------
        // The ONLY tools the review lead model can call. Each runs a prompt from prompts/review/
        // over the diff, which the workflow passes in. Add a review style: a prompt file + a PromptReviewTool subclass + a line here.
        services.AddSingleton<PromptLibrary>();
        services.AddReviewTool<ClaudeBasicReviewTool>();

        // ---- General tools ----------------------------------------------------------
        // Plain C# methods exposed to models. [Description] text is what the model reads and the
        // JSON schema comes from the method signature. Workflows receive these via IEnumerable<AITool>.
        services.AddSingleton<AITool>(AIFunctionFactory.Create(ClockTools.GetUtcNow));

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

    private static void AddReviewTool<TTool>(this IServiceCollection services) where TTool : class, IReviewTool =>
        services.AddSingleton<IReviewTool, TTool>();
}
