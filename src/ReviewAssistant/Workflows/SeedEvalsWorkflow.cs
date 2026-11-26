using ReviewAssistant.Evals;

namespace ReviewAssistant.Workflows;

/// <summary>Builds evals/evals.db from the golden dataset. Needs no API key.</summary>
public sealed class SeedEvalsWorkflow : IWorkflow
{
    public Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var result = EvalSeeder.Seed(EvalDataset.FindDir());
        Console.WriteLine(
            $"Seeded {result.DatabasePath}: {result.Cases} cases ({result.CleanCases} clean controls), " +
            $"{result.ExpectedFindings} expected findings, {result.Traps} trap(s).");
        return Task.FromResult(0);
    }
}
