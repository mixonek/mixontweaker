using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MixonTweaks.Core.Logging;
using MixonTweaks.Core.Platform;

namespace MixonTweaks.Core.Engine;

/// <summary>The stored original state of one applied tweak.</summary>
public sealed class TweakBackup
{
    /// <summary>Version of the JSON layout. Files without the field are format 1 and are read the same way.</summary>
    public const int FormatVersion = 2;

    public required string TweakId { get; init; }

    public required string TweakName { get; init; }

    public required DateTime CreatedUtc { get; init; }

    public required int OsBuild { get; init; }

    public List<ActionSnapshot> Actions { get; init; } = new();

    public ActionSnapshot? Find(string signature) =>
        Actions.FirstOrDefault(a => string.Equals(a.Signature, signature, StringComparison.OrdinalIgnoreCase));

    public JsonObject ToJson() => new()
    {
        ["formatVersion"] = FormatVersion,
        ["tweakId"] = TweakId,
        ["tweakName"] = TweakName,
        ["createdUtc"] = CreatedUtc.ToString("o", CultureInfo.InvariantCulture),
        ["osBuild"] = OsBuild,
        ["actions"] = new JsonArray(Actions.Select(a => (JsonNode?)a.ToJson()).ToArray()),
    };

    public static TweakBackup FromJson(JsonNode node)
    {
        var version = node["formatVersion"]?.GetValue<int>() ?? 1;
        if (version > FormatVersion)
        {
            throw new FormatException($"The backup was written by a newer MixonTweaks (format {version}).");
        }

        return Parse(node);
    }

    private static TweakBackup Parse(JsonNode node) => new()
    {
        TweakId = node["tweakId"]!.GetValue<string>(),
        TweakName = node["tweakName"]?.GetValue<string>() ?? string.Empty,
        CreatedUtc = DateTime.Parse(node["createdUtc"]!.GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
        OsBuild = node["osBuild"]?.GetValue<int>() ?? 0,
        Actions = (node["actions"] as JsonArray ?? new JsonArray()).Where(n => n is not null).Select(n => ActionSnapshot.FromJson(n!)).ToList(),
    };
}

/// <summary>
/// Stores one JSON file per applied tweak in %LOCALAPPDATA%\MixonTweaks\backups. Reverted backups are moved to
/// Backups\Reverted so the history is kept.
/// </summary>
public sealed class BackupStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly object _sync = new();
    private readonly Dictionary<string, TweakBackup> _backups = new(StringComparer.OrdinalIgnoreCase);
    private readonly ILogger _log;

    public BackupStore(string directory, ILogger log)
    {
        Directory = directory;
        _log = log;
        System.IO.Directory.CreateDirectory(directory);
        Original = new OriginalStateStore(directory, log);
        Journal = new BatchJournal(directory, log);
        LoadAll();
    }

    public string Directory { get; }

    /// <summary>The PC's state before MixonTweaks changed anything (original-state.json).</summary>
    public OriginalStateStore Original { get; }

    /// <summary>Transaction journal of the last batch (journal.json).</summary>
    public BatchJournal Journal { get; }

    /// <summary>Reads the backup folder again (after an import).</summary>
    public void Reload()
    {
        lock (_sync)
        {
            _backups.Clear();
        }

        LoadAll();
    }

    public string RevertedDirectory => Path.Combine(Directory, "Reverted");

    public string RegExportDirectory => Path.Combine(Directory, "RegExports");

    public IReadOnlyList<TweakBackup> All
    {
        get
        {
            lock (_sync)
            {
                return _backups.Values.ToList();
            }
        }
    }

    public bool Has(string tweakId)
    {
        lock (_sync)
        {
            return _backups.ContainsKey(tweakId);
        }
    }

    public TweakBackup? Get(string tweakId)
    {
        lock (_sync)
        {
            return _backups.TryGetValue(tweakId, out var backup) ? backup : null;
        }
    }

    /// <summary>Finds the original state for a signature stored by another tweak.</summary>
    public (TweakBackup Owner, ActionSnapshot Snapshot)? FindOriginal(string signature, string excludeTweakId)
    {
        lock (_sync)
        {
            foreach (var backup in _backups.Values.OrderBy(b => b.CreatedUtc))
            {
                if (string.Equals(backup.TweakId, excludeTweakId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var snapshot = backup.Find(signature);
                if (snapshot is not null)
                {
                    return (backup, snapshot);
                }
            }
        }

        return null;
    }

    public void Save(TweakBackup backup)
    {
        var path = FilePath(backup.TweakId);
        var temp = path + ".tmp";
        File.WriteAllText(temp, backup.ToJson().ToJsonString(JsonOptions), new UTF8Encoding(false));
        File.Move(temp, path, true);
        lock (_sync)
        {
            _backups[backup.TweakId] = backup;
        }
    }

    /// <summary>Moves the backup to Backups\Reverted after a successful revert.</summary>
    public void Archive(string tweakId)
    {
        lock (_sync)
        {
            _backups.Remove(tweakId);
        }

        var path = FilePath(tweakId);
        if (!File.Exists(path))
        {
            return;
        }

        System.IO.Directory.CreateDirectory(RevertedDirectory);
        var target = Path.Combine(RevertedDirectory, $"{Sanitize(tweakId)}_{DateTime.Now:yyyy-MM-dd_HH-mm-ss-fff}.json");
        File.Move(path, target, true);
    }

    /// <summary>Removes the backup without archiving (used when an exclusive sibling took over the originals).</summary>
    public void Remove(string tweakId)
    {
        lock (_sync)
        {
            _backups.Remove(tweakId);
        }

        var path = FilePath(tweakId);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    public string RegExportPath(string tweakId) => Path.Combine(RegExportDirectory, $"{Sanitize(tweakId)}.reg");

    public static string Sanitize(string id)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(id.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
    }

    private string FilePath(string tweakId) => Path.Combine(Directory, $"{Sanitize(tweakId)}.json");

    private void LoadAll()
    {
        foreach (var file in System.IO.Directory.GetFiles(Directory, "*.json"))
        {
            var name = Path.GetFileName(file);
            if (name.Equals(OriginalStateStore.FileName, StringComparison.OrdinalIgnoreCase) || name.Equals(BatchJournal.FileName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                var node = JsonNode.Parse(File.ReadAllText(file));
                if (node is null)
                {
                    continue;
                }

                var backup = TweakBackup.FromJson(node);
                lock (_sync)
                {
                    _backups[backup.TweakId] = backup;
                }
            }
            catch (Exception ex) when (ex is JsonException or IOException or InvalidOperationException or FormatException or NullReferenceException or KeyNotFoundException)
            {
                _log.Warn($"Backup file {Path.GetFileName(file)} could not be read and is ignored: {ex.Message}");
                try
                {
                    var corrupt = Path.Combine(Directory, "Corrupt");
                    System.IO.Directory.CreateDirectory(corrupt);
                    File.Move(file, Path.Combine(corrupt, Path.GetFileName(file)), true);
                }
                catch (IOException)
                {
                    // Left in place; it is reported again on the next start.
                }
            }
        }
    }
}

/// <summary>Writes .reg exports of registry keys (values of the key itself) before they are modified.</summary>
public static class RegExporter
{
    public static string Build(IRegistry registry, IEnumerable<(RegHive Hive, string Path)> keys)
    {
        var sb = new StringBuilder();
        sb.Append("Windows Registry Editor Version 5.00\r\n\r\n");
        sb.Append("; Exported by MixonTweaks before changes were made.\r\n\r\n");
        foreach (var (hive, path) in keys.Distinct())
        {
            var header = $"[{RegPath.HiveName(hive)}\\{path}]";
            if (!registry.KeyExists(hive, path))
            {
                sb.Append("; ").Append(header).Append(" did not exist\r\n\r\n");
                continue;
            }

            sb.Append(header).Append("\r\n");
            foreach (var name in registry.GetValueNames(hive, path))
            {
                var value = registry.GetValue(hive, path, name);
                if (value is null)
                {
                    continue;
                }

                sb.Append(name.Length == 0 ? "@" : Quote(name)).Append('=').Append(Format(value)).Append("\r\n");
            }

            sb.Append("\r\n");
        }

        return sb.ToString();
    }

    public static void Export(IRegistry registry, IEnumerable<(RegHive Hive, string Path)> keys, string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, Build(registry, keys), new UnicodeEncoding(false, true));
    }

    public static string Format(RegValue value) => value.Kind switch
    {
        RegKind.DWord => $"dword:{value.Number:x8}",
        RegKind.String => Quote(value.Text ?? string.Empty),
        RegKind.QWord => "hex(b):" + Hex(BitConverter.GetBytes(value.Number)),
        RegKind.ExpandString => "hex(2):" + Hex(Encoding.Unicode.GetBytes((value.Text ?? string.Empty) + "\0")),
        RegKind.MultiString => "hex(7):" + Hex(Encoding.Unicode.GetBytes(string.Concat((value.Lines ?? Array.Empty<string>()).Select(l => l + "\0")) + "\0")),
        _ => "hex:" + Hex(value.Bytes ?? Array.Empty<byte>()),
    };

    private static string Quote(string text) => "\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    private static string Hex(byte[] bytes) => string.Join(",", bytes.Select(b => b.ToString("x2", CultureInfo.InvariantCulture)));
}
