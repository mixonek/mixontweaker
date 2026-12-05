using MixonTweaks.Core.Engine;
using MixonTweaks.Core.Engine.Actions;
using MixonTweaks.Core.Platform;

namespace MixonTweaks.Tweaks;

/// <summary>Fluent builder used by the catalog files to declare tweaks compactly.</summary>
public sealed class TweakBuilder
{
    private readonly List<TweakAction> _actions = new();
    private readonly HashSet<string> _tags = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<TweakCategory> _alsoIn = new();
    private readonly string _id;
    private readonly string _name;
    private readonly string _description;
    private TweakCategory _category;
    private string _group = "General";
    private RiskLevel _risk = RiskLevel.Low;
    private RestartKind _restart = RestartKind.None;
    private int _minBuild;
    private int _maxBuild = int.MaxValue;
    private DeviceScope _device = DeviceScope.Both;
    private EditionRequirement _edition = EditionRequirement.Any;
    private bool _recommended;
    private string? _warning;
    private string? _exclusive;
    private Effectiveness _effectiveness = Effectiveness.Effective;
    private string? _effectNote;
    private RiskLevel? _laptopRisk;
    private string? _laptopWarning;
    private bool _notOnModernStandby;
    private bool _modernStandbyOnly;
    private string? _irreversible;

    public TweakBuilder(string id, string name, string description, TweakCategory category, string group)
    {
        _id = id;
        _name = name;
        _description = description;
        _category = category;
        _group = group;
    }

    public TweakBuilder In(TweakCategory category, string group)
    {
        _category = category;
        _group = group;
        return this;
    }

    public TweakBuilder Medium()
    {
        _risk = RiskLevel.Medium;
        return this;
    }

    public TweakBuilder High()
    {
        _risk = RiskLevel.High;
        return this;
    }

    public TweakBuilder Reboot()
    {
        _restart = RestartKind.Reboot;
        return this;
    }

    public TweakBuilder SignOut()
    {
        _restart = RestartKind.SignOut;
        return this;
    }

    public TweakBuilder Explorer()
    {
        _restart = RestartKind.ExplorerRestart;
        return this;
    }

    public TweakBuilder MinBuild(int build)
    {
        _minBuild = build;
        return this;
    }

    public TweakBuilder Win11(int minBuild = 22000) => MinBuild(minBuild);

    public TweakBuilder Win10Only()
    {
        _maxBuild = 21999;
        return this;
    }

    public TweakBuilder Laptop()
    {
        _device = DeviceScope.LaptopOnly;
        return this;
    }

    public TweakBuilder Desktop()
    {
        _device = DeviceScope.DesktopOnly;
        return this;
    }

    public TweakBuilder NotHome()
    {
        _edition = EditionRequirement.NotHome;
        return this;
    }

    public TweakBuilder EnterpriseOnly()
    {
        _edition = EditionRequirement.EnterpriseOrEducation;
        return this;
    }

    public TweakBuilder Recommended()
    {
        _recommended = true;
        return this;
    }

    public TweakBuilder Tags(params string[] tags)
    {
        foreach (var tag in tags)
        {
            _tags.Add(tag);
        }

        return this;
    }

    public TweakBuilder Warning(string warning)
    {
        _warning = warning;
        return this;
    }

    public TweakBuilder Exclusive(string group)
    {
        _exclusive = group;
        return this;
    }

    public TweakBuilder AlsoIn(params TweakCategory[] categories)
    {
        _alsoIn.AddRange(categories);
        return this;
    }

    /// <summary>Classifies the effect and says what it really does for performance or latency.</summary>
    public TweakBuilder Effect(Effectiveness effectiveness, string note)
    {
        _effectiveness = effectiveness;
        _effectNote = note;
        return this;
    }

    /// <summary>Raises the risk on laptops and adds a laptop warning.</summary>
    public TweakBuilder OnLaptops(RiskLevel risk, string warning)
    {
        _laptopRisk = risk;
        _laptopWarning = warning;
        return this;
    }

    public TweakBuilder NotOnModernStandby()
    {
        _notOnModernStandby = true;
        return this;
    }

    public TweakBuilder ModernStandbyOnly()
    {
        _modernStandbyOnly = true;
        return this;
    }

    public TweakBuilder Irreversible(string reason)
    {
        _irreversible = reason;
        return this;
    }

    // ----- registry -----
    public TweakBuilder Reg(RegHive hive, string path, string name, RegValue value, RegValue? windowsDefault = null, int min = 0, int max = int.MaxValue, bool requireKey = false)
    {
        _actions.Add(new RegistryValueAction(hive, path, name, value, windowsDefault) { MinBuild = min, MaxBuild = max, RequireKeyExists = requireKey });
        return this;
    }

    public TweakBuilder Lm(string path, string name, long value, long? windowsDefault = null, int min = 0, int max = int.MaxValue) =>
        Reg(RegHive.LocalMachine, path, name, RegValue.DWord(value), windowsDefault is null ? null : RegValue.DWord(windowsDefault.Value), min, max);

    public TweakBuilder Cu(string path, string name, long value, long? windowsDefault = null, int min = 0, int max = int.MaxValue) =>
        Reg(RegHive.CurrentUser, path, name, RegValue.DWord(value), windowsDefault is null ? null : RegValue.DWord(windowsDefault.Value), min, max);

    public TweakBuilder LmSz(string path, string name, string value, string? windowsDefault = null, int min = 0, int max = int.MaxValue) =>
        Reg(RegHive.LocalMachine, path, name, RegValue.Sz(value), windowsDefault is null ? null : RegValue.Sz(windowsDefault), min, max);

    public TweakBuilder CuSz(string path, string name, string value, string? windowsDefault = null, int min = 0, int max = int.MaxValue) =>
        Reg(RegHive.CurrentUser, path, name, RegValue.Sz(value), windowsDefault is null ? null : RegValue.Sz(windowsDefault), min, max);

    public TweakBuilder DelValue(RegHive hive, string path, string name, RegValue? windowsDefault = null, int min = 0, int max = int.MaxValue)
    {
        _actions.Add(new RegistryDeleteValueAction(hive, path, name, windowsDefault) { MinBuild = min, MaxBuild = max });
        return this;
    }

    public TweakBuilder DelKey(RegHive hive, string path, int min = 0, int max = int.MaxValue, bool countsForStatus = true)
    {
        _actions.Add(new RegistryDeleteKeyAction(hive, path) { MinBuild = min, MaxBuild = max, CountsForStatus = countsForStatus });
        return this;
    }

    public TweakBuilder EachSubkey(RegHive hive, string basePath, string name, RegValue value, string? prefix = null)
    {
        _actions.Add(new RegistryEachSubkeyAction(hive, basePath, name, value, prefix));
        return this;
    }

    // ----- services / tasks -----
    public TweakBuilder Service(string name, ServiceStartMode target, ServiceStartMode windowsDefault)
    {
        _actions.Add(new ServiceStartAction(name, target, windowsDefault));
        return this;
    }

    public TweakBuilder Task(string path, bool enable = false)
    {
        _actions.Add(new ScheduledTaskAction(path, enable) { BestEffort = true });
        return this;
    }

    // ----- apps / features -----
    public TweakBuilder Appx(string packageName, string? storeProductId, bool contains = false)
    {
        _actions.Add(new AppxRemoveAction(packageName, storeProductId, contains));
        return this;
    }

    public TweakBuilder Feature(string name, bool enable, int min = 0, int max = int.MaxValue)
    {
        _actions.Add(new OptionalFeatureAction(name, enable) { MinBuild = min, MaxBuild = max });
        return this;
    }

    public TweakBuilder Capability(string name, bool install)
    {
        _actions.Add(new CapabilityAction(name, install));
        return this;
    }

    // ----- power -----
    public TweakBuilder Power(string label, Guid subgroup, Guid setting, uint? ac, uint? dc, uint? defaultAc, uint? defaultDc)
    {
        _actions.Add(new PowerSettingAction(label, subgroup, setting, ac, dc, defaultAc, defaultDc));
        return this;
    }

    public TweakBuilder Plan(string name, Guid source, Guid id)
    {
        _actions.Add(new PowerPlanAction(name, source, id));
        return this;
    }

    // ----- other -----
    public TweakBuilder Hosts(IReadOnlyList<string> domains)
    {
        _actions.Add(new HostsBlockAction(domains));
        return this;
    }

    public TweakBuilder Action(TweakAction action)
    {
        _actions.Add(action);
        return this;
    }

    public TweakDefinition Build() => new()
    {
        Id = _id,
        Name = _name,
        Description = _description,
        Category = _category,
        Group = _group,
        Risk = _risk,
        Restart = _restart,
        MinBuild = _minBuild,
        MaxBuild = _maxBuild,
        Device = _device,
        Edition = _edition,
        Recommended = _recommended,
        Warning = _warning,
        ExclusiveGroup = _exclusive,
        Effectiveness = _effectiveness,
        EffectNote = _effectNote,
        LaptopRisk = _laptopRisk,
        LaptopWarning = _laptopWarning,
        NotOnModernStandby = _notOnModernStandby,
        ModernStandbyOnly = _modernStandbyOnly,
        Irreversible = _irreversible,
        Tags = new HashSet<string>(_tags, StringComparer.OrdinalIgnoreCase),
        AlsoIn = _alsoIn.ToList(),
        Actions = _actions.ToList(),
    };
}

/// <summary>Base class for catalog files: keeps a list of builders and the current group.</summary>
public abstract class CatalogSection
{
    private readonly List<TweakBuilder> _builders = new();
    private string _group = "General";

    protected abstract TweakCategory Category { get; }

    protected void Group(string group) => _group = group;

    protected TweakBuilder T(string id, string name, string description)
    {
        var builder = new TweakBuilder(id, name, description, Category, _group);
        _builders.Add(builder);
        return builder;
    }

    protected abstract void Define();

    public IReadOnlyList<TweakDefinition> Build()
    {
        _builders.Clear();
        Define();
        return _builders.Select(b => b.Build()).ToList();
    }
}

/// <summary>Preset tags used by built-in presets.</summary>
public static class PresetTags
{
    public const string Minimal = "minimal";
    public const string Standard = "standard";

    /// <summary>Competitive (lowest latency): changes that measurably lower input lag or stutter.</summary>
    public const string Competitive = "competitive";

    /// <summary>Laptop Balanced: low-risk changes that help games on laptops without touching power plans.</summary>
    public const string LaptopBalanced = "laptop-balanced";

    public const string Battery = "battery";
    public const string Privacy = "privacy";
    public const string Debloat = "debloat";

    public const string ServiceSafe = "svc-safe";
    public const string ServiceGaming = "svc-gaming";
    public const string ServiceAggressive = "svc-aggressive";

    public const string AppGaming = "app-gaming";
    public const string AppOem = "app-oem";
}

/// <summary>Frequently used registry paths.</summary>
public static class Paths
{
    public const string Advanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    public const string Explorer = @"Software\Microsoft\Windows\CurrentVersion\Explorer";
    public const string Cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
    public const string PolicySystem = @"SOFTWARE\Policies\Microsoft\Windows\System";
    public const string DataCollection = @"SOFTWARE\Policies\Microsoft\Windows\DataCollection";
    public const string DataCollectionCv = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection";
    public const string CloudContent = @"SOFTWARE\Policies\Microsoft\Windows\CloudContent";
    public const string WindowsAi = @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI";
    public const string Edge = @"SOFTWARE\Policies\Microsoft\Edge";
    public const string SearchPolicy = @"SOFTWARE\Policies\Microsoft\Windows\Windows Search";
    public const string ExplorerPolicy = @"Software\Policies\Microsoft\Windows\Explorer";
    public const string ExplorerPolicyCv = @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer";
    public const string ConsentStore = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore";
    public const string WindowsUpdate = @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate";
    public const string AutoUpdate = @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU";
    public const string UpdateUx = @"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings";
    public const string Search = @"Software\Microsoft\Windows\CurrentVersion\Search";
    public const string SearchSettings = @"Software\Microsoft\Windows\CurrentVersion\SearchSettings";
    public const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    public const string Desktop = @"Control Panel\Desktop";
    public const string GameConfigStore = @"System\GameConfigStore";
    public const string Services = @"SYSTEM\CurrentControlSet\Services";
    public const string Tcpip6 = @"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters";
    public const string Multimedia = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
    public const string SessionPower = @"SYSTEM\CurrentControlSet\Control\Session Manager\Power";
    public const string FileSystem = @"SYSTEM\CurrentControlSet\Control\FileSystem";
    public const string ClsidCu = @"Software\Classes\CLSID";
    public const string MyComputerNs = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\MyComputer\NameSpace";
}
