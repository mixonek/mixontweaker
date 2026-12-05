using MixonTweaks.Core.Engine;
using MixonTweaks.Core.Logging;
using MixonTweaks.Core.Platform;

namespace MixonTweaks.Tests;

/// <summary>Case-insensitive in-memory registry.</summary>
public sealed class InMemoryRegistry : IRegistry
{
    private readonly Dictionary<string, Dictionary<string, RegValue>> _keys = new(StringComparer.OrdinalIgnoreCase);

    public int Writes { get; private set; }

    /// <summary>Keys for which writes throw (simulates access denied).</summary>
    public HashSet<string> Locked { get; } = new(StringComparer.OrdinalIgnoreCase);

    private static string K(RegHive hive, string path) => $"{hive}\\{path.Trim('\\')}";

    public bool IsEmpty => _keys.Count == 0;

    public string Dump() => string.Join("; ", _keys.Select(k => $"{k.Key}[{string.Join(",", k.Value.Keys)}]"));

    public bool KeyExists(RegHive hive, string path) => _keys.ContainsKey(K(hive, path));

    public RegValue? GetValue(RegHive hive, string path, string name) =>
        _keys.TryGetValue(K(hive, path), out var values) && values.TryGetValue(name, out var v) ? v : null;

    public void SetValue(RegHive hive, string path, string name, RegValue value)
    {
        if (Locked.Contains(K(hive, path)))
        {
            throw new UnauthorizedAccessException($"Access to {path} is denied.");
        }

        CreateKey(hive, path);
        _keys[K(hive, path)][name] = value;
        Writes++;
    }

    public bool DeleteValue(RegHive hive, string path, string name)
    {
        Writes++;
        return _keys.TryGetValue(K(hive, path), out var values) && values.Remove(name);
    }

    public void CreateKey(RegHive hive, string path)
    {
        var parts = path.Trim('\\').Split('\\');
        for (var i = 1; i <= parts.Length; i++)
        {
            var key = K(hive, string.Join('\\', parts.Take(i)));
            if (!_keys.ContainsKey(key))
            {
                _keys[key] = new Dictionary<string, RegValue>(StringComparer.OrdinalIgnoreCase);
            }
        }
    }

    public void DeleteKeyTree(RegHive hive, string path)
    {
        var prefix = K(hive, path);
        foreach (var key in _keys.Keys.Where(k => k.Equals(prefix, StringComparison.OrdinalIgnoreCase) || k.StartsWith(prefix + "\\", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            _keys.Remove(key);
        }
    }

    public IReadOnlyList<string> GetSubKeyNames(RegHive hive, string path)
    {
        var prefix = K(hive, path) + "\\";
        return _keys.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .Select(k => k[prefix.Length..])
            .Where(rest => !rest.Contains('\\'))
            .ToList();
    }

    public IReadOnlyList<string> GetValueNames(RegHive hive, string path) =>
        _keys.TryGetValue(K(hive, path), out var values) ? values.Keys.ToList() : new List<string>();
}

public sealed class FakeServiceManager : IServiceManager
{
    public Dictionary<string, ServiceStartMode> Modes { get; } = new(StringComparer.OrdinalIgnoreCase);

    public HashSet<string> Running { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool Exists(string name) => Modes.ContainsKey(name);

    public ServiceStartMode? GetStartMode(string name) => Modes.TryGetValue(name, out var m) ? m : null;

    public void SetStartMode(string name, ServiceStartMode mode)
    {
        if (!Modes.ContainsKey(name))
        {
            throw new InvalidOperationException("missing");
        }

        Modes[name] = mode;
    }

    public bool IsRunning(string name) => Running.Contains(name);

    public Task StopAsync(string name, CancellationToken token)
    {
        Running.Remove(name);
        return Task.CompletedTask;
    }

    public Task StartAsync(string name, CancellationToken token)
    {
        Running.Add(name);
        return Task.CompletedTask;
    }
}

public sealed class FakeTaskScheduler : ITaskSchedulerService
{
    public Dictionary<string, ScheduledTaskState> Tasks { get; } = new(StringComparer.OrdinalIgnoreCase);

    public HashSet<string> Protected { get; } = new(StringComparer.OrdinalIgnoreCase);

    public ScheduledTaskState? GetState(string taskPath) => Tasks.TryGetValue(taskPath, out var s) ? s : null;

    public void SetEnabled(string taskPath, bool enabled)
    {
        if (Protected.Contains(taskPath))
        {
            throw new UnauthorizedAccessException("Access is denied.");
        }

        Tasks[taskPath] = enabled ? ScheduledTaskState.Enabled : ScheduledTaskState.Disabled;
    }
}

public sealed class FakeCommandRunner : ICommandRunner
{
    public List<CommandSpec> Calls { get; } = new();

    public Func<CommandSpec, CommandResult>? Handler { get; set; }

    public Task<CommandResult> RunAsync(CommandSpec spec, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Calls.Add(spec);
        return Task.FromResult(Handler?.Invoke(spec) ?? new CommandResult(0, string.Empty, string.Empty, false, false, TimeSpan.Zero));
    }
}

public sealed class FakeAppxManager : IAppxManager
{
    public List<AppxPackageInfo> Installed { get; } = new();

    public List<ProvisionedPackageInfo> Provisioned { get; } = new();

    /// <summary>Packages that are still staged after removal (re-register works).</summary>
    public Dictionary<string, AppxPackageInfo> Staged { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<string> StoreInstalls { get; } = new();

    public List<string> OpenedStorePages { get; } = new();

    public bool StoreWorks { get; set; } = true;

    public Task<AppxInventory> GetInventoryAsync(bool refresh, CancellationToken token) =>
        Task.FromResult(new AppxInventory(Installed.ToList(), Provisioned.ToList()));

    public Task RemoveAsync(IReadOnlyList<string> packageFullNames, IReadOnlyList<string> provisionedNames, AppxRemovalScope scope, CancellationToken token)
    {
        foreach (var full in packageFullNames)
        {
            var package = Installed.First(p => p.PackageFullName == full);
            Installed.Remove(package);
            Staged[package.PackageFamilyName] = package;
        }

        Provisioned.RemoveAll(p => provisionedNames.Contains(p.PackageName));
        return Task.CompletedTask;
    }

    public Task<bool> TryRegisterAsync(string packageFamilyName, CancellationToken token)
    {
        if (Staged.Remove(packageFamilyName, out var package))
        {
            Installed.Add(package);
            return Task.FromResult(true);
        }

        return Task.FromResult(false);
    }

    public Task<bool> TryInstallFromStoreAsync(string storeProductId, CancellationToken token)
    {
        StoreInstalls.Add(storeProductId);
        return Task.FromResult(StoreWorks);
    }

    public void OpenStorePage(string packageFamilyName) => OpenedStorePages.Add(packageFamilyName);
}

public sealed class FakeFeatureManager : IOptionalFeatureManager
{
    public Dictionary<string, FeatureState> Features { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, FeatureState> Capabilities { get; } = new(StringComparer.OrdinalIgnoreCase);

    public int NextExitCode { get; set; }

    public Task<IReadOnlyDictionary<string, FeatureState>> GetFeaturesAsync(bool refresh, CancellationToken token) =>
        Task.FromResult<IReadOnlyDictionary<string, FeatureState>>(new Dictionary<string, FeatureState>(Features, StringComparer.OrdinalIgnoreCase));

    public Task<IReadOnlyDictionary<string, FeatureState>> GetCapabilitiesAsync(bool refresh, CancellationToken token) =>
        Task.FromResult<IReadOnlyDictionary<string, FeatureState>>(new Dictionary<string, FeatureState>(Capabilities, StringComparer.OrdinalIgnoreCase));

    public Task<int> SetFeatureAsync(string name, bool enable, Action<string>? output, CancellationToken token)
    {
        output?.Invoke($"DISM {name} {enable}");
        if (NextExitCode is 0 or 3010)
        {
            Features[name] = enable ? FeatureState.Enabled : FeatureState.Disabled;
        }

        return Task.FromResult(NextExitCode);
    }

    public Task<int> SetCapabilityAsync(string name, bool install, Action<string>? output, CancellationToken token)
    {
        Capabilities[name] = install ? FeatureState.Enabled : FeatureState.Disabled;
        return Task.FromResult(0);
    }
}

public sealed class FakePowerManager : IPowerManager
{
    public Dictionary<Guid, string> Schemes { get; } = new() { [Core.Engine.Actions.PowerGuids.Balanced] = "Balanced" };

    public Guid Active { get; set; } = Core.Engine.Actions.PowerGuids.Balanced;

    public Dictionary<(Guid, Guid, bool), uint> Values { get; } = new();

    public Task<IReadOnlyList<PowerScheme>> ListSchemesAsync(CancellationToken token) =>
        Task.FromResult<IReadOnlyList<PowerScheme>>(Schemes.Select(s => new PowerScheme(s.Key, s.Value, s.Key == Active)).ToList());

    public Task<Guid?> GetActiveSchemeAsync(CancellationToken token) => Task.FromResult<Guid?>(Active);

    public Task SetActiveSchemeAsync(Guid scheme, CancellationToken token)
    {
        if (!Schemes.ContainsKey(scheme))
        {
            throw new InvalidOperationException("no scheme");
        }

        Active = scheme;
        return Task.CompletedTask;
    }

    public Task DuplicateSchemeAsync(Guid source, Guid newId, string name, CancellationToken token)
    {
        Schemes[newId] = name;
        return Task.CompletedTask;
    }

    public Task DeleteSchemeAsync(Guid scheme, CancellationToken token)
    {
        Schemes.Remove(scheme);
        return Task.CompletedTask;
    }

    public Task<PowerValues> GetValueAsync(Guid scheme, Guid subgroup, Guid setting, CancellationToken token)
    {
        uint? ac = Values.TryGetValue((scheme, setting, true), out var a) ? a : 0;
        uint? dc = Values.TryGetValue((scheme, setting, false), out var d) ? d : 0;
        return Task.FromResult(new PowerValues(ac, dc));
    }

    public Task SetValueAsync(Guid scheme, Guid subgroup, Guid setting, bool ac, uint value, CancellationToken token)
    {
        Values[(scheme, setting, ac)] = value;
        return Task.CompletedTask;
    }
}

public sealed class FakeHostsFile : IHostsFile
{
    public string Content { get; set; } = "# Copyright (c) Microsoft Corp.\r\n127.0.0.1 localhost\r\n";

    public string Path => "hosts";

    public string Read() => Content;

    public void Write(string content) => Content = content;
}

/// <summary>Typical devices for tests.</summary>
public static class DeviceProfiles
{
    public static SystemProfile Desktop11 { get; } = new(26100, 2000, "24H2", "Professional", false) { PortableChassis = false };

    public static SystemProfile Desktop10 { get; } = new(19045, 5000, "22H2", "Core", false) { PortableChassis = false };

    /// <summary>A Windows 11 laptop with Modern Standby (S0) and hybrid graphics.</summary>
    public static SystemProfile Laptop11 { get; } = new(26100, 2000, "24H2", "Core", true)
    {
        PortableChassis = true,
        IsModernStandby = true,
        Gpus = new[] { "Intel(R) UHD Graphics", "NVIDIA GeForce RTX 4060 Laptop GPU" },
    };

    /// <summary>A Windows 10 laptop with classic S3 sleep.</summary>
    public static SystemProfile Laptop10 { get; } = new(19045, 5000, "22H2", "Core", true) { PortableChassis = true };

    /// <summary>A desktop with a UPS battery: the chassis type decides, not the battery.</summary>
    public static SystemProfile DesktopWithUps { get; } = new(22631, 4000, "23H2", "Professional", true) { PortableChassis = false, IsModernStandby = true };
}

/// <summary>Builds an engine wired to fakes and a temporary backup folder.</summary>
public sealed class TestRig : IDisposable
{
    public TestRig(IReadOnlyList<TweakDefinition> catalog, SystemProfile? profile = null)
    {
        Directory.CreateDirectory(Root);
        Platform = new PlatformServices(Registry, Services, Tasks, Commands, Appx, Features, Power, Hosts);
        Backups = new BackupStore(System.IO.Path.Combine(Root, "Backups"), Log);
        Options = new EngineOptions { ProtectedApps = new ProtectedApps(Array.Empty<string>()), BackupDirectory = System.IO.Path.Combine(Root, "Backups") };
        Profile = profile ?? new SystemProfile(22631, 4000, "23H2", "Professional", false);
        Engine = new TweakEngine(Platform, Backups, catalog, Profile, Options, Log);
    }

    public string Root { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mixontweaks-tests", Guid.NewGuid().ToString("N"));

    public InMemoryRegistry Registry { get; } = new();

    public FakeServiceManager Services { get; } = new();

    public FakeTaskScheduler Tasks { get; } = new();

    public FakeCommandRunner Commands { get; } = new();

    public FakeAppxManager Appx { get; } = new();

    public FakeFeatureManager Features { get; } = new();

    public FakePowerManager Power { get; } = new();

    public FakeHostsFile Hosts { get; } = new();

    public MemoryLogger Log { get; } = new();

    public PlatformServices Platform { get; }

    public BackupStore Backups { get; }

    public EngineOptions Options { get; }

    public SystemProfile Profile { get; }

    public TweakEngine Engine { get; }

    public TweakContext Context() => Engine.CreateContext(CancellationToken.None, null);

    public BatchRunner Batch() => new(Engine, Log);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, true);
        }
        catch (IOException)
        {
            // Temporary folder cleanup is best effort.
        }
    }
}

public sealed class FakeRecycleBin : MixonTweaks.Core.Services.IRecycleBin
{
    public long Size { get; set; }

    public long QuerySize() => Size;

    public void Empty() => Size = 0;
}
