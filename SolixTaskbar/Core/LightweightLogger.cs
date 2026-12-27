using System.IO;
using System.Text;

namespace SolixTaskbar.Core;

public enum LogLevel
{
    Debug = 0,
    Info = 1,
    Warning = 2,
    Error = 3,
    Fatal = 4
}

public interface ILoggerService : IDisposable
{
    void Log(LogLevel level, string category, string message, Exception? exception = null);
    void Debug(string category, string message);
    void Info(string category, string message);
    void Warning(string category, string message);
    void Error(string category, string message, Exception? exception = null);
    void Fatal(string category, string message, Exception? exception = null);
}

/// <summary>
/// Lightweight structured file logger with zero external dependencies and automatic size rotation.
/// Writes are serialized via a lightweight lock; no permanent background thread is created.
/// </summary>
public sealed class LightweightLogger : ILoggerService
{
    private readonly object _lock = new();
    private readonly string _logPath;
    private readonly LogLevel _minimumLevel;
    private bool _disposed;

    public LightweightLogger(string? logPath = null, LogLevel minimumLevel = LogLevel.Info)
    {
        _logPath = logPath ?? AppConstants.LogFilePath;
        _minimumLevel = minimumLevel;
    }

    public void Debug(string category, string message) => Log(LogLevel.Debug, category, message);
    public void Info(string category, string message) => Log(LogLevel.Info, category, message);
    public void Warning(string category, string message) => Log(LogLevel.Warning, category, message);
    public void Error(string category, string message, Exception? exception = null) => Log(LogLevel.Error, category, message, exception);
    public void Fatal(string category, string message, Exception? exception = null) => Log(LogLevel.Fatal, category, message, exception);

    public void Log(LogLevel level, string category, string message, Exception? exception = null)
    {
        if (_disposed || level < _minimumLevel)
        {
            return;
        }

        var sb = new StringBuilder(160);
        sb.Append(DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz"))
          .Append(" | ")
          .Append(level.ToString().ToUpperInvariant().PadRight(7))
          .Append(" | ")
          .Append(category)
          .Append(" | ")
          .Append(message);

        if (exception is not null)
        {
            sb.Append(" | Ex: ")
              .Append(exception.GetType().Name)
              .Append(": ")
              .Append(exception.Message);
        }

        sb.AppendLine();

        lock (_lock)
        {
            try
            {
                var directory = Path.GetDirectoryName(_logPath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                RotateIfNeeded();
                File.AppendAllText(_logPath, sb.ToString(), Encoding.UTF8);
            }
            catch
            {
                // Logging must never crash the taskbar shell.
            }
        }
    }

    private void RotateIfNeeded()
    {
        var info = new FileInfo(_logPath);
        if (!info.Exists || info.Length < AppConstants.MaxLogFileBytes)
        {
            return;
        }

        var rotatedPath = _logPath + ".old";
        File.Move(_logPath, rotatedPath, overwrite: true);
    }

    public void Dispose()
    {
        _disposed = true;
    }
}

