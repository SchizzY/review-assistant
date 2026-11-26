using System.Diagnostics;
using System.Text;

namespace ReviewAssistant.Git;

/// <summary>
/// Gets the changed C# code in a local repository by running the git CLI (like subprocess.run in Python).
/// git is already on every dev machine and CI runner, so no native library is needed.
/// </summary>
public static class GitDiffReader
{
    /// <summary>
    /// Changes between <paramref name="baseline"/> and the working tree (committed + staged + unstaged edits),
    /// limited to *.cs files. New files are only included once they are tracked (git add).
    /// </summary>
    /// <param name="baseline">Any git revision: HEAD, main, origin/main, a tag or a commit SHA.</param>
    /// <param name="exclude">Glob patterns of paths to leave out (e.g. test fixtures with deliberate bugs).</param>
    public static async Task<ChangeSet> ReadAsync(
        string repoPath, string baseline, IReadOnlyList<string> exclude, CancellationToken cancellationToken)
    {
        var repo = Path.GetFullPath(repoPath);
        if (!Directory.Exists(repo))
        {
            throw new InvalidOperationException($"Repository folder '{repo}' does not exist.");
        }

        // Fail early with a clear message if this isn't a repo or the baseline doesn't exist.
        await RunGitAsync(repo, cancellationToken, "rev-parse", "--is-inside-work-tree");
        string baselineCommit;
        try
        {
            baselineCommit = (await RunGitAsync(repo, cancellationToken, "rev-parse", "--verify", "--quiet", "--end-of-options", baseline + "^{commit}")).Trim();
        }
        catch (InvalidOperationException)
        {
            throw new InvalidOperationException(
                $"Baseline '{baseline}' is not a commit in '{repo}'. Use a branch, tag, SHA or HEAD~N (try: git log --oneline).");
        }

        // Pathspecs: every *.cs file, minus the excluded globs (git's ":(exclude,glob)" pathspec magic).
        // Patterns come from config, never from the reviewed repo; one starting with ':' would be read as magic, so refuse it.
        if (exclude.FirstOrDefault(p => p.StartsWith(':')) is { } bad)
        {
            throw new InvalidOperationException($"Review:Exclude pattern '{bad}' must not start with ':'.");
        }
        string[] pathspecs = ["*.cs", .. exclude.Select(p => ":(exclude,glob)" + p)];

        string[] args =
        [
            "-c", "core.quotePath=false",   // keep non-ASCII file names readable
            "diff",
            "--no-color", "--no-ext-diff",  // plain output, ignore any user-configured diff tools
            "--no-textconv",                // never run text converters named in the (untrusted) repo's .gitattributes
            "--find-renames",
            "--unified=3",                  // 3 lines of context around each change
            "--end-of-options", baseline,   // the baseline can never be mistaken for an option
            "--", .. pathspecs,
        ];
        var diff = await RunGitAsync(repo, cancellationToken, args);

        return new ChangeSet(repo, baseline, baselineCommit, UnifiedDiffParser.Parse(diff));
    }

    /// <summary>Runs git in <paramref name="repo"/> without a shell and returns stdout; throws with stderr on failure.</summary>
    internal static async Task<string> RunGitAsync(string repo, CancellationToken cancellationToken, params string[] args)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = repo,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        // ArgumentList passes each argument as-is: no shell, so no quoting or injection issues.
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new InvalidOperationException("Could not start git.");
        }
        catch (System.ComponentModel.Win32Exception)
        {
            throw new InvalidOperationException("git was not found on PATH. Install git or add it to PATH.");
        }

        using (process)
        {
            // Read both streams at once so a full stderr buffer can't block git.
            var stdout = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var stderr = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);

            if (process.ExitCode != 0)
            {
                var error = (await stderr).Trim();
                throw new InvalidOperationException(
                    $"git {string.Join(' ', args)} failed in '{repo}' (exit {process.ExitCode})" +
                    (error.Length > 0 ? $": {error}" : ". Is this a git repository, and does the baseline exist?"));
            }
            return await stdout;
        }
    }
}
