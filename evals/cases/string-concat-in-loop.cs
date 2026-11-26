using System.Collections.Generic;

public static class CsvExporter
{
    public static string Export(IEnumerable<string[]> rows)
    {
        string csv = "";
        foreach (var row in rows)
        {
            csv += string.Join(",", row) + "\n";
        }
        return csv;
    }
}
