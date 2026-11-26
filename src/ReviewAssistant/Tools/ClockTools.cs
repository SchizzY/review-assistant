using System.ComponentModel;

namespace ReviewAssistant.Tools;

/// <summary>General-purpose tools, available to workflows that take IEnumerable&lt;AITool&gt; (e.g. smoke).</summary>
public static class ClockTools
{
    [Description("Returns the current UTC date and time in ISO 8601 format.")]
    public static string GetUtcNow() => DateTimeOffset.UtcNow.ToString("O");
}
