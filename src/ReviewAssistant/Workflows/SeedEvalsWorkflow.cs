using ReviewAssistant.Evals;

namespace ReviewAssistant.Workflows;

/// <summary>Builds evals/evals.db from the golden dataset. Needs no API key.</summary>
public sealed class SeedEvalsWorkflow : IWorkflow
{
    public Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var evalsDir = FindEvalsDir();
        var result = EvalSeeder.Seed(evalsDir);
        Console.WriteLine(
            $"Seeded {result.DatabasePath}: {result.Cases} cases ({result.CleanCases} clean controls), " +
            $"{result.ExpectedFindings} expected findings.");
        return Task.FromResult(0);
    }

    /// <summary>Walks up from the current folder to find evals/cases.json, so it works from any subfolder of the repo.</summary>
    private static string FindEvalsDir()
    {
        for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory()); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "evals");
            if (File.Exists(Path.Combine(candidate, "cases.json")))
            {
                return candidate;
            }
        }
        throw new InvalidOperationException("Could not find evals/cases.json. Run from inside the repository.");
    }
}
