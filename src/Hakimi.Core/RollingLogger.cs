using System.Text;

namespace Hakimi.Core;

public sealed class RollingLogger
{
    private readonly object _lock = new();
    private readonly string _logFilePath;
    private readonly long _maxBytes;
    private readonly int _maxBackups;

    public string LogDirectory { get; }
    public string LogFilePath => _logFilePath;

    public RollingLogger(string dataDir, string fileName = "pet.log", long maxBytes = 2 * 1024 * 1024, int maxBackups = 3)
    {
        LogDirectory = Path.Combine(dataDir, "logs");
        Directory.CreateDirectory(LogDirectory);
        _logFilePath = Path.Combine(LogDirectory, fileName);
        _maxBytes = maxBytes;
        _maxBackups = maxBackups;
    }

    public void Info(string category, string message) => Write("INFO", category, message);
    public void Warn(string category, string message) => Write("WARN", category, message);
    public void Error(string category, string message, Exception? ex = null)
        => Write("ERROR", category, ex == null ? message : $"{message} | {ex.GetType().Name}: {ex.Message}");

    private void Write(string level, string category, string message)
    {
        string line = $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff}] [{level}] [pid={Environment.ProcessId}] [{category}] {message}{Environment.NewLine}";
        lock (_lock)
        {
            try
            {
                RotateIfNeeded();
                File.AppendAllText(_logFilePath, line, Encoding.UTF8);
            }
            catch
            {
                // Logging must never crash the desktop pet.
            }
        }
    }

    private void RotateIfNeeded()
    {
        var fi = new FileInfo(_logFilePath);
        if (!fi.Exists || fi.Length < _maxBytes) return;

        for (int i = _maxBackups; i >= 1; i--)
        {
            string src = i == 1 ? _logFilePath : $"{_logFilePath}.{i - 1}";
            string dst = $"{_logFilePath}.{i}";
            if (File.Exists(dst)) File.Delete(dst);
            if (File.Exists(src)) File.Move(src, dst);
        }
    }
}
