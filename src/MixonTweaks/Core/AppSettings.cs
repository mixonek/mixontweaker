using System.Text.Json;
using System.Text.Json.Nodes;
using MixonTweaks.Core.Logging;
using MixonTweaks.Core.Platform;

namespace MixonTweaks.Core;

/// <summary>User settings stored in %LOCALAPPDATA%\MixonTweaks\config\settings.json and protected-apps.json.</summary>
public sealed class AppSettings
{
    public const string SettingsFile = "settings.json";
    public const string ProtectedAppsFile = "protected-apps.json";

    /// <summary>Create a System Restore point before applying tweaks.</summary>
    public bool CreateRestorePoint { get; set; } = true;

    /// <summary>Ask for confirmation (with the list of changes) before applying high-risk tweaks.</summary>
    public bool ConfirmHighRisk { get; set; } = true;

    /// <summary>Remove apps for all users instead of the current user only.</summary>
    public AppxRemovalScope AppxScope { get; set; } = AppxRemovalScope.CurrentUser;

    /// <summary>Restart Explorer automatically after tweaks that need it.</summary>
    public bool AutoRestartExplorer { get; set; } = true;

    /// <summary>Extra package name patterns that must never be removed (in addition to the built-in list).</summary>
    public List<string> ExtraProtectedApps { get; set; } = new();

    public static AppSettings Load(string configDirectory, ILogger log)
    {
        var settings = new AppSettings();
        var file = Path.Combine(configDirectory, SettingsFile);
        try
        {
            if (File.Exists(file) && JsonNode.Parse(File.ReadAllText(file)) is JsonObject json)
            {
                settings.CreateRestorePoint = json["createRestorePoint"]?.GetValue<bool>() ?? settings.CreateRestorePoint;
                settings.ConfirmHighRisk = json["confirmHighRisk"]?.GetValue<bool>() ?? settings.ConfirmHighRisk;
                settings.AutoRestartExplorer = json["autoRestartExplorer"]?.GetValue<bool>() ?? settings.AutoRestartExplorer;
                settings.AppxScope = string.Equals(json["appxScope"]?.GetValue<string>(), nameof(AppxRemovalScope.AllUsers), StringComparison.OrdinalIgnoreCase)
                    ? AppxRemovalScope.AllUsers
                    : AppxRemovalScope.CurrentUser;
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or IOException or FormatException)
        {
            log.Warn($"Settings file could not be read, defaults are used: {ex.Message}");
        }

        var protectedFile = Path.Combine(configDirectory, ProtectedAppsFile);
        try
        {
            if (File.Exists(protectedFile) && JsonNode.Parse(File.ReadAllText(protectedFile)) is JsonArray list)
            {
                settings.ExtraProtectedApps = list.Select(n => n is JsonValue v && v.TryGetValue<string>(out var s) ? s.Trim() : null)
                    .OfType<string>()
                    .Where(s => s.Length > 0)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or IOException)
        {
            log.Warn($"Protected apps file could not be read: {ex.Message}");
        }

        return settings;
    }

    public void Save(string configDirectory)
    {
        Directory.CreateDirectory(configDirectory);
        var json = new JsonObject
        {
            ["createRestorePoint"] = CreateRestorePoint,
            ["confirmHighRisk"] = ConfirmHighRisk,
            ["autoRestartExplorer"] = AutoRestartExplorer,
            ["appxScope"] = AppxScope.ToString(),
        };
        WriteAtomic(Path.Combine(configDirectory, SettingsFile), json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        var list = new JsonArray(ExtraProtectedApps.Select(s => (JsonNode?)JsonValue.Create(s)).ToArray());
        WriteAtomic(Path.Combine(configDirectory, ProtectedAppsFile), list.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    private static void WriteAtomic(string file, string content)
    {
        var temp = file + ".tmp";
        File.WriteAllText(temp, content);
        File.Move(temp, file, true);
    }
}
