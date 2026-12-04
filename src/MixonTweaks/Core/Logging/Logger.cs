using System.Text;

namespace MixonTweaks.Core.Logging;

/// <summary>Severity of a log entry.</summary>
public enum LogLevel
{
    Info,
    Warn,
    Error,
}

/// <summary>A single log line.</summary>
public sealed record LogEntry(DateTime Timestamp, LogLevel Level, string Message)
{
    /// <summary>Same as <see cref="Format"/>; used by data binding.</summary>
    public string Text => Format();

    /// <summary>Text used in the log file and in the live log panel.</summary>
    public string Format()
    {
        var level = Level switch
        {
            LogLevel.Warn => "WARN ",
            LogLevel.Error => "ERROR",
            _ => "INFO ",
        };
        return $"{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{level}] {Message}";
    }
}

/// <summary>Logging abstraction used by every part of the program.</summary>
public interface ILogger
{
    /// <summary>Raised for every entry that was written (on the writing thread).</summary>
    event Action<LogEntry>? EntryWritten;

    void Info(string message);

    void Warn(string message);

    void Error(string message, Exception? exception = null);
}

/// <summary>
/// Writes one log file per session (mixontweaks_YYYY-MM-DD_HH-mm-ss.log), keeps the newest
/// files and notifies listeners (the live log panel) about every entry.
/// </summary>
public sealed class FileLogger : ILogger, IDisposable
{
    private readonly object _sync = new();
    private readonly StreamWriter? _writer;

    public FileLogger(string? logDirectory, int keepFiles = 30, DateTime? sessionStart = null)
    {
        if (string.IsNullOrWhiteSpace(logDirectory))
        {
            return;
        }

        var start = sessionStart ?? DateTime.Now;
        Directory.CreateDirectory(logDirectory);
        FilePath = Path.Combine(logDirectory, $"mixontweaks_{start:yyyy-MM-dd_HH-mm-ss}.log");
        var stream = new FileStream(FilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
        _writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
        PruneOldLogs(logDirectory, keepFiles);
    }

    public event Action<LogEntry>? EntryWritten;

    /// <summary>Full path of the current session log file (null when file logging is off).</summary>
    public string? FilePath { get; }

    public void Info(string message) => Write(LogLevel.Info, message);

    public void Warn(string message) => Write(LogLevel.Warn, message);

    public void Error(string message, Exception? exception = null)
    {
        Write(LogLevel.Error, exception is null ? message : $"{message}{Environment.NewLine}{exception}");
    }

    public void Dispose()
    {
        lock (_sync)
        {
            _writer?.Dispose();
        }
    }

    /// <summary>Deletes the oldest session logs so that at most <paramref name="keepFiles"/> remain.</summary>
    public static int PruneOldLogs(string logDirectory, int keepFiles)
    {
        if (!Directory.Exists(logDirectory))
        {
            return 0;
        }

        var files = new DirectoryInfo(logDirectory)
            .GetFiles("mixontweaks_*.log")
            .OrderByDescending(f => f.Name, StringComparer.Ordinal)
            .Skip(Math.Max(1, keepFiles))
            .ToList();
        var deleted = 0;
        foreach (var file in files)
        {
            try
            {
                file.Delete();
                deleted++;
            }
            catch (IOException)
            {
                // A log that is still open by another process is kept; it is pruned next time.
            }
            catch (UnauthorizedAccessException)
            {
                // Same as above.
            }
        }

        return deleted;
    }

    private void Write(LogLevel level, string message)
    {
        var entry = new LogEntry(DateTime.Now, level, message);
        lock (_sync)
        {
            try
            {
                _writer?.WriteLine(entry.Format());
            }
            catch (IOException)
            {
                // The disk may be full or the file locked; the entry still reaches the UI.
            }
            catch (ObjectDisposedException)
            {
                // Logging after shutdown is ignored.
            }
        }

        EntryWritten?.Invoke(entry);
    }
}

/// <summary>Logger that keeps entries in memory. Used by tests.</summary>
public sealed class MemoryLogger : ILogger
{
    private readonly List<LogEntry> _entries = new();

    public event Action<LogEntry>? EntryWritten;

    public IReadOnlyList<LogEntry> Entries
    {
        get
        {
            lock (_entries)
            {
                return _entries.ToList();
            }
        }
    }

    public void Info(string message) => Add(LogLevel.Info, message);

    public void Warn(string message) => Add(LogLevel.Warn, message);

    public void Error(string message, Exception? exception = null) =>
        Add(LogLevel.Error, exception is null ? message : $"{message} {exception.Message}");

    private void Add(LogLevel level, string message)
    {
        var entry = new LogEntry(DateTime.Now, level, message);
        lock (_entries)
        {
            _entries.Add(entry);
        }

        EntryWritten?.Invoke(entry);
    }
}
