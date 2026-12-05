using MixonTweaks.Core;
using MixonTweaks.Core.Engine;
using MixonTweaks.Core.Logging;
using MixonTweaks.Core.Platform;
using MixonTweaks.Core.Platform.Windows;
using MixonTweaks.Core.Services;
using MixonTweaks.Tweaks;

namespace MixonTweaks.ViewModels;

/// <summary>Every service the user interface uses, created once at startup.</summary>
public sealed class AppServices
{
    public AppServices(DataFolders folders, FileLogger log)
    {
        Folders = folders;
        Log = log;
        Settings = AppSettings.Load(folders.Config, log);

        var registry = new WindowsRegistry();
        var commands = new ProcessCommandRunner(log);
        Platform = new PlatformServices(
            registry,
            new WindowsServiceManager(registry),
            new WindowsTaskScheduler(log),
            commands,
            new WindowsAppxManager(commands, log),
            new WindowsFeatureManager(commands, log),
            new PowercfgPowerManager(commands),
            new SystemHostsFile());
        Profile = SystemProbe.Detect(registry, log);
        Options = new EngineOptions { BackupDirectory = folders.Backups };
        ApplySettingsToEngine();
        Backups = new BackupStore(folders.Backups, log);
        Engine = new TweakEngine(Platform, Backups, TweakCatalog.All, Profile, Options, log);
        Batch = new BatchRunner(Engine, log);
        RestorePoints = new RestorePointService(registry, commands, log);
        Shell = new ShellControl(commands, log);
        Cleanup = new CleanupService(commands, new ShellRecycleBin(), log);
        Repair = new RepairService(commands, Platform.Services, Shell, log);
        Winget = new WingetService(commands, log);
        Network = new NetworkService(commands, Platform.Hosts, log, folders.Backups);
        Startup = new StartupService(registry, log);
        SystemInfo = new WmiSystemInfo(registry, Profile, log);
        Reports = new SystemReports(commands, log, folders.Exports);
        GpuPreferences = new GpuPreferenceService(registry, log);
    }

    public DataFolders Folders { get; }

    public GpuPreferenceService GpuPreferences { get; }

    public FileLogger Log { get; }

    public AppSettings Settings { get; }

    public PlatformServices Platform { get; }

    public SystemProfile Profile { get; }

    public EngineOptions Options { get; }

    public BackupStore Backups { get; }

    public TweakEngine Engine { get; }

    public BatchRunner Batch { get; }

    public RestorePointService RestorePoints { get; }

    public ShellControl Shell { get; }

    public CleanupService Cleanup { get; }

    public RepairService Repair { get; }

    public WingetService Winget { get; }

    public NetworkService Network { get; }

    public StartupService Startup { get; }

    public ISystemInfoSource SystemInfo { get; }

    public SystemReports Reports { get; }

    /// <summary>Copies the user settings that influence tweak behavior into the engine options.</summary>
    public void ApplySettingsToEngine()
    {
        Options.AppxScope = Settings.AppxScope;
        Options.ProtectedApps = new ProtectedApps(Settings.ExtraProtectedApps);
    }
}
