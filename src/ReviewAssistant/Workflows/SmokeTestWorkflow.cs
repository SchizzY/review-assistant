using Microsoft.Extensions.AI;
using ReviewAssistant.Ai;

namespace ReviewAssistant.Workflows;

/// <summary>Sends one prompt to every configured reviewer to prove providers and keys work.</summary>
public sealed class SmokeTestWorkflow(IReadOnlyList<Reviewer> reviewers, IEnumerable<AITool> tools) : IWorkflow
{
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var options = new ChatOptions { Tools = [.. tools] };

        foreach (var reviewer in reviewers)
        {
            var response = await reviewer.Client.GetResponseAsync(
                "Say hello in one short sentence and include the current UTC time.", options, cancellationToken);
            Console.WriteLine($"{reviewer.Name} ({reviewer.Model}): {response.Text}");
        }

        return 0;
    }
}
