using System.Text.Json;
using System.Text.Json.Nodes;
using MixonTweaks.Core.Engine;

namespace MixonTweaks.Tweaks;

/// <summary>The complete list of tweaks.</summary>
public static class TweakCatalog
{
    private static readonly Lazy<IReadOnlyList<TweakDefinition>> Lazy = new(Build);

    public static IReadOnlyList<TweakDefinition> All => Lazy.Value;

    private static IReadOnlyList<TweakDefinition> Build()
    {
        var sections = new CatalogSection[]
        {
            new PrivacyTweaks(),
            new ServiceTweaks(),
            new DebloatTweaks(),
            new PerformanceTweaks(),
            new LaptopTweaks(),
            new NetworkTweaks(),
            new InterfaceTweaks(),
            new UpdateTweaks(),
            new FeatureTweaks(),
        };
        return sections.SelectMany(s => s.Build()).ToList();
    }
}

/// <summary>A named selection of tweaks.</summary>
public sealed record Preset(string Id, string Name, string Description, string Glyph, Func<TweakDefinition, bool> Selector, bool RevertsEverything = false)
{
    public IReadOnlyList<TweakDefinition> Select(IEnumerable<TweakDefinition> catalog) => catalog.Where(Selector).ToList();
}

/// <summary>Built-in presets.</summary>
public static class Presets
{
    public static IReadOnlyList<Preset> BuiltIn { get; } = new[]
    {
        new Preset("minimal", "Minimal", "Only the least intrusive privacy and ad settings. Nothing is removed and no service is changed except telemetry.", "", t => t.Tags.Contains(PresetTags.Minimal)),
        new Preset("standard", "Standard", "Recommended for most PCs: privacy, ads and suggestions off, promoted third-party apps and MSN apps removed, sensible Explorer and taskbar defaults.", "", t => t.Tags.Contains(PresetTags.Standard)),
        new Preset("gaming", "Gaming", "Standard privacy plus Game DVR off, Game Mode on, faster input, mouse acceleration off, gaming service preset. Xbox apps and services are kept.", "", t => t.Tags.Contains(PresetTags.Gaming)),
        new Preset("battery", "Laptop Battery", "Battery-friendly settings: energy saver at 30%, CPU limit and boost off on battery, no network in standby, background apps limited.", "", t => t.Tags.Contains(PresetTags.Battery)),
        new Preset("privacy", "Max Privacy", "Every privacy option including app permissions for contacts, calendar and similar data. Camera and microphone access stay as they are.", "", t => t.Tags.Contains(PresetTags.Privacy) && t.Risk != RiskLevel.High && !t.Id.StartsWith("privacy.perm-camera", StringComparison.Ordinal) && !t.Id.StartsWith("privacy.perm-microphone", StringComparison.Ordinal)),
        new Preset("debloat", "Aggressive Debloat", "Removes all recommended apps (Microsoft and third-party), turns off Copilot/Recall/Widgets, OneDrive and Edge prompts. Optional apps (Paint, Camera, Phone Link...) are kept.", "", t => t.Tags.Contains(PresetTags.Debloat) && t.Risk != RiskLevel.High),
        new Preset("revert-all", "Revert Everything", "Reverts every tweak that MixonTweaks applied on this PC, using the saved original values.", "", _ => false, RevertsEverything: true),
    };

    public static Preset ServiceSafe { get; } = new("svc-safe", "Safe", "Services almost nobody needs.", "", t => t.Tags.Contains(PresetTags.ServiceSafe));

    public static Preset ServiceGaming { get; } = new("svc-gaming", "Gaming", "Safe plus services a gaming PC rarely uses. Xbox services are kept.", "", t => t.Tags.Contains(PresetTags.ServiceGaming));

    public static Preset ServiceAggressive { get; } = new("svc-aggressive", "Aggressive", "Gaming plus services with visible side effects (search indexing, printing, Xbox, Remote Desktop...).", "", t => t.Tags.Contains(PresetTags.ServiceAggressive));

    /// <summary>Writes a list of tweak ids as a preset file.</summary>
    public static string Export(string name, IEnumerable<string> tweakIds)
    {
        var json = new JsonObject
        {
            ["format"] = "MixonTweaks preset",
            ["name"] = name,
            ["created"] = DateTime.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
            ["tweaks"] = new JsonArray(tweakIds.Distinct(StringComparer.OrdinalIgnoreCase).Select(id => (JsonNode?)JsonValue.Create(id)).ToArray()),
        };
        return json.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>Reads a preset file. Unknown ids are returned separately so the user can be told about them.</summary>
    public static (string Name, IReadOnlyList<TweakDefinition> Tweaks, IReadOnlyList<string> Unknown) Import(string json, IReadOnlyList<TweakDefinition> catalog)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(json);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"The file is not valid JSON: {ex.Message}", ex);
        }

        if (root?["tweaks"] is not JsonArray ids)
        {
            throw new InvalidDataException("The file is not a MixonTweaks preset (no \"tweaks\" list).");
        }

        var byId = catalog.ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
        var tweaks = new List<TweakDefinition>();
        var unknown = new List<string>();
        foreach (var node in ids)
        {
            var id = node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
            if (string.IsNullOrWhiteSpace(id))
            {
                continue;
            }

            if (byId.TryGetValue(id, out var tweak))
            {
                if (!tweaks.Contains(tweak))
                {
                    tweaks.Add(tweak);
                }
            }
            else
            {
                unknown.Add(id);
            }
        }

        var name = root["name"] is JsonValue n && n.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text) ? text : "Imported preset";
        return (name, tweaks, unknown);
    }
}
