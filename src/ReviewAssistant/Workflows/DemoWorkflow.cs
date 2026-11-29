using Microsoft.Extensions.DependencyInjection;
using ReviewAssistant.Git;
using ReviewAssistant.Tracing;

namespace ReviewAssistant.Workflows;

/// <summary>
/// One-command demo on the bundled sample project (samples/): builds a throwaway git repo with
/// samples/SampleShop as the committed baseline and samples/SampleShop.change applied on top (uncommitted),
/// then reviews it exactly like the review workflow. Add --Ai:Provider Mock to run it offline without a key.
/// </summary>
public sealed class DemoWorkflow(IServiceProvider services, Tracer tracer) : IWorkflow
{
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        tracer.State("prepare-demo");
        var samples = FindSamplesDir();
        var repo = Path.Combine(Path.GetTempPath(), $"review-assistant-demo-{tracer.RunId}");

        CopyDirectory(Path.Combine(samples, "SampleShop"), repo);
        await Git(repo, cancellationToken, "init", "-q");
        await Git(repo, cancellationToken, "add", "-A");
        // Identity and signing set per command, so the user's global git config (e.g. commit signing) can't interfere.
        await Git(repo, cancellationToken, "-c", "user.name=review-demo", "-c", "user.email=review-demo@example.invalid",
            "-c", "commit.gpgsign=false", "commit", "-q", "-m", "SampleShop baseline");

        CopyDirectory(Path.Combine(samples, "SampleShop.change"), repo);
        await Git(repo, cancellationToken, "add", "-A");   // so new files show up in the diff
        Console.WriteLine($"Demo repo: {repo} (baseline committed; the sample change is staged, inspect it with: git -C \"{repo}\" diff HEAD)");

        var review = ActivatorUtilities.CreateInstance<ReviewWorkflow>(services);
        return await review.ReviewAsync(new ReviewTarget(repo, "HEAD", []), cancellationToken);
    }

    private static Task<string> Git(string repo, CancellationToken cancellationToken, params string[] args) =>
        GitDiffReader.RunGitAsync(repo, cancellationToken, ["-c", "core.autocrlf=false", .. args]);

    private static void CopyDirectory(string from, string to)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

    /// <summary>Walks up from the current folder to find samples/SampleShop, so it works from any subfolder of the repo.</summary>
    private static string FindSamplesDir()
    {
        for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory()); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "samples");
            if (Directory.Exists(Path.Combine(candidate, "SampleShop")) && Directory.Exists(Path.Combine(candidate, "SampleShop.change")))
            {
                return candidate;
            }
        }
        throw new InvalidOperationException("Could not find samples/SampleShop. Run from inside the repository.");
    }
}
