using System.IO;
using SnugWin.Core.Abstractions;

namespace SnugWin.App.Logging;

public sealed class FileLogger : ISnugLogger
{
    private readonly string _logPath;
    private readonly object _lock = new();

    public string LogDirectory { get; }

    public FileLogger()
    {
        LogDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SnugWin",
            "Logs");
        Directory.CreateDirectory(LogDirectory);
        _logPath = Path.Combine(LogDirectory, "snugwin.log");
    }

    public void Info(string message) => Write("INFO", message);
    public void Warn(string message) => Write("WARN", message);
    public void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex is null ? message : $"{message}: {ex}");

    private void Write(string level, string message)
    {
        string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}";
        lock (_lock)
        {
            File.AppendAllText(_logPath, line);
        }
    }
}
