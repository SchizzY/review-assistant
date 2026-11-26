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
        var repo = config["Repo"] is { Length: > 0 } r ? r : Directory.GetCurrentDirectory();
        var baseline = config["Base"] is { Length: > 0 } b ? b : "HEAD";

        var changes = await GitDiffReader.ReadAsync(repo, baseline, cancellationToken);

        Console.WriteLine($"Repo: {changes.RepoPath}");
        Console.WriteLine($"Base: {changes.Baseline}");
        if (changes.Files.Count == 0)
        {
            Console.WriteLine("No changed C# files.");
            return 0;
        }

        Console.WriteLine($"{changes.Files.Count} changed C# file(s):");
        foreach (var file in changes.Files)
        {
            var renamed = file.OldPath is null ? "" : $" (from {file.OldPath})";
            Console.WriteLine();
            Console.WriteLine($"== {file.Kind}: {file.Path}{renamed}  +{file.AddedLines} -{file.RemovedLines}");

            foreach (var hunk in file.Hunks)
            {
                Console.WriteLine($"   {hunk.Header}");
                foreach (var line in hunk.Lines)
                {
                    // New-file line numbers: what findings will point at.
                    var number = line.NewLine?.ToString() ?? "";
                    var marker = line.Kind switch { LineKind.Added => '+', LineKind.Removed => '-', _ => ' ' };
                    Console.WriteLine($"   {number,5} {marker} {line.Text}");
                }
            }
        }
        return 0;
    }
}
