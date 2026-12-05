using System.Text.Json.Nodes;
using MixonTweaks.Core.Logging;
using MixonTweaks.Core.Platform;

namespace MixonTweaks.Core.Engine;

/// <summary>Risk level shown on every tweak card.</summary>
public enum RiskLevel
{
    Low,
    Medium,
    High,
}

/// <summary>What has to happen before a tweak takes full effect.</summary>
public enum RestartKind
{
    None,
    ExplorerRestart,
    SignOut,
    Reboot,
}

/// <summary>
/// What a tweak really does for performance or latency (or, for non-performance tweaks, whether it does what
/// it says). Measured or documented behavior, not marketing.
/// </summary>
public enum Effectiveness
{
    /// <summary>Does what it says on every supported PC.</summary>
    Effective,

    /// <summary>Helps only on some hardware, drivers or games; neutral elsewhere.</summary>
    Situational,

    /// <summary>No measurable effect on current Windows (kept so users can undo it, or set it consciously).</summary>
    Placebo,

    /// <summary>Usually makes things worse (performance, battery, stability or security). Opt-in only, never in presets.</summary>
    Harmful,
}

/// <summary>Device types a tweak is meant for.</summary>
public enum DeviceScope
{
    Both,
    LaptopOnly,
    DesktopOnly,
}

/// <summary>Windows editions a tweak works on.</summary>
public enum EditionRequirement
{
    Any,
    NotHome,
    EnterpriseOrEducation,
}

/// <summary>Tweak categories (pages in the sidebar).</summary>
public enum TweakCategory
{
    Privacy,
    Services,
    Debloat,
    Performance,
    Laptop,
    Network,
    Interface,
    Updates,
    Features,
    Latency,
}

/// <summary>Display information for categories.</summary>
public static class CategoryInfo
{
    public static string Title(TweakCategory category) => category switch
    {
        TweakCategory.Privacy => "Privacy",
        TweakCategory.Services => "Services",
        TweakCategory.Debloat => "Debloat",
        TweakCategory.Performance => "Performance",
        TweakCategory.Laptop => "Laptop",
        TweakCategory.Network => "Network",
        TweakCategory.Interface => "UI & Explorer",
        TweakCategory.Updates => "Windows Update",
        TweakCategory.Latency => "Latency & Timing",
        _ => "Windows Features",
    };

    public static string Subtitle(TweakCategory category) => category switch
    {
        TweakCategory.Privacy => "Telemetry, advertising, suggestions, app permissions, Copilot and AI, Edge and Office.",
        TweakCategory.Services => "Startup types of Windows services. Every change can be reverted to the exact original startup type.",
        TweakCategory.Debloat => "Remove preinstalled apps, OneDrive and nags. Removed apps can be reinstalled with Revert.",
        TweakCategory.Performance => "Power plans, visual effects, gaming, storage and responsiveness settings.",
        TweakCategory.Laptop => "Battery, lid and power button settings. Only shown as available when a battery is detected.",
        TweakCategory.Network => "TCP/IP behaviour, IPv6, name resolution hardening and hosts file blocking.",
        TweakCategory.Interface => "Taskbar, Start, File Explorer, context menu, theme and accessibility prompts.",
        TweakCategory.Updates => "Windows Update behaviour using official policies only.",
        TweakCategory.Latency => "Everything that affects input and frame delay: power, GPU scheduling, windowed games, MMCSS, timers, mouse and network. Each tweak says honestly whether it helps.",
        _ => "Optional Windows features and capabilities (DISM). Output is shown live in the log.",
    };

    /// <summary>Segoe Fluent Icons / MDL2 glyph.</summary>
    public static string Glyph(TweakCategory category) => category switch
    {
        TweakCategory.Privacy => "",
        TweakCategory.Services => "",
        TweakCategory.Debloat => "",
        TweakCategory.Performance => "",
        TweakCategory.Laptop => "",
        TweakCategory.Network => "",
        TweakCategory.Interface => "",
        TweakCategory.Updates => "",
        TweakCategory.Latency => "",
        _ => "",
    };
}

/// <summary>A tweak: metadata plus the actions that implement it.</summary>
public sealed class TweakDefinition
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public required string Description { get; init; }

    public required TweakCategory Category { get; init; }

    /// <summary>Sub heading inside the category page.</summary>
    public required string Group { get; init; }

    public RiskLevel Risk { get; init; }

    public RestartKind Restart { get; init; }

    public int MinBuild { get; init; }

    public int MaxBuild { get; init; } = int.MaxValue;

    public DeviceScope Device { get; init; }

    public EditionRequirement Edition { get; init; }

    /// <summary>Selected by "Select recommended".</summary>
    public bool Recommended { get; init; }

    /// <summary>Extra warning shown in the details and in the confirmation dialog.</summary>
    public string? Warning { get; init; }

    /// <summary>Tweaks with the same exclusive group are alternative choices for the same setting.</summary>
    public string? ExclusiveGroup { get; init; }

    /// <summary>Preset / tier membership tags (e.g. "standard", "gaming", "svc-safe").</summary>
    public IReadOnlySet<string> Tags { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Other categories in which this tweak is also listed.</summary>
    public IReadOnlyList<TweakCategory> AlsoIn { get; init; } = Array.Empty<TweakCategory>();

    public required IReadOnlyList<TweakAction> Actions { get; init; }

    /// <summary>Honest classification of the effect (see <see cref="Engine.Effectiveness"/>).</summary>
    public Effectiveness Effectiveness { get; init; } = Effectiveness.Effective;

    /// <summary>What the tweak does for performance or latency, shown in the details. Null for non-performance tweaks.</summary>
    public string? EffectNote { get; init; }

    /// <summary>Risk on laptops when it is higher than <see cref="Risk"/> (power management on battery).</summary>
    public RiskLevel? LaptopRisk { get; init; }

    /// <summary>Extra warning shown on laptops.</summary>
    public string? LaptopWarning { get; init; }

    /// <summary>Not offered on Modern Standby (S0) devices (for example the classic High Performance plans).</summary>
    public bool NotOnModernStandby { get; init; }

    /// <summary>Only meaningful on Modern Standby (S0) devices.</summary>
    public bool ModernStandbyOnly { get; init; }

    /// <summary>Risk on the given device (laptops can have a higher risk).</summary>
    public RiskLevel RiskFor(SystemProfile profile) => profile.IsLaptop && LaptopRisk is { } laptop && laptop > Risk ? laptop : Risk;

    /// <summary>Warning on the given device (laptop warnings are added on laptops).</summary>
    public string? WarningFor(SystemProfile profile) => profile.IsLaptop && LaptopWarning is not null
        ? (Warning is null ? LaptopWarning : $"{Warning} {LaptopWarning}")
        : Warning;

    /// <summary>Set when part of the change cannot be undone automatically (explains why).</summary>
    public string? Irreversible { get; init; }

    /// <summary>
    /// Why this tweak may not be fully reversible, or null. Removed apps without a Microsoft Store listing
    /// can only be re-registered while Windows still has their files.
    /// </summary>
    public string? IrreversibleReason => Irreversible
        ?? (Actions.OfType<Actions.AppxRemoveAction>().Any(a => a.StoreProductId is null)
            ? "This app has no Microsoft Store listing. Revert can re-register it only while Windows still keeps its files (removed for the current user only); after removal for all users it cannot be reinstalled automatically."
            : null);

    public bool IsIrreversible => IrreversibleReason is not null;

    public bool RequiresRestart => Restart is RestartKind.Reboot or RestartKind.SignOut;

    public string CompatibilityText
    {
        get
        {
            var text = MinBuild >= 22000 ? "Windows 11" : MaxBuild < 22000 ? "Windows 10" : "Windows 10 and 11";
            if (MinBuild > 22000)
            {
                text += $" (build {MinBuild}+)";
            }
            else if (MinBuild > 0 && MinBuild < 22000)
            {
                text += $" (build {MinBuild}+)";
            }

            if (Edition == EditionRequirement.NotHome)
            {
                text += ", Pro/Enterprise/Education";
            }
            else if (Edition == EditionRequirement.EnterpriseOrEducation)
            {
                text += ", Enterprise/Education";
            }

            if (Device == DeviceScope.LaptopOnly)
            {
                text += ", laptops";
            }
            else if (Device == DeviceScope.DesktopOnly)
            {
                text += ", desktops";
            }

            if (NotOnModernStandby)
            {
                text += ", not on Modern Standby";
            }
            else if (ModernStandbyOnly)
            {
                text += ", Modern Standby only";
            }

            return text;
        }
    }

    public bool IsIn(TweakCategory category) => Category == category || AlsoIn.Contains(category);
}

/// <summary>State of a single action.</summary>
public enum ActionStateKind
{
    Applied,
    NotApplied,
    NotAvailable,

    /// <summary>The target (e.g. an app) is not present. Applied when this tweak removed it, otherwise not available.</summary>
    Absent,
}

public readonly record struct ActionState(ActionStateKind Kind, string? Detail = null)
{
    public static ActionState Applied => new(ActionStateKind.Applied);

    public static ActionState NotApplied => new(ActionStateKind.NotApplied);

    public static ActionState Unavailable(string reason) => new(ActionStateKind.NotAvailable, reason);

    public static ActionState Absent(string reason) => new(ActionStateKind.Absent, reason);

    public static ActionState From(bool applied) => applied ? Applied : NotApplied;
}

/// <summary>Original state of one action, stored in the JSON backup.</summary>
public sealed class ActionSnapshot
{
    public required string Signature { get; init; }

    /// <summary>Human readable state, written to the log (BEFORE/AFTER).</summary>
    public required string Summary { get; init; }

    public required JsonObject Data { get; init; }

    public JsonObject ToJson() => new()
    {
        ["signature"] = Signature,
        ["summary"] = Summary,
        ["data"] = Data.DeepClone(),
    };

    public static ActionSnapshot FromJson(JsonNode node) => new()
    {
        Signature = node["signature"]!.GetValue<string>(),
        Summary = node["summary"]?.GetValue<string>() ?? string.Empty,
        Data = node["data"]?.AsObject().DeepClone().AsObject() ?? new JsonObject(),
    };
}

/// <summary>Options that influence how actions behave.</summary>
public sealed class EngineOptions
{
    public AppxRemovalScope AppxScope { get; set; } = AppxRemovalScope.CurrentUser;

    public ProtectedApps ProtectedApps { get; set; } = new(Array.Empty<string>());

    /// <summary>Folder for file backups made by actions (hosts file copies).</summary>
    public string BackupDirectory { get; set; } = Path.GetTempPath();

    /// <summary>When true, apply, revert and reset only report what they would change and change nothing.</summary>
    public bool DryRun { get; set; }
}

/// <summary>Everything an action needs while it runs.</summary>
public sealed class TweakContext
{
    private int _restartRequests;

    public TweakContext(PlatformServices platform, SystemProfile system, ILogger log, EngineOptions options, CancellationToken token, Action<string>? output = null)
    {
        Platform = platform;
        System = system;
        Log = log;
        Options = options;
        Token = token;
        Output = output;
    }

    public PlatformServices Platform { get; }

    public IRegistry Registry => Platform.Registry;

    public SystemProfile System { get; }

    public ILogger Log { get; }

    public EngineOptions Options { get; }

    public CancellationToken Token { get; }

    /// <summary>Live output (command output lines).</summary>
    public Action<string>? Output { get; }

    /// <summary>True when an action found out at run time that a reboot is needed (e.g. DISM exit code 3010).</summary>
    public bool RestartRequested => _restartRequests > 0;

    public void RequestRestart() => Interlocked.Increment(ref _restartRequests);

    /// <summary>Runs a command and throws when its exit code is not in <paramref name="okCodes"/>.</summary>
    public async Task<CommandResult> RunCheckedAsync(CommandSpec spec, params int[] okCodes)
    {
        var withOutput = spec.OnOutput is null && Output is not null ? spec with { OnOutput = Output } : spec;
        var result = await Platform.Commands.RunAsync(withOutput, Token).ConfigureAwait(false);
        Token.ThrowIfCancellationRequested();
        var codes = okCodes.Length == 0 ? new[] { 0 } : okCodes;
        if (!codes.Contains(result.ExitCode))
        {
            var detail = result.Combined.Trim();
            if (detail.Length > 600)
            {
                detail = detail[^600..];
            }

            throw new InvalidOperationException($"{spec.Describe()} failed with exit code {result.ExitCode}. {detail}");
        }

        return result;
    }
}

/// <summary>
/// One change made by a tweak. Every action can detect its state, capture the original state,
/// apply the change, restore the captured state and fall back to the Windows default.
/// </summary>
public abstract class TweakAction
{
    /// <summary>First Windows build this action applies to.</summary>
    public int MinBuild { get; init; }

    /// <summary>Last Windows build this action applies to.</summary>
    public int MaxBuild { get; init; } = int.MaxValue;

    /// <summary>When true a failure is logged as a warning and does not fail the whole tweak.</summary>
    public bool BestEffort { get; init; }

    /// <summary>False for follow-up steps (e.g. refreshing a service) that do not decide whether the tweak is applied.</summary>
    public bool CountsForStatus { get; init; } = true;

    /// <summary>Identifies the system setting this action changes (used to share originals between tweaks).</summary>
    public abstract string Signature { get; }

    /// <summary>Short type label (Registry, Service, Task, App, Feature, Power, Command).</summary>
    public abstract string KindLabel { get; }

    /// <summary>Exact description of the change, shown in the expandable card details.</summary>
    public abstract string Describe();

    /// <summary>Description of what revert does.</summary>
    public virtual string DescribeRevert() => "Restores the original state from the backup.";

    public bool AppliesTo(SystemProfile profile) => profile.Build >= MinBuild && profile.Build <= MaxBuild;

    public abstract Task<ActionState> DetectAsync(TweakContext context);

    public abstract Task<ActionSnapshot> CaptureAsync(TweakContext context);

    public abstract Task ApplyAsync(TweakContext context);

    public abstract Task RestoreAsync(TweakContext context, ActionSnapshot snapshot);

    public abstract Task RevertToDefaultAsync(TweakContext context);

    protected ActionSnapshot Snapshot(string summary, JsonObject data) => new() { Signature = Signature, Summary = summary, Data = data };

    /// <summary>Snapshot keys that describe the setting itself (null: every key). Volatile details are left out.</summary>
    protected virtual IReadOnlyList<string>? StateKeys => null;

    /// <summary>True when two snapshots of this action describe the same system state.</summary>
    public virtual bool SameState(ActionSnapshot expected, ActionSnapshot actual) =>
        JsonNode.DeepEquals(Project(expected.Data), Project(actual.Data));

    private JsonObject Project(JsonObject data)
    {
        if (StateKeys is not { } keys)
        {
            return data;
        }

        var result = new JsonObject();
        foreach (var key in keys)
        {
            result[key] = data[key]?.DeepClone();
        }

        return result;
    }
}

/// <summary>Package names that must never be removed.</summary>
public sealed class ProtectedApps
{
    /// <summary>Always protected, cannot be removed from the list by configuration.</summary>
    public static readonly IReadOnlyList<string> Core = new[]
    {
        "Microsoft.WindowsStore",
        "Microsoft.StorePurchaseApp",
        "Microsoft.DesktopAppInstaller",
        "Microsoft.Winget.Source",
        "Microsoft.WindowsCalculator",
        "Microsoft.Windows.Photos",
        "Microsoft.WindowsNotepad",
        "Microsoft.WindowsTerminal",
        "Microsoft.VCLibs*",
        "Microsoft.UI.Xaml*",
        "Microsoft.NET.Native*",
        "Microsoft.WindowsAppRuntime*",
        "MicrosoftCorporationII.WinAppRuntime*",
        "Microsoft.SecHealthUI",
        "Microsoft.Windows.ShellExperienceHost",
        "Microsoft.Windows.StartMenuExperienceHost",
        "MicrosoftWindows.Client.CBS",
        "MicrosoftWindows.Client.Core",
        "Microsoft.Windows.Search",
        "Microsoft.AAD.BrokerPlugin",
        "Microsoft.AccountsControl",
        "Microsoft.Windows.CloudExperienceHost",
        "Microsoft.LockApp",
        "windows.immersivecontrolpanel",
        "Microsoft.Windows.ContentDeliveryManager",
        "Microsoft.Services.Store.Engagement",
        "Microsoft.HEIFImageExtension",
        "Microsoft.HEVCVideoExtension",
        "Microsoft.VP9VideoExtensions",
        "Microsoft.AV1VideoExtension",
        "Microsoft.WebMediaExtensions",
        "Microsoft.WebpImageExtension",
        "Microsoft.RawImageExtension",
        "Microsoft.MPEG2VideoExtension",
        "Microsoft.ApplicationCompatibilityEnhancements",

        // Needed by Game Pass and Xbox PC games: games cannot install, update or start without them.
        "Microsoft.GamingServices",
        "Microsoft.XboxGameCallableUI",
    };

    private readonly List<string> _patterns;

    public ProtectedApps(IEnumerable<string> userPatterns)
    {
        _patterns = Core.Concat(userPatterns.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public IReadOnlyList<string> Patterns => _patterns;

    public bool IsProtected(string packageName) => _patterns.Any(p => Matches(p, packageName));

    /// <summary>Case-insensitive match supporting '*' wildcards.</summary>
    public static bool Matches(string pattern, string value)
    {
        if (!pattern.Contains('*', StringComparison.Ordinal))
        {
            return string.Equals(pattern, value, StringComparison.OrdinalIgnoreCase);
        }

        var regex = "^" + System.Text.RegularExpressions.Regex.Escape(pattern).Replace("\\*", ".*", StringComparison.Ordinal) + "$";
        return System.Text.RegularExpressions.Regex.IsMatch(value, regex, System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    }
}
