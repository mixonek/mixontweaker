using MixonTweaks.Core.Logging;
using MixonTweaks.Core.Platform;

namespace MixonTweaks.Core.Services;

/// <summary>One group of files that can be cleaned.</summary>
public sealed class CleanupTarget
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public required string Description { get; init; }

    /// <summary>Folders whose contents are deleted (the folder itself stays). Wildcards (*) are allowed in path segments.</summary>
    public IReadOnlyList<string> Folders { get; init; } = Array.Empty<string>();

    /// <summary>Single files or file patterns (folder\*.ext) that are deleted.</summary>
    public IReadOnlyList<string> Files { get; init; } = Array.Empty<string>();

    /// <summary>Only delete files older than this (null = all).</summary>
    public TimeSpan? OlderThan { get; init; }

    /// <summary>Selected by default.</summary>
    public bool Recommended { get; init; }

    /// <summary>Special targets handled by code (recycle bin, component store).</summary>
    public CleanupKind Kind { get; init; } = CleanupKind.Files;
}

public enum CleanupKind
{
    Files,
    RecycleBin,
    ComponentStore,
}

public sealed record CleanupResult(string TargetId, string Name, long BytesFreed, int FilesDeleted, int FilesSkipped, string? Error);

/// <summary>Empties the recycle bin (Windows shell).</summary>
public interface IRecycleBin
{
    long QuerySize();

    void Empty();
}

/// <summary>Measures and deletes temporary files. Reported sizes are what was actually deleted.</summary>
public sealed class CleanupService
{
    private readonly ICommandRunner _commands;
    private readonly IRecycleBin _recycleBin;
    private readonly ILogger _log;
    private readonly Func<string, long> _freeSpace;

    public CleanupService(ICommandRunner commands, IRecycleBin recycleBin, ILogger log, Func<string, long>? freeSpace = null)
    {
        _commands = commands;
        _recycleBin = recycleBin;
        _log = log;
        _freeSpace = freeSpace ?? (root => new DriveInfo(root).AvailableFreeSpace);
    }

    public static IReadOnlyList<CleanupTarget> DefaultTargets()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var temp = Path.GetTempPath();
        return new[]
        {
            new CleanupTarget { Id = "user-temp", Name = "Your temporary files", Description = $"Contents of {temp}. Files in use are skipped.", Folders = new[] { temp }, Recommended = true },
            new CleanupTarget { Id = "windows-temp", Name = "Windows temporary files", Description = $"Contents of {Path.Combine(windows, "Temp")}. Files in use are skipped.", Folders = new[] { Path.Combine(windows, "Temp") }, Recommended = true },
            new CleanupTarget { Id = "wu-download", Name = "Windows Update download cache", Description = "Already installed update packages in SoftwareDistribution\\Download. Pending updates are downloaded again if needed.", Folders = new[] { Path.Combine(windows, "SoftwareDistribution", "Download") }, OlderThan = TimeSpan.FromDays(1), Recommended = true },
            new CleanupTarget { Id = "do-cache", Name = "Delivery Optimization cache", Description = "Update pieces kept to share with other PCs.", Folders = new[] { Path.Combine(windows, "ServiceProfiles", "NetworkService", "AppData", "Local", "Microsoft", "Windows", "DeliveryOptimization", "Cache") }, Recommended = true },
            new CleanupTarget { Id = "wer", Name = "Error reports", Description = "Queued and archived Windows Error Reporting files.", Folders = new[] { Path.Combine(programData, "Microsoft", "Windows", "WER", "ReportArchive"), Path.Combine(programData, "Microsoft", "Windows", "WER", "ReportQueue"), Path.Combine(local, "Microsoft", "Windows", "WER") }, Recommended = true },
            new CleanupTarget { Id = "dumps", Name = "Crash dumps", Description = "Memory dumps from app and system crashes (needed only for crash analysis).", Folders = new[] { Path.Combine(local, "CrashDumps"), Path.Combine(windows, "Minidump") }, Files = new[] { Path.Combine(windows, "MEMORY.DMP") } },
            new CleanupTarget { Id = "thumbnails", Name = "Thumbnail cache", Description = "Explorer thumbnail databases. They are rebuilt when folders are opened. Files in use by Explorer are skipped.", Files = new[] { Path.Combine(local, "Microsoft", "Windows", "Explorer", "thumbcache_*.db") } },
            new CleanupTarget { Id = "shader-cache", Name = "DirectX / GPU shader caches", Description = "DirectX, NVIDIA and AMD shader caches. Games rebuild them, so the first start of a game can stutter briefly.", Folders = new[] { Path.Combine(local, "D3DSCache"), Path.Combine(local, "NVIDIA", "DXCache"), Path.Combine(local, "NVIDIA", "GLCache"), Path.Combine(local, "AMD", "DxCache"), Path.Combine(local, "AMD", "DxcCache") } },
            new CleanupTarget { Id = "edge-cache", Name = "Microsoft Edge cache", Description = "Edge web cache of all profiles. Close Edge first; files in use are skipped. History and passwords are not touched.", Folders = new[] { Path.Combine(local, "Microsoft", "Edge", "User Data", "*", "Cache", "Cache_Data"), Path.Combine(local, "Microsoft", "Edge", "User Data", "*", "Code Cache"), Path.Combine(local, "Microsoft", "Edge", "User Data", "*", "GPUCache") } },
            new CleanupTarget { Id = "chrome-cache", Name = "Google Chrome cache", Description = "Chrome web cache of all profiles. Close Chrome first; files in use are skipped. History and passwords are not touched.", Folders = new[] { Path.Combine(local, "Google", "Chrome", "User Data", "*", "Cache", "Cache_Data"), Path.Combine(local, "Google", "Chrome", "User Data", "*", "Code Cache"), Path.Combine(local, "Google", "Chrome", "User Data", "*", "GPUCache") } },
            new CleanupTarget { Id = "firefox-cache", Name = "Mozilla Firefox cache", Description = "Firefox web cache of all profiles. Close Firefox first.", Folders = new[] { Path.Combine(local, "Mozilla", "Firefox", "Profiles", "*", "cache2") } },
            new CleanupTarget { Id = "logs", Name = "Old Windows setup and CBS logs", Description = "Log files older than 14 days in Windows\\Logs and Panther.", Folders = new[] { Path.Combine(windows, "Logs", "CBS"), Path.Combine(windows, "Logs", "DISM"), Path.Combine(windows, "Panther") }, OlderThan = TimeSpan.FromDays(14) },
            new CleanupTarget { Id = "recycle-bin", Name = "Recycle Bin", Description = "Permanently deletes everything in the Recycle Bin on all drives.", Kind = CleanupKind.RecycleBin },
            new CleanupTarget { Id = "component-store", Name = "Component store cleanup (WinSxS)", Description = "Runs DISM /StartComponentCleanup to remove superseded Windows components. Takes several minutes; installed updates can no longer be uninstalled afterwards. Measured as free space gained on the system drive.", Kind = CleanupKind.ComponentStore },
        };
    }

    /// <summary>Size in bytes of what a target would delete now.</summary>
    public long Measure(CleanupTarget target, CancellationToken token)
    {
        return target.Kind switch
        {
            CleanupKind.RecycleBin => SafeRecycleSize(),
            CleanupKind.ComponentStore => 0,
            _ => EnumerateFiles(target, token).Sum(f => SafeLength(f)),
        };
    }

    public async Task<CleanupResult> CleanAsync(CleanupTarget target, Action<string>? output, CancellationToken token)
    {
        _log.Info($"CLEAN {target.Id} – {target.Name}");
        try
        {
            switch (target.Kind)
            {
                case CleanupKind.RecycleBin:
                {
                    var before = SafeRecycleSize();
                    _recycleBin.Empty();
                    var after = SafeRecycleSize();
                    var freed = Math.Max(0, before - after);
                    _log.Info($"  Recycle Bin: {Format(freed)} freed.");
                    return new CleanupResult(target.Id, target.Name, freed, 0, 0, null);
                }

                case CleanupKind.ComponentStore:
                {
                    var root = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
                    var before = _freeSpace(root);
                    var spec = CommandSpec.System32("Dism.exe", "/Online", "/Cleanup-Image", "/StartComponentCleanup") with { OnOutput = output, Timeout = TimeSpan.FromHours(1) };
                    var result = await _commands.RunAsync(spec, token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    var freed = Math.Max(0, _freeSpace(root) - before);
                    var error = result.ExitCode == 0 ? null : $"DISM exit code {result.ExitCode}";
                    _log.Info($"  Component store: {Format(freed)} freed (exit {result.ExitCode}).");
                    return new CleanupResult(target.Id, target.Name, freed, 0, 0, error);
                }

                default:
                    return DeleteFiles(target, output, token);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            _log.Error($"  Cleanup of {target.Name} failed", ex);
            return new CleanupResult(target.Id, target.Name, 0, 0, 0, ex.Message);
        }
    }

    private CleanupResult DeleteFiles(CleanupTarget target, Action<string>? output, CancellationToken token)
    {
        long freed = 0;
        var deleted = 0;
        var skipped = 0;
        foreach (var file in EnumerateFiles(target, token).ToList())
        {
            token.ThrowIfCancellationRequested();
            var size = SafeLength(file);
            try
            {
                var attributes = File.GetAttributes(file);
                if (attributes.HasFlag(FileAttributes.ReadOnly))
                {
                    File.SetAttributes(file, attributes & ~FileAttributes.ReadOnly);
                }

                File.Delete(file);
                freed += size;
                deleted++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                skipped++;
            }
        }

        foreach (var folder in ExpandFolders(target.Folders))
        {
            RemoveEmptySubfolders(folder);
        }

        var message = $"  {target.Name}: {Format(freed)} freed, {deleted} file(s) deleted, {skipped} in use or protected (skipped).";
        _log.Info(message);
        output?.Invoke(message.Trim());
        return new CleanupResult(target.Id, target.Name, freed, deleted, skipped, null);
    }

    private IEnumerable<string> EnumerateFiles(CleanupTarget target, CancellationToken token)
    {
        var cutoff = target.OlderThan is null ? (DateTime?)null : DateTime.UtcNow - target.OlderThan.Value;
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (var folder in ExpandFolders(target.Folders))
        {
            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(folder, "*", options).ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _log.Warn($"  {folder} could not be listed: {ex.Message}");
                continue;
            }

            foreach (var file in files)
            {
                token.ThrowIfCancellationRequested();
                if (cutoff is null || SafeWriteTime(file) < cutoff)
                {
                    yield return file;
                }
            }
        }

        foreach (var pattern in target.Files)
        {
            var dir = Path.GetDirectoryName(pattern);
            var name = Path.GetFileName(pattern);
            if (dir is null || !Directory.Exists(dir))
            {
                continue;
            }

            IEnumerable<string> matches;
            try
            {
                matches = Directory.EnumerateFiles(dir, name, SearchOption.TopDirectoryOnly).ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var file in matches)
            {
                yield return file;
            }
        }
    }

    /// <summary>Expands "*" path segments (e.g. browser profile folders) into existing folders.</summary>
    public static IEnumerable<string> ExpandFolders(IEnumerable<string> patterns)
    {
        foreach (var pattern in patterns)
        {
            var parts = pattern.Split(Path.DirectorySeparatorChar, StringSplitOptions.None);
            IEnumerable<string> current = new[] { parts[0] + Path.DirectorySeparatorChar };
            if (parts[0].Length == 0)
            {
                current = new[] { Path.DirectorySeparatorChar.ToString() };
            }

            foreach (var part in parts.Skip(1).Where(p => p.Length > 0))
            {
                current = current.SelectMany(dir => Expand(dir, part)).ToList();
            }

            foreach (var dir in current.Where(Directory.Exists))
            {
                yield return dir;
            }
        }
    }

    private static IEnumerable<string> Expand(string dir, string part)
    {
        if (!part.Contains('*'))
        {
            return new[] { Path.Combine(dir, part) };
        }

        try
        {
            return Directory.Exists(dir) ? Directory.EnumerateDirectories(dir, part).ToList() : Array.Empty<string>();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Array.Empty<string>();
        }
    }

    private static void RemoveEmptySubfolders(string folder)
    {
        try
        {
            foreach (var sub in Directory.EnumerateDirectories(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint })
                         .OrderByDescending(d => d.Length)
                         .ToList())
            {
                try
                {
                    if (!Directory.EnumerateFileSystemEntries(sub).Any())
                    {
                        Directory.Delete(sub);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Folder in use; it stays.
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The folder could not be listed; nothing to remove.
        }
    }

    private long SafeRecycleSize()
    {
        try
        {
            return _recycleBin.QuerySize();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            _log.Warn($"Recycle Bin size could not be read: {ex.Message}");
            return 0;
        }
    }

    private static long SafeLength(string file)
    {
        try
        {
            return new FileInfo(file).Length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private static DateTime SafeWriteTime(string file)
    {
        try
        {
            return File.GetLastWriteTimeUtc(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return DateTime.MaxValue;
        }
    }

    public static string Format(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.00} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0.0} MB",
        >= 1L << 10 => $"{bytes / 1024.0:0} KB",
        _ => $"{bytes} bytes",
    };
}
