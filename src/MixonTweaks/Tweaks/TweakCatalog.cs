using System.Text.Json;
using System.Text.Json.Nodes;
using MixonTweaks.Core.Engine;
using MixonTweaks.Core.Platform;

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
            new LatencyTweaks(),
            new LaptopTweaks(),
            new NetworkTweaks(),
            new InterfaceTweaks(),
            new UpdateTweaks(),
            new FeatureTweaks(),
        };
        return sections.SelectMany(s => s.Build()).ToList();
    }
}

/// <summary>
/// A named selection of tweaks. Harmful tweaks are never selected. With <see cref="SafeOnly"/> only tweaks with
/// a proven effect, low risk on this device and a complete undo are selected.
/// </summary>
public sealed record Preset(string Id, string Name, string Description, string Glyph, Func<TweakDefinition, SystemProfile, bool> Selector, bool RevertsEverything = false, bool SafeOnly = false)
{
    public bool Includes(TweakDefinition tweak, SystemProfile profile) =>
        !RevertsEverything
        && tweak.Effectiveness != Effectiveness.Harmful
        && (!SafeOnly || (tweak.Effectiveness == Effectiveness.Effective && tweak.RiskFor(profile) == RiskLevel.Low && !tweak.IsIrreversible))
        && Selector(tweak, profile);

    public IReadOnlyList<TweakDefinition> Select(IEnumerable<TweakDefinition> catalog, SystemProfile profile) =>
        catalog.Where(t => Includes(t, profile)).ToList();
}

/// <summary>Built-in presets.</summary>
public static class Presets
{
    public static Preset Safe { get; } = new("safe", "Safe / Recommended",
        "For every PC: telemetry, ads and suggestions off, promoted apps removed, Game Mode on and Game DVR off, sensible Explorer defaults. Only changes with a proven effect, low risk and a complete undo; nothing that touches power plans, sleep, drivers or services.",
        "", (t, _) => t.Tags.Contains(PresetTags.Standard), SafeOnly: true);

    public static Preset Competitive { get; } = new("competitive", "Competitive (lowest latency)",
        "Safe / Recommended plus the changes that measurably lower input lag or stutter: windowed game optimizations, mouse acceleration off, USB and PCIe power saving off while plugged in, and the High Performance plan on desktops. Nothing rated placebo or harmful, and nothing high-risk on this device.",
        "", (t, p) => (Safe.Includes(t, p) || t.Tags.Contains(PresetTags.Competitive))
            && t.Effectiveness is Effectiveness.Effective or Effectiveness.Situational
            && t.RiskFor(p) != RiskLevel.High);

    public static Preset LaptopBalanced { get; } = new("laptop-balanced", "Laptop Balanced",
        "For gaming on laptops: Safe / Recommended plus windowed game optimizations, hibernate at critical battery and the battery percentage. Power plans, CPU limits, USB/PCIe and Wi-Fi power settings stay as the manufacturer set them. For the best FPS plug in and choose Settings > Power > Power mode > Best performance; on two-GPU laptops use \"Run a game on the high-performance GPU\" on the Latency & Timing page.",
        "", (t, _) => t.Tags.Contains(PresetTags.Standard) || t.Tags.Contains(PresetTags.LaptopBalanced), SafeOnly: true);

    public static IReadOnlyList<Preset> BuiltIn { get; } = new[]
    {
        Safe,
        Competitive,
        LaptopBalanced,
        new Preset("minimal", "Minimal", "Only the least intrusive privacy and ad settings. Nothing is removed and no service is changed except telemetry.", "", (t, _) => t.Tags.Contains(PresetTags.Minimal)),
        new Preset("battery", "Laptop Battery", "Longer battery life: energy saver at 30%, CPU limit and boost off on battery only, no network in Modern Standby, background apps limited. Plugged-in performance is unchanged.", "", (t, p) => t.Tags.Contains(PresetTags.Battery) && t.RiskFor(p) != RiskLevel.High),
        new Preset("privacy", "Max Privacy", "Every privacy option including app permissions for contacts, calendar and similar data. Camera and microphone access stay as they are.", "", (t, p) => t.Tags.Contains(PresetTags.Privacy) && t.RiskFor(p) != RiskLevel.High && !t.Id.StartsWith("privacy.perm-camera", StringComparison.Ordinal) && !t.Id.StartsWith("privacy.perm-microphone", StringComparison.Ordinal)),
        new Preset("debloat", "Aggressive Debloat", "Removes all recommended apps (Microsoft and third-party), turns off Copilot/Recall/Widgets, OneDrive and Edge prompts. Optional apps (Paint, Camera, Phone Link...), the Microsoft Store, Xbox app and the components games need are kept.", "", (t, p) => t.Tags.Contains(PresetTags.Debloat) && t.RiskFor(p) != RiskLevel.High),
        new Preset("revert-all", "Restore original state", "Puts back every setting MixonTweaks changed, using the values recorded before its first change (backups\\original-state.json). Settings it never touched stay as they are.", "", (_, _) => false, RevertsEverything: true),
    };

    public static Preset ServiceSafe { get; } = new("svc-safe", "Safe", "Services almost nobody needs. Frees a little RAM; no FPS change.", "", (t, _) => t.Tags.Contains(PresetTags.ServiceSafe));

    public static Preset ServiceGaming { get; } = new("svc-gaming", "Gaming PC", "Safe plus services a gaming desktop rarely uses. Xbox services are kept. Turns off features, it does not raise FPS.", "", (t, _) => t.Tags.Contains(PresetTags.ServiceGaming));

    public static Preset ServiceAggressive { get; } = new("svc-aggressive", "Aggressive", "Gaming PC plus services with visible side effects (search indexing, printing, Xbox, Remote Desktop...).", "", (t, _) => t.Tags.Contains(PresetTags.ServiceAggressive));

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
