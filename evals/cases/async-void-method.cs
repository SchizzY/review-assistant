using System.IO;
using System.Threading.Tasks;

public class ReportService
{
    private readonly string _path;

    public ReportService(string path) => _path = path;

    // Called from a background job after each report is built.
    public async void SaveReport(string content)
    {
        await File.WriteAllTextAsync(_path, content);
    }

    public async Task<string> LoadReportAsync()
    {
        return await File.ReadAllTextAsync(_path);
    }
}
