using System.Text.Json;

namespace MixonTweaks.Core;

/// <summary>
/// The program's data folder, %LOCALAPPDATA%\MixonTweaks, and its sub folders. Everything the program
/// writes goes here, so backups survive when the exe is moved, renamed or started from a zip file.
/// </summary>
public sealed class DataFolders
{
    /// <summary>Name of the folder under %LOCALAPPDATA%.</summary>
    public const string AppFolderName = "MixonTweaks";

    /// <summary>Name of the folder that older builds created next to the exe.</summary>
    public const string LegacyFolderName = "MixonTweaksFiles";

    private const string MigrationFile = "migrated-folders.json";

    private DataFolders(string root, IReadOnlyList<string> migratedFrom)
    {
        Root = root;
        Logs = Path.Combine(root, "logs");
        Backups = Path.Combine(root, "backups");
        Config = Path.Combine(root, "config");
        Exports = Path.Combine(root, "exports");
        MigratedFrom = migratedFrom;
    }

    public string Root { get; }

    public string Logs { get; }

    public string Backups { get; }

    public string Config { get; }

    public string Exports { get; }

    /// <summary>Old data folders whose backups and settings were copied in during this start.</summary>
    public IReadOnlyList<string> MigratedFrom { get; }

    /// <summary>
    /// Creates %LOCALAPPDATA%\MixonTweaks with its sub folders and copies backups and settings from the
    /// folders older builds used (MixonTweaksFiles next to the exe, or under LocalAppData). Each old
    /// folder is copied once; files that already exist in the new folder are never overwritten.
    /// </summary>
    public static DataFolders Initialize(string localAppData, IEnumerable<string> legacyRoots)
    {
        if (string.IsNullOrWhiteSpace(localAppData))
        {
            throw new IOException("MixonTweaks could not find the LocalAppData folder of the current user.");
        }

        var root = Path.Combine(localAppData, AppFolderName);
        try
        {
            foreach (var sub in new[] { "logs", "backups", "config", "exports" })
            {
                Directory.CreateDirectory(Path.Combine(root, sub));
            }

            var probe = Path.Combine(root, $".write-test-{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            throw new IOException($"MixonTweaks could not create its data folder {root}: {ex.Message}", ex);
        }

        var migrated = Migrate(root, legacyRoots);
        return new DataFolders(root, migrated);
    }

    /// <summary>The folders older builds used, in the order they are checked.</summary>
    public static IReadOnlyList<string> LegacyRoots(string exeDirectory, string localAppData) => new[]
    {
        Path.Combine(exeDirectory, LegacyFolderName),
        Path.Combine(localAppData, AppFolderName, LegacyFolderName),
    };

    private static List<string> Migrate(string root, IEnumerable<string> legacyRoots)
    {
        var markerPath = Path.Combine(root, "config", MigrationFile);
        var done = ReadMarker(markerPath);
        var migrated = new List<string>();
        foreach (var legacy in legacyRoots)
        {
            var full = Path.GetFullPath(legacy);
            if (done.Contains(full) || !Directory.Exists(full))
            {
                continue;
            }

            CopyMissing(Path.Combine(full, "Backups"), Path.Combine(root, "backups"));
            CopyMissing(Path.Combine(full, "Config"), Path.Combine(root, "config"));
            done.Add(full);
            migrated.Add(full);
        }

        if (migrated.Count > 0)
        {
            File.WriteAllText(markerPath, JsonSerializer.Serialize(done.Order(StringComparer.OrdinalIgnoreCase).ToList()));
        }

        return migrated;
    }

    private static HashSet<string> ReadMarker(string markerPath)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(markerPath))
        {
            return set;
        }

        try
        {
            foreach (var item in JsonSerializer.Deserialize<List<string>>(File.ReadAllText(markerPath)) ?? new List<string>())
            {
                set.Add(item);
            }
        }
        catch (JsonException)
        {
            // A damaged marker only means old folders are checked again; existing files are never overwritten.
        }

        return set;
    }

    private static void CopyMissing(string source, string target)
    {
        if (!Directory.Exists(source))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var destination = Path.Combine(target, Path.GetRelativePath(source, file));
            if (File.Exists(destination))
            {
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination);
        }
    }
}
