namespace ReviewAssistant.Workflows;

/// <summary>
/// A unit of work the app can run, e.g. "smoke" or (later) "review".
/// Its name and description are given where it is registered, in <see cref="WorkflowRegistry"/>.
/// Workflows only see provider-agnostic types (<see cref="Ai.Reviewer"/>, AITool), never a concrete provider.
/// </summary>
public interface IWorkflow
{
    /// <summary>Runs the workflow and returns the process exit code (0 = success).</summary>
    Task<int> RunAsync(CancellationToken cancellationToken);
}

/// <summary>Registration entry: how a workflow is named and listed. Cheap to create, unlike the workflow itself.</summary>
public sealed record WorkflowInfo(string Name, string Description);
