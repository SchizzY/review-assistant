using Microsoft.Extensions.DependencyInjection;
using ReviewAssistant.Tracing;

namespace ReviewAssistant.Workflows;

/// <summary>Picks a registered workflow by name and runs it inside a trace.</summary>
public sealed class WorkflowRunner(IEnumerable<WorkflowInfo> workflows, IServiceProvider services, Tracer tracer)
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

        try
        {
            // Root span: everything the workflow does (git, model and tool calls) nests under it.
            using var root = tracer.Start("workflow", info.Name);
            try
            {
                var workflow = services.GetRequiredKeyedService<IWorkflow>(info.Name);
                var exitCode = await workflow.RunAsync(cancellationToken);
                root.Set("exit_code", exitCode);
                if (exitCode == 1) root.Fail("workflow exited with code 1");
                return exitCode;
            }
            catch (Exception ex)
            {
                root.Fail(ex);
                throw;
            }
        }
        finally
        {
            // Always print and save the trace, including when the run failed: that's when it's needed most.
            tracer.Finish(info.Name);
        }
    }
}
