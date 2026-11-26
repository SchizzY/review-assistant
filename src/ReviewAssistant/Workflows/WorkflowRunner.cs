using Microsoft.Extensions.DependencyInjection;

namespace ReviewAssistant.Workflows;

/// <summary>Picks a registered workflow by name and runs it.</summary>
public sealed class WorkflowRunner(IEnumerable<WorkflowInfo> workflows, IServiceProvider services)
{
    public const string DefaultWorkflow = "smoke";

    public async Task<int> RunAsync(string? name, CancellationToken cancellationToken)
    {
        name = string.IsNullOrWhiteSpace(name) ? DefaultWorkflow : name;

        var info = workflows.FirstOrDefault(w => string.Equals(w.Name, name, StringComparison.OrdinalIgnoreCase));
        if (info is null)
        {
            Console.Error.WriteLine($"Unknown workflow '{name}'. Available:");
            foreach (var w in workflows)
            {
                Console.Error.WriteLine($"  {w.Name,-12} {w.Description}");
            }
            return 2;
        }

        var workflow = services.GetRequiredKeyedService<IWorkflow>(info.Name);
        return await workflow.RunAsync(cancellationToken);
    }
}
