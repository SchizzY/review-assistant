using System.Text.RegularExpressions;

namespace ReviewAssistant.Prompts;

/// <summary>A prompt file from prompts/: its id, version and body text.</summary>
public sealed partial record PromptTemplate(string Id, int Version, string Body)
{
    [GeneratedRegex(@"\{\{(\w+)\}\}")]
    private static partial Regex Placeholder();

    /// <summary>
    /// Fills {{name}} placeholders in one pass, so text inside a value (e.g. a diff containing "{{x}}")
    /// is never treated as a placeholder. Every placeholder must have a value.
    /// </summary>
    public string Render(IReadOnlyDictionary<string, string> values) =>
        Placeholder().Replace(Body, m => values.TryGetValue(m.Groups[1].Value, out var value)
            ? value
            : throw new InvalidOperationException($"Prompt '{Id}' needs a value for '{{{{{m.Groups[1].Value}}}}}'."));
}

/// <summary>
/// Loads prompts from the prompts/ folder copied next to the app (see the csproj), so the same files
/// are used locally and in CI. A prompt's id is its path without ".md", e.g. "review/claude_basic".
/// </summary>
public sealed partial class PromptLibrary
{
    [GeneratedRegex(@"^[a-z0-9_\-]+(/[a-z0-9_\-]+)*$")]
    private static partial Regex ValidId();

    private readonly string _root = Path.Combine(AppContext.BaseDirectory, "prompts");

    public PromptTemplate Load(string id)
    {
        // Ids come from code, but validate anyway so an id can never escape the prompts folder.
        if (!ValidId().IsMatch(id))
        {
            throw new InvalidOperationException($"Invalid prompt id '{id}'.");
        }

        var path = Path.Combine(_root, id + ".md");
        if (!File.Exists(path))
        {
            throw new InvalidOperationException($"Prompt '{id}' not found at {path}.");
        }

        var (frontmatter, body) = SplitFrontmatter(File.ReadAllText(path).ReplaceLineEndings("\n"));
        var version = frontmatter.TryGetValue("version", out var v) && int.TryParse(v, out var n) ? n
            : throw new InvalidOperationException($"Prompt '{id}' needs an integer 'version' in its frontmatter.");
        return new PromptTemplate(id, version, body.Trim());
    }

    /// <summary>Reads the top-level "key: value" lines between the leading --- markers. Nested YAML is ignored.</summary>
    private static (Dictionary<string, string> Frontmatter, string Body) SplitFrontmatter(string text)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!text.StartsWith("---\n", StringComparison.Ordinal))
        {
            return (values, text);
        }

        var end = text.IndexOf("\n---\n", 4, StringComparison.Ordinal);
        if (end < 0)
        {
            return (values, text);
        }

        foreach (var line in text[4..end].Split('\n'))
        {
            var colon = line.IndexOf(':');
            if (colon > 0 && !char.IsWhiteSpace(line[0]) && line[0] != '-')
            {
                var value = line[(colon + 1)..];
                var comment = value.IndexOf(" #", StringComparison.Ordinal);
                values[line[..colon].Trim()] = (comment >= 0 ? value[..comment] : value).Trim();
            }
        }
        return (values, text[(end + 5)..]);
    }
}
