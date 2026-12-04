using System.Text;

namespace MixonTweaks.Core.Platform;

/// <summary>Service startup types.</summary>
public enum ServiceStartMode
{
    Boot,
    System,
    Automatic,
    AutomaticDelayed,
    Manual,
    Disabled,
}

/// <summary>Windows service control.</summary>
public interface IServiceManager
{
    bool Exists(string name);

    ServiceStartMode? GetStartMode(string name);

    void SetStartMode(string name, ServiceStartMode mode);

    bool IsRunning(string name);

    Task StopAsync(string name, CancellationToken token);

    Task StartAsync(string name, CancellationToken token);
}

/// <summary>Enabled state of a scheduled task.</summary>
public enum ScheduledTaskState
{
    Enabled,
    Disabled,
}

/// <summary>Task Scheduler access. Paths look like \Microsoft\Windows\Folder\TaskName.</summary>
public interface ITaskSchedulerService
{
    /// <summary>Returns null when the task does not exist.</summary>
    ScheduledTaskState? GetState(string taskPath);

    void SetEnabled(string taskPath, bool enabled);
}

/// <summary>Result of a finished process.</summary>
public sealed record CommandResult(int ExitCode, string StdOut, string StdErr, bool Cancelled, bool TimedOut, TimeSpan Duration)
{
    public string Combined => string.IsNullOrWhiteSpace(StdErr) ? StdOut : $"{StdOut}{Environment.NewLine}{StdErr}";
}

/// <summary>Describes a process to run.</summary>
public sealed record CommandSpec(string FileName, string Arguments)
{
    /// <summary>Encoding of the process output. Null means the console OEM code page.</summary>
    public Encoding? OutputEncoding { get; init; }

    /// <summary>Receives every output line while the process runs (live output panels).</summary>
    public Action<string>? OnOutput { get; init; }

    public TimeSpan? Timeout { get; init; }

    /// <summary>Text shown in the log instead of the raw command line (e.g. for long PowerShell scripts).</summary>
    public string? DisplayName { get; init; }

    /// <summary>When false the output is not copied into the log (still returned).</summary>
    public bool LogOutput { get; init; } = true;

    public string Describe() => DisplayName ?? $"{Path.GetFileName(FileName)} {Arguments}".Trim();

    /// <summary>Path of Windows PowerShell 5.1.</summary>
    public static string PowerShellPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");

    /// <summary>Builds a PowerShell invocation of <paramref name="script"/> with UTF-8 output.</summary>
    public static CommandSpec PowerShell(string script, string displayName)
    {
        var full = "$ProgressPreference='SilentlyContinue';[Console]::OutputEncoding=[System.Text.Encoding]::UTF8;" + script;
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(full));
        return new CommandSpec(PowerShellPath, $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {encoded}")
        {
            OutputEncoding = new UTF8Encoding(false),
            DisplayName = $"PowerShell: {displayName}",
        };
    }

    /// <summary>Builds a call to a program in System32.</summary>
    public static CommandSpec System32(string exe, string arguments) =>
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), exe), arguments);

    /// <summary>Quotes a value for use inside a single-quoted PowerShell string.</summary>
    public static string PsQuote(string value) => "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";
}

/// <summary>Runs external processes (PowerShell, DISM, powercfg, winget, ...).</summary>
public interface ICommandRunner
{
    Task<CommandResult> RunAsync(CommandSpec spec, CancellationToken token);
}

/// <summary>An installed Appx package.</summary>
public sealed record AppxPackageInfo(string Name, string PackageFullName, string PackageFamilyName, string? InstallLocation, bool NonRemovable);

/// <summary>A provisioned (installed for new users) Appx package.</summary>
public sealed record ProvisionedPackageInfo(string DisplayName, string PackageName);

/// <summary>Snapshot of installed and provisioned packages.</summary>
public sealed record AppxInventory(IReadOnlyList<AppxPackageInfo> Installed, IReadOnlyList<ProvisionedPackageInfo> Provisioned)
{
    public static AppxInventory Empty { get; } = new(Array.Empty<AppxPackageInfo>(), Array.Empty<ProvisionedPackageInfo>());
}

/// <summary>Which users an app is removed for.</summary>
public enum AppxRemovalScope
{
    CurrentUser,
    AllUsers,
}

/// <summary>Appx (Microsoft Store app) management.</summary>
public interface IAppxManager
{
    Task<AppxInventory> GetInventoryAsync(bool refresh, CancellationToken token);

    /// <summary>Removes the exact package full names and the provisioned package names.</summary>
    Task RemoveAsync(IReadOnlyList<string> packageFullNames, IReadOnlyList<string> provisionedNames, AppxRemovalScope scope, CancellationToken token);

    /// <summary>Re-registers a package that is still staged on the system.</summary>
    Task<bool> TryRegisterAsync(string packageFamilyName, CancellationToken token);

    /// <summary>Installs a Store app through winget (msstore source).</summary>
    Task<bool> TryInstallFromStoreAsync(string storeProductId, CancellationToken token);

    /// <summary>Opens the Microsoft Store page of a package family.</summary>
    void OpenStorePage(string packageFamilyName);
}

/// <summary>State of an optional feature or capability.</summary>
public enum FeatureState
{
    Enabled,
    Disabled,
    Absent,
}

/// <summary>Windows optional features (DISM) and capabilities.</summary>
public interface IOptionalFeatureManager
{
    Task<IReadOnlyDictionary<string, FeatureState>> GetFeaturesAsync(bool refresh, CancellationToken token);

    Task<IReadOnlyDictionary<string, FeatureState>> GetCapabilitiesAsync(bool refresh, CancellationToken token);

    /// <summary>Enables or disables a feature. Returns the DISM exit code (0 or 3010 = success).</summary>
    Task<int> SetFeatureAsync(string name, bool enable, Action<string>? output, CancellationToken token);

    /// <summary>Adds or removes a capability. Returns the DISM exit code.</summary>
    Task<int> SetCapabilityAsync(string name, bool install, Action<string>? output, CancellationToken token);
}

/// <summary>AC/DC values of a power setting (null when unknown).</summary>
public readonly record struct PowerValues(uint? Ac, uint? Dc);

/// <summary>A power plan.</summary>
public sealed record PowerScheme(Guid Id, string Name, bool IsActive);

/// <summary>Power plan and power setting access (powercfg).</summary>
public interface IPowerManager
{
    Task<IReadOnlyList<PowerScheme>> ListSchemesAsync(CancellationToken token);

    Task<Guid?> GetActiveSchemeAsync(CancellationToken token);

    Task SetActiveSchemeAsync(Guid scheme, CancellationToken token);

    Task DuplicateSchemeAsync(Guid source, Guid newId, string name, CancellationToken token);

    Task DeleteSchemeAsync(Guid scheme, CancellationToken token);

    Task<PowerValues> GetValueAsync(Guid scheme, Guid subgroup, Guid setting, CancellationToken token);

    Task SetValueAsync(Guid scheme, Guid subgroup, Guid setting, bool ac, uint value, CancellationToken token);
}

/// <summary>Access to the hosts file.</summary>
public interface IHostsFile
{
    string Path { get; }

    string Read();

    void Write(string content);
}

/// <summary>Information about the running Windows installation and device.</summary>
public sealed record SystemProfile(int Build, int Ubr, string DisplayVersion, string EditionId, bool HasBattery)
{
    public bool IsWindows11 => Build >= 22000;

    public string WindowsName => IsWindows11 ? "Windows 11" : "Windows 10";

    public bool IsHome => EditionId.StartsWith("Core", StringComparison.OrdinalIgnoreCase);

    public bool IsEnterpriseOrEducation =>
        EditionId.Contains("Enterprise", StringComparison.OrdinalIgnoreCase) ||
        EditionId.Contains("Education", StringComparison.OrdinalIgnoreCase);

    public string Describe() => $"{WindowsName} {DisplayVersion} (build {Build}.{Ubr}, {EditionId}){(HasBattery ? ", battery detected" : string.Empty)}";
}

/// <summary>All platform services used by tweaks.</summary>
public sealed record PlatformServices(
    IRegistry Registry,
    IServiceManager Services,
    ITaskSchedulerService Tasks,
    ICommandRunner Commands,
    IAppxManager Appx,
    IOptionalFeatureManager Features,
    IPowerManager Power,
    IHostsFile Hosts);
