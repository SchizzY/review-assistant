using Microsoft.Extensions.Configuration;

namespace ReviewAssistant.Git;

/// <summary>Which repo and baseline to review, from --Repo and --Base (defaults: current folder, HEAD).</summary>
public sealed record ReviewTarget(string Repo, string Baseline)
{
    public static ReviewTarget FromConfig(IConfiguration config) => new(
        config["Repo"] is { Length: > 0 } repo ? repo : Directory.GetCurrentDirectory(),
        config["Base"] is { Length: > 0 } baseline ? baseline : "HEAD");
}
