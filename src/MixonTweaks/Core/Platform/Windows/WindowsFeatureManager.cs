using System.Management;
using MixonTweaks.Core.Logging;

namespace MixonTweaks.Core.Platform.Windows;

/// <summary>Optional features (WMI Win32_OptionalFeature + DISM) and capabilities (PowerShell + DISM).</summary>
public sealed class WindowsFeatureManager : IOptionalFeatureManager
{
    private readonly ICommandRunner _commands;
    private readonly ILogger _log;
    private readonly SemaphoreSlim _featureLock = new(1, 1);
    private readonly SemaphoreSlim _capabilityLock = new(1, 1);
    private IReadOnlyDictionary<string, FeatureState>? _features;
    private IReadOnlyDictionary<string, FeatureState>? _capabilities;

    public WindowsFeatureManager(ICommandRunner commands, ILogger log)
    {
        _commands = commands;
        _log = log;
    }

    public async Task<IReadOnlyDictionary<string, FeatureState>> GetFeaturesAsync(bool refresh, CancellationToken token)
    {
        await _featureLock.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (_features is not null && !refresh)
            {
                return _features;
            }

            _features = await Task.Run(QueryFeatures, token).ConfigureAwait(false);
            return _features;
        }
        finally
        {
            _featureLock.Release();
        }
    }

    public async Task<IReadOnlyDictionary<string, FeatureState>> GetCapabilitiesAsync(bool refresh, CancellationToken token)
    {
        await _capabilityLock.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (_capabilities is not null && !refresh)
            {
                return _capabilities;
            }

            const string script = "Get-WindowsCapability -Online | ForEach-Object { $_.Name + '|' + $_.State }";
            var result = await _commands.RunAsync(CommandSpec.PowerShell(script, "list Windows capabilities") with { LogOutput = false, Timeout = TimeSpan.FromMinutes(3) }, token).ConfigureAwait(false);
            var map = new Dictionary<string, FeatureState>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in result.StdOut.Split('\n'))
            {
                var parts = line.Trim().Split('|');
                if (parts.Length == 2 && parts[0].Length > 0)
                {
                    map[parts[0]] = parts[1].Equals("Installed", StringComparison.OrdinalIgnoreCase) ? FeatureState.Enabled : FeatureState.Disabled;
                }
            }

            if (result.ExitCode != 0)
            {
                _log.Warn("Windows capabilities could not be listed; capability tweaks show as not available.");
            }

            _capabilities = map;
            return map;
        }
        finally
        {
            _capabilityLock.Release();
        }
    }

    public async Task<int> SetFeatureAsync(string name, bool enable, Action<string>? output, CancellationToken token)
    {
        string[] args = enable
            ? ["/Online", "/Enable-Feature", $"/FeatureName:{name}", "/All", "/NoRestart"]
            : ["/Online", "/Disable-Feature", $"/FeatureName:{name}", "/NoRestart"];
        var result = await _commands.RunAsync(CommandSpec.System32("dism.exe", args) with { OnOutput = output, Timeout = TimeSpan.FromHours(1) }, token).ConfigureAwait(false);
        return result.ExitCode;
    }

    public async Task<int> SetCapabilityAsync(string name, bool install, Action<string>? output, CancellationToken token)
    {
        string[] args = install
            ? ["/Online", "/Add-Capability", $"/CapabilityName:{name}", "/NoRestart"]
            : ["/Online", "/Remove-Capability", $"/CapabilityName:{name}", "/NoRestart"];
        var result = await _commands.RunAsync(CommandSpec.System32("dism.exe", args) with { OnOutput = output, Timeout = TimeSpan.FromHours(1) }, token).ConfigureAwait(false);
        return result.ExitCode;
    }

    private IReadOnlyDictionary<string, FeatureState> QueryFeatures()
    {
        var map = new Dictionary<string, FeatureState>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var searcher = new ManagementObjectSearcher("root\\CIMV2", "SELECT Name, InstallState FROM Win32_OptionalFeature");
            using var results = searcher.Get();
            foreach (var item in results)
            {
                using (item)
                {
                    var name = item["Name"] as string;
                    if (name is null)
                    {
                        continue;
                    }

                    var state = Convert.ToInt32(item["InstallState"] ?? 4, System.Globalization.CultureInfo.InvariantCulture);
                    map[name] = state switch
                    {
                        1 => FeatureState.Enabled,
                        2 => FeatureState.Disabled,
                        _ => FeatureState.Absent,
                    };
                }
            }
        }
        catch (ManagementException ex)
        {
            _log.Warn($"Optional features could not be read through WMI: {ex.Message}");
        }

        return map;
    }
}
