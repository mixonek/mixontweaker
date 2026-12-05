using MixonTweaks.Core.Logging;
using MixonTweaks.Core.Platform;

namespace MixonTweaks.Core.Services;

/// <summary>
/// Reads and writes the "key=value;" lists Windows keeps under HKCU\Software\Microsoft\DirectX\UserGpuPreferences
/// (the per-app graphics preference and the global "Optimizations for windowed games" switch). Every change keeps
/// the other entries of the list exactly as they were.
/// </summary>
public static class DirectXSettings
{
    public const string KeyPath = @"Software\Microsoft\DirectX\UserGpuPreferences";

    public const string GlobalValue = "DirectXUserGlobalSettings";

    public static IReadOnlyList<KeyValuePair<string, string>> Parse(string? data)
    {
        var list = new List<KeyValuePair<string, string>>();
        foreach (var part in (data ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var equals = part.IndexOf('=', StringComparison.Ordinal);
            list.Add(equals < 0
                ? new KeyValuePair<string, string>(part, string.Empty)
                : new KeyValuePair<string, string>(part[..equals].Trim(), part[(equals + 1)..].Trim()));
        }

        return list;
    }

    public static string? Get(string? data, string key) =>
        Parse(data).Where(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase)).Select(p => p.Value).FirstOrDefault();

    /// <summary>Returns <paramref name="data"/> with <paramref name="key"/> set to <paramref name="value"/>, or removed when the value is null. Other entries keep their text and order.</summary>
    public static string With(string? data, string key, string? value)
    {
        var tokens = (data ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var index = tokens.FindIndex(t => string.Equals(KeyOf(t), key, StringComparison.OrdinalIgnoreCase));
        if (value is null)
        {
            if (index >= 0)
            {
                tokens.RemoveAt(index);
            }
        }
        else if (index >= 0)
        {
            tokens[index] = $"{KeyOf(tokens[index])}={value}";
        }
        else
        {
            tokens.Add($"{key}={value}");
        }

        return string.Concat(tokens.Select(t => t + ";"));
    }

    private static string KeyOf(string token)
    {
        var equals = token.IndexOf('=', StringComparison.Ordinal);
        return (equals < 0 ? token : token[..equals]).Trim();
    }

    /// <summary>Sets or removes one entry of a value, deleting the value when no entry is left.</summary>
    public static void Write(IRegistry registry, string valueName, string key, string? value)
    {
        var current = registry.GetValue(RegHive.CurrentUser, KeyPath, valueName)?.Text;
        var updated = With(current, key, value);
        if (updated.Length == 0)
        {
            registry.DeleteValue(RegHive.CurrentUser, KeyPath, valueName);
        }
        else
        {
            registry.SetValue(RegHive.CurrentUser, KeyPath, valueName, RegValue.Sz(updated));
        }
    }
}

/// <summary>One app with a graphics preference.</summary>
public sealed record GpuPreferenceEntry(string Path, string Preference);

/// <summary>
/// The per-app graphics preference of Settings > System > Display > Graphics. On laptops with two GPUs a game that
/// Windows or the driver puts on the integrated GPU loses most of its frame rate; "High performance" sends it to the
/// dedicated GPU. This is the documented setting Windows itself writes, so it is kept by updates and can be changed
/// back in Settings at any time.
/// </summary>
public sealed class GpuPreferenceService
{
    public const string PreferenceKey = "GpuPreference";

    private readonly IRegistry _registry;
    private readonly ILogger _log;

    public GpuPreferenceService(IRegistry registry, ILogger log)
    {
        _registry = registry;
        _log = log;
    }

    public static string Describe(string preference) => preference switch
    {
        "0" => "Let Windows decide",
        "1" => "Power saving GPU",
        "2" => "High performance GPU",
        _ => $"GpuPreference={preference}",
    };

    public IReadOnlyList<GpuPreferenceEntry> List() => _registry.GetValueNames(RegHive.CurrentUser, DirectXSettings.KeyPath)
        .Where(name => !string.Equals(name, DirectXSettings.GlobalValue, StringComparison.OrdinalIgnoreCase) && name.Length > 0)
        .Select(name => (name, value: DirectXSettings.Get(_registry.GetValue(RegHive.CurrentUser, DirectXSettings.KeyPath, name)?.Text, PreferenceKey)))
        .Where(p => p.value is not null)
        .Select(p => new GpuPreferenceEntry(p.name, p.value!))
        .OrderBy(e => e.Path, StringComparer.OrdinalIgnoreCase)
        .ToList();

    public string? Get(string exePath) =>
        DirectXSettings.Get(_registry.GetValue(RegHive.CurrentUser, DirectXSettings.KeyPath, exePath)?.Text, PreferenceKey);

    public void SetHighPerformance(string exePath)
    {
        Validate(exePath);
        DirectXSettings.Write(_registry, exePath, PreferenceKey, "2");
        _log.Info($"Graphics preference for {exePath}: High performance GPU");
    }

    /// <summary>Removes the preference so Windows decides again. Other entries of the same app are kept.</summary>
    public bool Remove(string exePath)
    {
        if (Get(exePath) is null)
        {
            return false;
        }

        DirectXSettings.Write(_registry, exePath, PreferenceKey, null);
        _log.Info($"Graphics preference for {exePath} removed (Windows decides)");
        return true;
    }

    /// <summary>The buttons shown on the Latency &amp; Timing page. <paramref name="pickExe"/> asks the user for a game's exe.</summary>
    public IReadOnlyList<MaintenanceOperation> Operations(Func<string?> pickExe, bool hybridGraphics) =>
    [
        new MaintenanceOperation
        {
            Id = "gpu.high-performance",
            Group = "Graphics preference",
            Name = "Run a game on the high-performance GPU…",
            Description = hybridGraphics
                ? "This PC has more than one GPU. Pick a game's .exe and Windows will always start it on the dedicated GPU (the same switch as Settings > System > Display > Graphics). Restart the game afterwards."
                : "Pick a game's .exe and Windows will start it on the high-performance GPU. Only matters on PCs with two GPUs (most gaming laptops); on a single-GPU PC it changes nothing.",
            Glyph = "",
            Duration = "a few seconds",
            Run = (output, _) =>
            {
                var exe = pickExe();
                if (exe is null)
                {
                    return Task.FromResult(ToolResult.Ok("No game was chosen; nothing changed."));
                }

                SetHighPerformance(exe);
                output($"{exe}: High performance GPU");
                return Task.FromResult(ToolResult.Ok($"{FileName(exe)} will start on the high-performance GPU. Restart the game if it is running."));
            },
        },
        new MaintenanceOperation
        {
            Id = "gpu.list",
            Group = "Graphics preference",
            Name = "Show the graphics preferences",
            Description = "Lists every app that has its own graphics preference.",
            Glyph = "",
            Duration = "instant",
            Run = (output, _) =>
            {
                var entries = List();
                foreach (var entry in entries)
                {
                    output($"{Describe(entry.Preference)}: {entry.Path}");
                }

                return Task.FromResult(ToolResult.Ok(entries.Count == 0 ? "No app has its own graphics preference." : $"{entries.Count} app(s) have their own graphics preference (see the output)."));
            },
        },
        new MaintenanceOperation
        {
            Id = "gpu.remove",
            Group = "Graphics preference",
            Name = "Let Windows decide for a game…",
            Description = "Pick a game's .exe to remove its graphics preference, so Windows chooses the GPU again.",
            Glyph = "",
            Duration = "a few seconds",
            Run = (output, _) =>
            {
                var exe = pickExe();
                if (exe is null)
                {
                    return Task.FromResult(ToolResult.Ok("No game was chosen; nothing changed."));
                }

                var removed = Remove(exe);
                output(removed ? $"{exe}: preference removed" : $"{exe}: had no preference");
                return Task.FromResult(ToolResult.Ok(removed ? $"Windows chooses the GPU for {FileName(exe)} again." : $"{FileName(exe)} had no graphics preference."));
            },
        },
    ];

    /// <summary>A drive path (C:\...) or a UNC path (\\server\share\...), the forms Windows stores here.</summary>
    private static bool IsWindowsFullPath(string path) =>
        (path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/')
        || path.StartsWith(@"\\", StringComparison.Ordinal);

    private static string FileName(string path) => path[(path.LastIndexOfAny(['\\', '/']) + 1)..];

    private static void Validate(string exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath) || !IsWindowsFullPath(exePath) || !exePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Choose the full path of a program's .exe file.", nameof(exePath));
        }
    }
}
