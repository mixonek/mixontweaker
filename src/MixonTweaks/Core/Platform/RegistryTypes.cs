using System.Globalization;
using System.Text.Json.Nodes;

namespace MixonTweaks.Core.Platform;

/// <summary>Registry root keys used by tweaks.</summary>
public enum RegHive
{
    LocalMachine,
    CurrentUser,
    Users,
    ClassesRoot,
}

/// <summary>Registry value types.</summary>
public enum RegKind
{
    String,
    ExpandString,
    MultiString,
    DWord,
    QWord,
    Binary,
}

/// <summary>An immutable registry value of any supported type.</summary>
public sealed class RegValue : IEquatable<RegValue>
{
    private RegValue(RegKind kind, string? text, string[]? lines, long number, byte[]? bytes)
    {
        Kind = kind;
        Text = text;
        Lines = lines;
        Number = number;
        Bytes = bytes;
    }

    public RegKind Kind { get; }

    /// <summary>Data for String and ExpandString.</summary>
    public string? Text { get; }

    /// <summary>Data for MultiString.</summary>
    public string[]? Lines { get; }

    /// <summary>Data for DWord (0..0xFFFFFFFF) and QWord (raw 64 bits).</summary>
    public long Number { get; }

    /// <summary>Data for Binary.</summary>
    public byte[]? Bytes { get; }

    public static RegValue DWord(long value) => new(RegKind.DWord, null, null, value & 0xFFFFFFFFL, null);

    public static RegValue QWord(long value) => new(RegKind.QWord, null, null, value, null);

    public static RegValue Sz(string value) => new(RegKind.String, value, null, 0, null);

    public static RegValue ExpandSz(string value) => new(RegKind.ExpandString, value, null, 0, null);

    public static RegValue Multi(params string[] lines) => new(RegKind.MultiString, null, lines.ToArray(), 0, null);

    public static RegValue Binary(byte[] bytes) => new(RegKind.Binary, null, null, 0, bytes.ToArray());

    public static RegValue Binary(string hex)
    {
        var clean = hex.Replace(",", string.Empty, StringComparison.Ordinal).Replace(" ", string.Empty, StringComparison.Ordinal);
        return Binary(Convert.FromHexString(clean));
    }

    /// <summary>Human readable form used in details and logs, e.g. "1 (DWORD)".</summary>
    public string Display()
    {
        return Kind switch
        {
            RegKind.DWord => $"{Number.ToString(CultureInfo.InvariantCulture)} (0x{Number:X8}, DWORD)",
            RegKind.QWord => $"{Number.ToString(CultureInfo.InvariantCulture)} (QWORD)",
            RegKind.String => $"\"{Text}\" (REG_SZ)",
            RegKind.ExpandString => $"\"{Text}\" (REG_EXPAND_SZ)",
            RegKind.MultiString => $"[{string.Join(", ", (Lines ?? Array.Empty<string>()).Select(l => $"\"{l}\""))}] (REG_MULTI_SZ)",
            _ => $"{Convert.ToHexString(Bytes ?? Array.Empty<byte>())} (REG_BINARY)",
        };
    }

    public bool Equals(RegValue? other)
    {
        if (other is null || other.Kind != Kind)
        {
            return false;
        }

        return Kind switch
        {
            RegKind.DWord or RegKind.QWord => Number == other.Number,
            RegKind.String or RegKind.ExpandString => string.Equals(Text, other.Text, StringComparison.Ordinal),
            RegKind.MultiString => (Lines ?? Array.Empty<string>()).SequenceEqual(other.Lines ?? Array.Empty<string>(), StringComparer.Ordinal),
            _ => (Bytes ?? Array.Empty<byte>()).AsSpan().SequenceEqual(other.Bytes ?? Array.Empty<byte>()),
        };
    }

    public override bool Equals(object? obj) => Equals(obj as RegValue);

    public override int GetHashCode() => HashCode.Combine(Kind, Number, Text);

    public override string ToString() => Display();

    /// <summary>Serializes the value for the JSON backup.</summary>
    public JsonObject ToJson()
    {
        var obj = new JsonObject { ["kind"] = Kind.ToString() };
        switch (Kind)
        {
            case RegKind.DWord:
            case RegKind.QWord:
                obj["number"] = Number;
                break;
            case RegKind.String:
            case RegKind.ExpandString:
                obj["text"] = Text;
                break;
            case RegKind.MultiString:
                obj["lines"] = new JsonArray((Lines ?? Array.Empty<string>()).Select(l => (JsonNode?)JsonValue.Create(l)).ToArray());
                break;
            default:
                obj["base64"] = Convert.ToBase64String(Bytes ?? Array.Empty<byte>());
                break;
        }

        return obj;
    }

    /// <summary>Reads a value written by <see cref="ToJson"/>.</summary>
    public static RegValue FromJson(JsonNode node)
    {
        var kind = Enum.Parse<RegKind>(node["kind"]!.GetValue<string>());
        return kind switch
        {
            RegKind.DWord => DWord(node["number"]!.GetValue<long>()),
            RegKind.QWord => QWord(node["number"]!.GetValue<long>()),
            RegKind.String => Sz(node["text"]?.GetValue<string>() ?? string.Empty),
            RegKind.ExpandString => ExpandSz(node["text"]?.GetValue<string>() ?? string.Empty),
            RegKind.MultiString => Multi(node["lines"]!.AsArray().Select(n => n?.GetValue<string>() ?? string.Empty).ToArray()),
            _ => Binary(Convert.FromBase64String(node["base64"]?.GetValue<string>() ?? string.Empty)),
        };
    }
}

/// <summary>Registry access. Implemented by the real Windows registry and by an in-memory fake.</summary>
public interface IRegistry
{
    bool KeyExists(RegHive hive, string path);

    /// <summary>Returns the value or null when it does not exist. Name "" is the default value.</summary>
    RegValue? GetValue(RegHive hive, string path, string name);

    /// <summary>Sets a value, creating the key when needed.</summary>
    void SetValue(RegHive hive, string path, string name, RegValue value);

    /// <summary>Deletes a value. Returns false when it did not exist.</summary>
    bool DeleteValue(RegHive hive, string path, string name);

    void CreateKey(RegHive hive, string path);

    /// <summary>Deletes a key with all sub keys. No error when the key does not exist.</summary>
    void DeleteKeyTree(RegHive hive, string path);

    IReadOnlyList<string> GetSubKeyNames(RegHive hive, string path);

    IReadOnlyList<string> GetValueNames(RegHive hive, string path);
}

/// <summary>Helpers for registry paths.</summary>
public static class RegPath
{
    public static string HiveName(RegHive hive) => hive switch
    {
        RegHive.LocalMachine => "HKEY_LOCAL_MACHINE",
        RegHive.CurrentUser => "HKEY_CURRENT_USER",
        RegHive.Users => "HKEY_USERS",
        _ => "HKEY_CLASSES_ROOT",
    };

    public static string HiveShort(RegHive hive) => hive switch
    {
        RegHive.LocalMachine => "HKLM",
        RegHive.CurrentUser => "HKCU",
        RegHive.Users => "HKU",
        _ => "HKCR",
    };

    public static string Full(RegHive hive, string path) => $"{HiveShort(hive)}\\{path}";

    /// <summary>Returns the parent path or null for a top level key.</summary>
    public static string? Parent(string path)
    {
        var index = path.LastIndexOf('\\');
        return index <= 0 ? null : path[..index];
    }

    /// <summary>Returns the first ancestor of <paramref name="path"/> (or the path itself) that does not exist.</summary>
    public static string? FirstMissing(IRegistry registry, RegHive hive, string path)
    {
        if (registry.KeyExists(hive, path))
        {
            return null;
        }

        var missing = path;
        var parent = Parent(path);
        while (parent is not null && !registry.KeyExists(hive, parent))
        {
            missing = parent;
            parent = Parent(parent);
        }

        return missing;
    }

    /// <summary>
    /// Deletes <paramref name="path"/> and its parents up to <paramref name="stopAt"/> as long as they are
    /// empty (no values and no sub keys). Used to remove keys that a tweak created.
    /// </summary>
    public static void PruneEmpty(IRegistry registry, RegHive hive, string path, string stopAt)
    {
        string? current = path;
        while (current is not null && current.Length >= stopAt.Length)
        {
            if (!registry.KeyExists(hive, current))
            {
                current = Parent(current);
                continue;
            }

            if (registry.GetValueNames(hive, current).Count > 0 || registry.GetSubKeyNames(hive, current).Count > 0)
            {
                return;
            }

            registry.DeleteKeyTree(hive, current);
            if (string.Equals(current, stopAt, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            current = Parent(current);
        }
    }
}
