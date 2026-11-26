using System.IO;

public class LogStore
{
    private readonly string _root;

    public LogStore(string root) => _root = root;

    public string GetLogPath(string fileName)
    {
        return Path.Combine(_root, "\\logs\\", fileName);
    }
}
