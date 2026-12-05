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
/// Writes one log file per session (mixontweaks_YYYY-MM-DD_HH-mm-ss.log), starts a new file when one
/// grows past <see cref="MaxFileBytes"/>, keeps the newest files and notifies listeners (the live log
/// panel) about every entry. User names and profile paths are masked before anything is written.
/// </summary>
public sealed class FileLogger : ILogger, IDisposable
{
    /// <summary>Size at which the current log file is closed and a new one is started.</summary>
    public const long MaxFileBytes = 5L * 1024 * 1024;

    private readonly object _sync = new();
    private readonly string? _directory;
    private readonly string _baseName = string.Empty;
    private readonly int _keepFiles;
    private StreamWriter? _writer;
    private int _part = 1;

    public FileLogger(string? logDirectory, int keepFiles = 30, DateTime? sessionStart = null)
    {
        _keepFiles = keepFiles;
        if (string.IsNullOrWhiteSpace(logDirectory))
        {
            return;
        }

        var start = sessionStart ?? DateTime.Now;
        _directory = logDirectory;
        _baseName = $"mixontweaks_{start:yyyy-MM-dd_HH-mm-ss}";
        Directory.CreateDirectory(logDirectory);
        Open();
    }

    public event Action<LogEntry>? EntryWritten;

    /// <summary>Full path of the current log file (null when file logging is off).</summary>
    public string? FilePath { get; private set; }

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
            _writer = null;
        }
    }

    /// <summary>Deletes the oldest logs so that at most <paramref name="keepFiles"/> remain.</summary>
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

    private void Open()
    {
        if (_directory is null)
        {
            return;
        }

        var name = _part == 1 ? $"{_baseName}.log" : $"{_baseName}_{_part:D2}.log";
        FilePath = Path.Combine(_directory, name);
        var stream = new FileStream(FilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
        _writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
        PruneOldLogs(_directory, _keepFiles);
    }

    private void Write(LogLevel level, string message)
    {
        var entry = new LogEntry(DateTime.Now, level, LogSanitizer.Sanitize(message));
        lock (_sync)
        {
            try
            {
                if (_writer is not null && _writer.BaseStream.Length > MaxFileBytes)
                {
                    _writer.Dispose();
                    _part++;
                    Open();
                }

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

/// <summary>Removes personal data (user name, profile path) from log text.</summary>
public static partial class LogSanitizer
{
    private static readonly string Profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private static readonly string UserName = Environment.UserName;

    /// <summary>Masks the current user's profile path and name.</summary>
    public static string Sanitize(string text) => Sanitize(text, Profile, UserName);

    /// <summary>
    /// Replaces <paramref name="profile"/> with %USERPROFILE%, the user folder in any X:\Users\name path
    /// with &lt;user&gt;, and DOMAIN\name or name@ forms of <paramref name="userName"/>.
    /// </summary>
    public static string Sanitize(string text, string? profile, string? userName)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        if (!string.IsNullOrEmpty(profile) && profile.Length > 3)
        {
            text = text.Replace(profile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        }

        text = UsersPathRegex().Replace(text, m => IsSharedProfile(m.Groups[2].Value) ? m.Value : $"{m.Groups[1].Value}<user>");
        if (!string.IsNullOrEmpty(userName) && userName.Length > 1)
        {
            var escaped = System.Text.RegularExpressions.Regex.Escape(userName);
            text = System.Text.RegularExpressions.Regex.Replace(text, $@"(?<=\\){escaped}\b", "<user>", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }

        return text;
    }

    private static bool IsSharedProfile(string name) =>
        name.Equals("Public", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Default", StringComparison.OrdinalIgnoreCase)
        || name.Equals("All Users", StringComparison.OrdinalIgnoreCase)
        || name.Equals("<user>", StringComparison.Ordinal);

    [System.Text.RegularExpressions.GeneratedRegex(@"(?i)([a-z]:\\(?:Users|Documents and Settings)\\)([^\\/:*?""<>|\r\n]+?)(?=\\|$|[\s""'])")]
    private static partial System.Text.RegularExpressions.Regex UsersPathRegex();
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
