using Microsoft.Extensions.Configuration;
using ReviewAssistant.Git;

namespace ReviewAssistant.Workflows;

/// <summary>
/// Shows exactly what the reviewer will be given: the changed C# code since a baseline. No AI calls.
/// Usage: dotnet run --project src/ReviewAssistant -- --Workflow diff --Repo &lt;path&gt; --Base &lt;revision&gt;
/// </summary>
public sealed class DiffWorkflow(IConfiguration config) : IWorkflow
{
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var target = ReviewTarget.FromConfig(config);
        var changes = await GitDiffReader.ReadAsync(target.Repo, target.Baseline, target.Exclude, cancellationToken);

        Console.WriteLine($"Repo: {changes.RepoPath}");
        Console.WriteLine($"Base: {changes.Baseline}");
        if (changes.Files.Count == 0)
        {
            Console.WriteLine("No changed C# files.");
            return 0;
        }

        Console.WriteLine($"{changes.Files.Count} changed C# file(s):");
        Console.WriteLine();
        Console.WriteLine(DiffFormatter.Format(changes));
        return 0;
    }
}
