using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MixonTweaks.Core.Logging;

namespace MixonTweaks.Core.Engine;

/// <summary>One setting as it was before MixonTweaks changed anything.</summary>
public sealed record OriginalEntry(ActionSnapshot Snapshot, DateTime CapturedUtc, string Source);

/// <summary>
/// The system's original state: backups\original-state.json. Every setting MixonTweaks can change is
/// recorded the first time the program runs (or, at the latest, right before MixonTweaks changes it).
/// An entry is never replaced once written, so the file always describes the PC before MixonTweaks.
/// </summary>
public sealed class OriginalStateStore
{
    public const string FileName = "original-state.json";
    public const int FormatVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly object _sync = new();
    private readonly Dictionary<string, OriginalEntry> _entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _touched = new(StringComparer.OrdinalIgnoreCase);
    private readonly ILogger _log;
    private bool _dirty;

    public OriginalStateStore(string directory, ILogger log)
    {
        _log = log;
        FilePath = Path.Combine(directory, FileName);
        Load();
    }

    public string FilePath { get; }

    /// <summary>When the first entry was recorded (null when the file does not exist yet).</summary>
    public DateTime? CreatedUtc { get; private set; }

    /// <summary>Windows build at the time of the first capture.</summary>
    public int OsBuild { get; private set; }

    /// <summary>True once the full first-run capture finished.</summary>
    public bool IsComplete { get; private set; }

    public int Count
    {
        get
        {
            lock (_sync)
            {
                return _entries.Count;
            }
        }
    }

    /// <summary>Settings MixonTweaks has changed at least once.</summary>
    public IReadOnlyList<string> Touched
    {
        get
        {
            lock (_sync)
            {
                return _touched.ToList();
            }
        }
    }

    public bool Has(string signature)
    {
        lock (_sync)
        {
            return _entries.ContainsKey(signature);
        }
    }

    public ActionSnapshot? Find(string signature)
    {
        lock (_sync)
        {
            return _entries.TryGetValue(signature, out var entry) ? entry.Snapshot : null;
        }
    }

    public OriginalEntry? Entry(string signature)
    {
        lock (_sync)
        {
            return _entries.TryGetValue(signature, out var entry) ? entry : null;
        }
    }

    /// <summary>Records a setting unless it is already recorded. Returns true when it was added.</summary>
    public bool TryAdd(ActionSnapshot snapshot, string source, int osBuild)
    {
        lock (_sync)
        {
            if (_entries.ContainsKey(snapshot.Signature))
            {
                return false;
            }

            CreatedUtc ??= DateTime.UtcNow;
            if (OsBuild == 0)
            {
                OsBuild = osBuild;
            }

            _entries[snapshot.Signature] = new OriginalEntry(snapshot, DateTime.UtcNow, source);
            _dirty = true;
            return true;
        }
    }

    public void MarkTouched(string signature)
    {
        lock (_sync)
        {
            _dirty |= _touched.Add(signature);
        }
    }

    public void MarkComplete()
    {
        lock (_sync)
        {
            if (!IsComplete)
            {
                IsComplete = true;
                _dirty = true;
            }
        }
    }

    /// <summary>Writes the file atomically when something was added. Existing entries are written unchanged.</summary>
    public void Save()
    {
        string json;
        lock (_sync)
        {
            if (!_dirty)
            {
                return;
            }

            json = ToJson().ToJsonString(JsonOptions);
            _dirty = false;
        }

        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, json, new UTF8Encoding(false));
        File.Move(temp, FilePath, true);
    }

    /// <summary>Adds the entries of another original-state file (an imported backup) that are missing here.</summary>
    public int MergeFrom(JsonNode node)
    {
        var other = Parse(node);
        var added = 0;
        lock (_sync)
        {
            foreach (var (signature, entry) in other.Entries)
            {
                if (_entries.TryAdd(signature, entry))
                {
                    added++;
                }
            }

            foreach (var signature in other.Touched)
            {
                _touched.Add(signature);
            }

            if (other.CreatedUtc is { } created && (CreatedUtc is null || created < CreatedUtc))
            {
                CreatedUtc = created;
                OsBuild = other.OsBuild;
            }

            _dirty = true;
        }

        return added;
    }

    public JsonObject ToJson()
    {
        lock (_sync)
        {
            var entries = new JsonArray();
            foreach (var (_, entry) in _entries.OrderBy(e => e.Key, StringComparer.Ordinal))
            {
                var json = entry.Snapshot.ToJson();
                json["capturedUtc"] = entry.CapturedUtc.ToString("o", CultureInfo.InvariantCulture);
                json["source"] = entry.Source;
                entries.Add(json);
            }

            return new JsonObject
            {
                ["formatVersion"] = FormatVersion,
                ["createdUtc"] = (CreatedUtc ?? DateTime.UtcNow).ToString("o", CultureInfo.InvariantCulture),
                ["osBuild"] = OsBuild,
                ["complete"] = IsComplete,
                ["touched"] = new JsonArray(_touched.Order(StringComparer.Ordinal).Select(t => (JsonNode?)JsonValue.Create(t)).ToArray()),
                ["entries"] = entries,
            };
        }
    }

    private void Load()
    {
        if (!File.Exists(FilePath))
        {
            return;
        }

        try
        {
            var node = JsonNode.Parse(File.ReadAllText(FilePath)) ?? throw new JsonException("The file is empty.");
            var parsed = Parse(node);
            foreach (var (signature, entry) in parsed.Entries)
            {
                _entries[signature] = entry;
            }

            _touched.UnionWith(parsed.Touched);
            CreatedUtc = parsed.CreatedUtc;
            OsBuild = parsed.OsBuild;
            IsComplete = parsed.Complete;
        }
        catch (Exception ex) when (ex is JsonException or IOException or InvalidOperationException or FormatException or KeyNotFoundException)
        {
            // Never overwrite a damaged original state: keep a copy and start a new one beside it.
            var copy = FilePath + $".damaged-{DateTime.Now:yyyyMMdd-HHmmss}";
            _log.Error($"{FileName} could not be read ({ex.Message}). It was kept as {Path.GetFileName(copy)} and a new original state is recorded.");
            try
            {
                File.Copy(FilePath, copy, true);
            }
            catch (IOException copyError)
            {
                _log.Warn($"The damaged file could not be copied: {copyError.Message}");
            }
        }
    }

    private static ParsedOriginal Parse(JsonNode node)
    {
        var version = node["formatVersion"]?.GetValue<int>() ?? 1;
        if (version > FormatVersion)
        {
            throw new FormatException($"{FileName} was written by a newer MixonTweaks (format {version}).");
        }

        var entries = new Dictionary<string, OriginalEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in (node["entries"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
        {
            var snapshot = ActionSnapshot.FromJson(item);
            var captured = item["capturedUtc"]?.GetValue<string>() is { } text
                ? DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
                : DateTime.UtcNow;
            entries.TryAdd(snapshot.Signature, new OriginalEntry(snapshot, captured, item["source"]?.GetValue<string>() ?? "unknown"));
        }

        var touched = (node["touched"] as JsonArray ?? new JsonArray()).Select(n => n?.GetValue<string>()).OfType<string>().ToList();
        DateTime? created = node["createdUtc"]?.GetValue<string>() is { } c
            ? DateTime.Parse(c, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
            : null;
        return new ParsedOriginal(entries, touched, created, node["osBuild"]?.GetValue<int>() ?? 0, node["complete"]?.GetValue<bool>() ?? false);
    }

    private sealed record ParsedOriginal(Dictionary<string, OriginalEntry> Entries, List<string> Touched, DateTime? CreatedUtc, int OsBuild, bool Complete);
}

/// <summary>What a batch does.</summary>
public enum BatchKind
{
    Apply,
    Revert,
    ResetToDefaults,
}

/// <summary>State of the last batch in the journal.</summary>
public enum JournalState
{
    Running,
    Completed,
    Cancelled,
    Recovered,
}

/// <summary>A batch as recorded in backups\journal.json.</summary>
public sealed class JournalRecord
{
    public required string BatchId { get; init; }

    public required BatchKind Kind { get; init; }

    public required DateTime StartedUtc { get; init; }

    public DateTime? FinishedUtc { get; set; }

    public JournalState State { get; set; } = JournalState.Running;

    public List<string> Tweaks { get; init; } = new();

    /// <summary>Tweaks that finished successfully in this batch, in order.</summary>
    public List<string> Completed { get; init; } = new();

    /// <summary>The tweak that was being changed (set while it runs).</summary>
    public string? Current { get; set; }

    public IReadOnlyList<string> Remaining => Tweaks.Where(t => !Completed.Contains(t, StringComparer.OrdinalIgnoreCase) && !string.Equals(t, Current, StringComparison.OrdinalIgnoreCase)).ToList();

    public JsonObject ToJson() => new()
    {
        ["formatVersion"] = BatchJournal.FormatVersion,
        ["batchId"] = BatchId,
        ["kind"] = Kind.ToString(),
        ["startedUtc"] = StartedUtc.ToString("o", CultureInfo.InvariantCulture),
        ["finishedUtc"] = FinishedUtc?.ToString("o", CultureInfo.InvariantCulture),
        ["state"] = State.ToString(),
        ["current"] = Current,
        ["tweaks"] = new JsonArray(Tweaks.Select(t => (JsonNode?)JsonValue.Create(t)).ToArray()),
        ["completed"] = new JsonArray(Completed.Select(t => (JsonNode?)JsonValue.Create(t)).ToArray()),
    };

    public static JournalRecord FromJson(JsonNode node) => new()
    {
        BatchId = node["batchId"]?.GetValue<string>() ?? Guid.NewGuid().ToString("N"),
        Kind = Enum.TryParse<BatchKind>(node["kind"]?.GetValue<string>(), out var kind) ? kind : BatchKind.Apply,
        StartedUtc = DateTime.Parse(node["startedUtc"]!.GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
        FinishedUtc = node["finishedUtc"]?.GetValue<string>() is { } f ? DateTime.Parse(f, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind) : null,
        State = Enum.TryParse<JournalState>(node["state"]?.GetValue<string>(), out var state) ? state : JournalState.Running,
        Current = node["current"]?.GetValue<string>(),
        Tweaks = (node["tweaks"] as JsonArray ?? new JsonArray()).Select(n => n?.GetValue<string>()).OfType<string>().ToList(),
        Completed = (node["completed"] as JsonArray ?? new JsonArray()).Select(n => n?.GetValue<string>()).OfType<string>().ToList(),
    };
}

/// <summary>
/// Transaction journal (backups\journal.json). It is written before every tweak of a batch, so after a
/// crash or power loss the next start knows which batch was interrupted and which tweak was in progress.
/// </summary>
public sealed class BatchJournal
{
    public const string FileName = "journal.json";
    public const int FormatVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly object _sync = new();
    private readonly ILogger _log;

    public BatchJournal(string directory, ILogger log)
    {
        _log = log;
        FilePath = Path.Combine(directory, FileName);
        Last = Load();
    }

    public string FilePath { get; }

    /// <summary>The most recent batch (running, finished or recovered).</summary>
    public JournalRecord? Last { get; private set; }

    /// <summary>The batch that was running when the program stopped unexpectedly, if any.</summary>
    public JournalRecord? Interrupted => Last is { State: JournalState.Running } record ? record : null;

    public JournalRecord Begin(BatchKind kind, IEnumerable<string> tweakIds)
    {
        var record = new JournalRecord
        {
            BatchId = Guid.NewGuid().ToString("N"),
            Kind = kind,
            StartedUtc = DateTime.UtcNow,
            Tweaks = tweakIds.ToList(),
        };
        Write(record);
        return record;
    }

    public void Starting(JournalRecord record, string tweakId)
    {
        record.Current = tweakId;
        Write(record);
    }

    public void Finished(JournalRecord record, string tweakId, bool succeeded)
    {
        if (succeeded && !record.Completed.Contains(tweakId, StringComparer.OrdinalIgnoreCase))
        {
            record.Completed.Add(tweakId);
        }

        record.Current = null;
        Write(record);
    }

    public void End(JournalRecord record, JournalState state)
    {
        record.State = state;
        record.Current = null;
        record.FinishedUtc = DateTime.UtcNow;
        Write(record);
    }

    private void Write(JournalRecord record)
    {
        lock (_sync)
        {
            Last = record;
            try
            {
                var temp = FilePath + ".tmp";
                File.WriteAllText(temp, record.ToJson().ToJsonString(JsonOptions), new UTF8Encoding(false));
                File.Move(temp, FilePath, true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _log.Warn($"The journal could not be written ({ex.Message}); crash recovery is not available for this batch.");
            }
        }
    }

    private JournalRecord? Load()
    {
        if (!File.Exists(FilePath))
        {
            return null;
        }

        try
        {
            var node = JsonNode.Parse(File.ReadAllText(FilePath));
            return node is null ? null : JournalRecord.FromJson(node);
        }
        catch (Exception ex) when (ex is JsonException or IOException or InvalidOperationException or FormatException or NullReferenceException)
        {
            _log.Warn($"The journal could not be read and is ignored: {ex.Message}");
            return null;
        }
    }
}

/// <summary>Exports and imports the backup folder as a zip file (format version in manifest.json).</summary>
public static class BackupArchive
{
    public const int FormatVersion = 1;
    private const string Manifest = "manifest.json";

    /// <summary>Writes every backup file (original state, per-tweak backups, archive, .reg exports, journal) to a zip.</summary>
    public static int Export(string backupDirectory, string zipFile, int osBuild)
    {
        var temp = zipFile + ".tmp";
        var count = 0;
        using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
        {
            foreach (var file in Directory.EnumerateFiles(backupDirectory, "*", SearchOption.AllDirectories))
            {
                if (file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var name = Path.GetRelativePath(backupDirectory, file).Replace('\\', '/');
                zip.CreateEntryFromFile(file, name, CompressionLevel.Optimal);
                count++;
            }

            var manifest = zip.CreateEntry(Manifest);
            using var writer = new StreamWriter(manifest.Open(), new UTF8Encoding(false));
            writer.Write(new JsonObject
            {
                ["app"] = "MixonTweaks",
                ["formatVersion"] = FormatVersion,
                ["createdUtc"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                ["osBuild"] = osBuild,
                ["files"] = count,
            }.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }

        File.Move(temp, zipFile, true);
        return count;
    }

    /// <summary>
    /// Imports a backup zip. Per-tweak backups that do not exist yet are added; an existing backup is
    /// replaced only when the imported one is older (it holds the earlier, truer original). The original
    /// state is merged entry by entry. Nothing outside the backup folder is written.
    /// </summary>
    public static ImportResult Import(string zipFile, string backupDirectory, OriginalStateStore original)
    {
        using var zip = ZipFile.OpenRead(zipFile);
        var manifest = zip.GetEntry(Manifest) ?? throw new InvalidDataException("This file is not a MixonTweaks backup (manifest.json is missing).");
        using (var reader = new StreamReader(manifest.Open()))
        {
            var node = JsonNode.Parse(reader.ReadToEnd());
            var version = node?["formatVersion"]?.GetValue<int>() ?? 0;
            if (node?["app"]?.GetValue<string>() != "MixonTweaks" || version < 1)
            {
                throw new InvalidDataException("This file is not a MixonTweaks backup.");
            }

            if (version > FormatVersion)
            {
                throw new InvalidDataException("This backup was made by a newer MixonTweaks. Update the program to import it.");
            }
        }

        var root = Path.GetFullPath(backupDirectory);
        var added = 0;
        var replaced = 0;
        var originals = 0;
        foreach (var entry in zip.Entries)
        {
            if (entry.FullName == Manifest || entry.FullName.EndsWith('/'))
            {
                continue;
            }

            var target = Path.GetFullPath(Path.Combine(root, entry.FullName.Replace('/', Path.DirectorySeparatorChar)));
            if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"The backup contains an unsafe path: {entry.FullName}");
            }

            if (entry.FullName == OriginalStateStore.FileName)
            {
                using var reader = new StreamReader(entry.Open());
                originals += original.MergeFrom(JsonNode.Parse(reader.ReadToEnd()) ?? new JsonObject());
                continue;
            }

            if (entry.FullName == BatchJournal.FileName)
            {
                continue;
            }

            var isTweakBackup = !entry.FullName.Contains('/', StringComparison.Ordinal) && entry.FullName.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
            if (File.Exists(target))
            {
                if (!isTweakBackup || !ImportedIsOlder(entry, target))
                {
                    continue;
                }

                replaced++;
            }
            else
            {
                added++;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, true);
        }

        original.Save();
        return new ImportResult(added, replaced, originals);
    }

    private static bool ImportedIsOlder(ZipArchiveEntry entry, string existingFile)
    {
        try
        {
            using var reader = new StreamReader(entry.Open());
            var imported = TweakBackup.FromJson(JsonNode.Parse(reader.ReadToEnd())!);
            var current = TweakBackup.FromJson(JsonNode.Parse(File.ReadAllText(existingFile))!);
            return imported.CreatedUtc < current.CreatedUtc;
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException or NullReferenceException or KeyNotFoundException)
        {
            return false;
        }
    }
}

public sealed record ImportResult(int Added, int Replaced, int OriginalEntries);
