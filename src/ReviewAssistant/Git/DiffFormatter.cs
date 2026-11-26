using System.Text;

namespace ReviewAssistant.Git;

/// <summary>
/// Renders a <see cref="ChangeSet"/> as text with new-file line numbers, the form both people (the diff workflow)
/// and models (the review prompt) read. Findings point at these numbers.
/// </summary>
public static class DiffFormatter
{
    public static string Format(ChangeSet changes)
    {
        var sb = new StringBuilder();
        foreach (var file in changes.Files)
        {
            var renamed = file.OldPath is null ? "" : $" (from {file.OldPath})";
            sb.AppendLine($"=== {file.Kind}: {file.Path}{renamed}  +{file.AddedLines} -{file.RemovedLines}");

            foreach (var hunk in file.Hunks)
            {
                sb.AppendLine(hunk.Header);
                foreach (var line in hunk.Lines)
                {
                    var number = line.NewLine?.ToString() ?? "";
                    var marker = line.Kind switch { LineKind.Added => '+', LineKind.Removed => '-', _ => ' ' };
                    sb.AppendLine($"{number,5} {marker} {line.Text}");
                }
            }
            sb.AppendLine();
        }
        return sb.ToString().TrimEnd();
    }

    /// <summary>Total characters of changed code, used to refuse diffs too large to send to a model.</summary>
    public static int Size(ChangeSet changes) =>
        changes.Files.Sum(f => f.Hunks.Sum(h => h.Lines.Sum(l => l.Text.Length + 1)));
}
