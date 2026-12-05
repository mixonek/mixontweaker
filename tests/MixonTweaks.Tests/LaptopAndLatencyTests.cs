using MixonTweaks.Core.Engine;
using MixonTweaks.Core.Engine.Actions;
using MixonTweaks.Core.Logging;
using MixonTweaks.Core.Platform;
using MixonTweaks.Core.Services;
using MixonTweaks.Tweaks;
using Xunit;

namespace MixonTweaks.Tests;

/// <summary>Laptop and Modern Standby rules, preset contents, the Latency &amp; Timing page and the GPU preference tool.</summary>
public sealed class LaptopAndLatencyTests
{
    private static IReadOnlyList<TweakDefinition> Catalog => TweakCatalog.All;

    private static readonly SystemProfile[] Profiles =
    {
        DeviceProfiles.Desktop11,
        DeviceProfiles.Desktop10,
        DeviceProfiles.Laptop11,
        DeviceProfiles.Laptop10,
        DeviceProfiles.DesktopWithUps,
    };

    /// <summary>Services a laptop or 2-in-1 needs for Wi-Fi, Bluetooth, sensors, touch, pen, Windows Hello and brightness.</summary>
    private static readonly HashSet<string> LaptopCriticalServices = new(StringComparer.OrdinalIgnoreCase)
    {
        "WlanSvc", "bthserv", "BthAvctpSvc", "BTAGService", "SensorService", "SensrSvc", "SensorDataService",
        "TabletInputService", "TextInputManagementService", "WbioSrvc", "NgcSvc", "NgcCtnrSvc", "hidserv",
        "DisplayEnhancementService", "DeviceAssociationService", "Power", "BatteryService",
    };

    private static TweakDefinition Tweak(string id) => Catalog.Single(t => t.Id == id);

    [Fact]
    public void TheChassisDecidesWhetherAPcIsALaptop()
    {
        Assert.True(DeviceProfiles.Laptop11.IsLaptop);
        Assert.True(DeviceProfiles.Laptop10.IsLaptop);
        Assert.False(DeviceProfiles.Desktop11.IsLaptop);
        Assert.False(DeviceProfiles.DesktopWithUps.IsLaptop);
        Assert.True(new SystemProfile(22631, 1, "23H2", "Core", true).IsLaptop);
        Assert.False(new SystemProfile(22631, 1, "23H2", "Core", false).IsLaptop);
        Assert.True(DeviceProfiles.Laptop11.IsHybridGraphics);
        Assert.False((DeviceProfiles.Desktop11 with { Gpus = new[] { "NVIDIA GeForce RTX 4070" } }).IsHybridGraphics);
        Assert.True((DeviceProfiles.Desktop11 with { Gpus = new[] { "AMD Radeon(TM) Graphics", "AMD Radeon RX 7600S" } }).IsHybridGraphics);
        Assert.Equal("NVIDIA", SystemProfile.GpuVendor("NVIDIA GeForce RTX 4060 Laptop GPU"));
        Assert.Null(SystemProfile.GpuVendor("Microsoft Basic Display Adapter"));
    }

    [Theory]
    [InlineData("perf.plan-high")]
    [InlineData("perf.plan-ultimate")]
    [InlineData("perf.hibernation-off")]
    [InlineData("svc.bluetooth")]
    [InlineData("svc.semgr")]
    public void TweaksThatHurtLaptopsAreNotOfferedOnLaptops(string id)
    {
        using var laptop = new TestRig(Catalog, DeviceProfiles.Laptop11);
        using var laptop10 = new TestRig(Catalog, DeviceProfiles.Laptop10);
        Assert.NotNull(laptop.Engine.AvailabilityProblem(Tweak(id)));
        Assert.NotNull(laptop10.Engine.AvailabilityProblem(Tweak(id)));
    }

    [Fact]
    public void ClassicPowerPlansAreHiddenOnModernStandbyAndS3OverrideNeedsModernStandby()
    {
        using var desktop = new TestRig(Catalog, DeviceProfiles.Desktop11);
        using var standbyDesktop = new TestRig(Catalog, DeviceProfiles.DesktopWithUps);
        using var laptop = new TestRig(Catalog, DeviceProfiles.Laptop11);
        using var laptop10 = new TestRig(Catalog, DeviceProfiles.Laptop10);

        Assert.Null(desktop.Engine.AvailabilityProblem(Tweak("perf.plan-high")));
        Assert.Contains("Modern Standby", standbyDesktop.Engine.AvailabilityProblem(Tweak("perf.plan-high")), StringComparison.Ordinal);
        Assert.Null(laptop.Engine.AvailabilityProblem(Tweak("laptop.s3-sleep")));
        Assert.NotNull(laptop10.Engine.AvailabilityProblem(Tweak("laptop.s3-sleep")));

        // Every power plan is desktop-only and hidden on Modern Standby.
        Assert.All(Catalog.Where(t => t.Actions.Any(a => a is PowerPlanAction)), t =>
        {
            Assert.Equal(DeviceScope.DesktopOnly, t.Device);
            Assert.True(t.NotOnModernStandby, t.Id);
        });
    }

    [Fact]
    public async Task ATweakAppliedBeforeItBecameDesktopOnlyCanStillBeRevertedOnALaptop()
    {
        var tweak = Tweak("svc.semgr");
        using var rig = new TestRig(Catalog, DeviceProfiles.Desktop11);
        rig.Services.Modes["SEMgrSvc"] = ServiceStartMode.Manual;
        Assert.Equal(OperationOutcome.Succeeded, (await rig.Engine.ApplyAsync(tweak, default)).Outcome);
        Assert.Equal(ServiceStartMode.Disabled, rig.Services.Modes["SEMgrSvc"]);

        // The same machine, now recognised as a laptop (or a newer build with the laptop rule).
        var laptopEngine = new TweakEngine(rig.Platform, rig.Backups, Catalog, DeviceProfiles.Laptop11, rig.Options, rig.Log);
        var status = await laptopEngine.DetectAsync(tweak, default);
        Assert.Equal(TweakStatusKind.Applied, status.Kind);
        Assert.Contains("Not recommended on this PC", status.Detail, StringComparison.Ordinal);
        Assert.Equal(OperationOutcome.Skipped, (await laptopEngine.ApplyAsync(tweak, default)).Outcome);

        var revert = await laptopEngine.RevertAsync(tweak, default);
        Assert.Equal(OperationOutcome.Succeeded, revert.Outcome);
        Assert.Equal(ServiceStartMode.Manual, rig.Services.Modes["SEMgrSvc"]);
        Assert.Equal(TweakStatusKind.NotAvailable, (await laptopEngine.DetectAsync(tweak, default)).Kind);
    }

    [Fact]
    public void LaptopHardwareServicesAreNeverDisabledOnLaptops()
    {
        var offenders = Catalog
            .Where(t => t.Device != DeviceScope.DesktopOnly)
            .Where(t => t.Actions.OfType<ServiceStartAction>().Any(a => a.Target == ServiceStartMode.Disabled && LaptopCriticalServices.Contains(a.ServiceName)))
            .Select(t => t.Id)
            .ToList();
        Assert.Empty(offenders);
    }

    [Fact]
    public void PowerManagementIsNeverTurnedOffOnBatteryWithoutAHighRiskWarning()
    {
        foreach (var tweak in Catalog)
        {
            foreach (var power in tweak.Actions.OfType<PowerSettingAction>())
            {
                var disablesSaving =
                    (power.Setting == PowerGuids.UsbSelectiveSuspend && power.Dc == 0)
                    || (power.Subgroup == PerformanceTweaks.SubPciExpress && power.Dc == 0);
                if (disablesSaving)
                {
                    Assert.True(tweak.RiskFor(DeviceProfiles.Laptop11) == RiskLevel.High && tweak.WarningFor(DeviceProfiles.Laptop11) is not null, tweak.Id);
                }
            }
        }

        // The USB and PCIe tweaks change only the plugged-in value.
        Assert.All(new[] { "laptop.usb-suspend-off-ac", "perf.pcie-aspm-off" }, id =>
            Assert.All(Tweak(id).Actions.OfType<PowerSettingAction>(), p => Assert.Null(p.Dc)));
        Assert.Equal(RiskLevel.High, Tweak("perf.power-throttling-off").RiskFor(DeviceProfiles.Laptop11));
        Assert.Equal(RiskLevel.Medium, Tweak("perf.power-throttling-off").RiskFor(DeviceProfiles.Desktop11));
        Assert.Equal(RiskLevel.High, Tweak("lat.global-timer-resolution").RiskFor(DeviceProfiles.Laptop11));
    }

    [Fact]
    public void MouseTweaksNeverTouchTouchpadSettings()
    {
        var touchpad = Catalog.Where(t => t.Actions.Any(a => a.Signature.Contains("precisiontouchpad", StringComparison.Ordinal))).Select(t => t.Id).ToList();
        Assert.Empty(touchpad);
        Assert.All(Tweak("perf.mouse-acceleration-off").Actions.OfType<RegistryValueAction>(), a => Assert.Equal(@"Control Panel\Mouse", a.Path));
        Assert.Contains("touchpad", Tweak("perf.mouse-acceleration-off").WarningFor(DeviceProfiles.Laptop11), StringComparison.OrdinalIgnoreCase);
        Assert.Null(Tweak("perf.mouse-acceleration-off").WarningFor(DeviceProfiles.Desktop11));
    }

    [Fact]
    public void NoPresetEverContainsAHarmfulTweak()
    {
        foreach (var profile in Profiles)
        {
            foreach (var preset in Presets.BuiltIn.Append(Presets.ServiceSafe).Append(Presets.ServiceGaming).Append(Presets.ServiceAggressive))
            {
                Assert.DoesNotContain(preset.Select(Catalog, profile), t => t.Effectiveness == Effectiveness.Harmful);
            }
        }
    }

    [Fact]
    public void SafeAndLaptopPresetsOnlyContainEffectiveLowRiskReversibleTweaks()
    {
        foreach (var profile in Profiles)
        {
            foreach (var preset in new[] { Presets.Safe, Presets.LaptopBalanced })
            {
                var tweaks = preset.Select(Catalog, profile);
                Assert.NotEmpty(tweaks);
                Assert.All(tweaks, t =>
                {
                    Assert.Equal(Effectiveness.Effective, t.Effectiveness);
                    Assert.True(t.RiskFor(profile) == RiskLevel.Low, $"{preset.Name}: {t.Id} is {t.RiskFor(profile)} risk");
                    Assert.False(t.IsIrreversible, t.Id);
                });
            }
        }
    }

    [Fact]
    public void LaptopBalancedLeavesPowerPlansAndProcessorPowerAlone()
    {
        var tweaks = Presets.LaptopBalanced.Select(Catalog, DeviceProfiles.Laptop11);
        Assert.DoesNotContain(tweaks, t => t.Actions.Any(a => a is PowerPlanAction));
        Assert.All(tweaks.SelectMany(t => t.Actions.OfType<PowerSettingAction>()), p => Assert.Equal(PowerGuids.SubBattery, p.Subgroup));
        Assert.DoesNotContain(tweaks, t => t.Actions.OfType<ServiceStartAction>().Any(a => LaptopCriticalServices.Contains(a.ServiceName)));
        Assert.DoesNotContain(tweaks, t => t.Category == TweakCategory.Services);
        Assert.Contains(tweaks, t => t.Id == "perf.game-dvr-off");
        Assert.Contains(tweaks, t => t.Id == "lat.windowed-optimizations");
    }

    [Fact]
    public void CompetitiveHasNoPlaceboAndNothingHighRiskOrUnavailableOnTheDevice()
    {
        foreach (var profile in Profiles)
        {
            using var rig = new TestRig(Catalog, profile);
            var offered = Presets.Competitive.Select(Catalog, profile).Where(t => rig.Engine.AvailabilityProblem(t) is null).ToList();
            Assert.NotEmpty(offered);
            Assert.All(offered, t =>
            {
                Assert.True(t.Effectiveness is Effectiveness.Effective or Effectiveness.Situational, $"{t.Id} is {t.Effectiveness}");
                Assert.NotEqual(RiskLevel.High, t.RiskFor(profile));
            });
            if (profile.IsLaptop)
            {
                Assert.DoesNotContain(offered, t => t.Actions.Any(a => a is PowerPlanAction));
            }
        }

        Assert.Contains(Presets.Competitive.Select(Catalog, DeviceProfiles.Desktop11), t => t.Id == "perf.plan-high");
        Assert.DoesNotContain(Presets.Competitive.Select(Catalog, DeviceProfiles.Desktop11), t => t.Id == "perf.plan-ultimate");
    }

    [Theory]
    [InlineData("perf.power-throttling-off")]
    [InlineData("perf.hibernation-off")]
    [InlineData("perf.fast-startup-off")]
    [InlineData("perf.foreground-priority")]
    [InlineData("net.nagle-off")]
    [InlineData("net.throttling-off")]
    [InlineData("lat.fso-off")]
    [InlineData("lat.mmcss-games")]
    [InlineData("lat.hvci-off")]
    [InlineData("svc.semgr")]
    public void TweaksThatMadeTheOldGamingPresetWorseAreInNoPreset(string id)
    {
        var tweak = Tweak(id);
        foreach (var profile in Profiles)
        {
            Assert.All(Presets.BuiltIn.Where(p => p.Id is "safe" or "competitive" or "laptop-balanced"), p => Assert.False(p.Includes(tweak, profile), $"{id} in {p.Name}"));
        }
    }

    [Fact]
    public void EveryLatencyTweakSaysWhatItReallyDoes()
    {
        var latency = Catalog.Where(t => t.IsIn(TweakCategory.Latency)).ToList();
        Assert.True(latency.Count >= 15, $"{latency.Count} tweaks on the Latency & Timing page");
        Assert.All(latency, t => Assert.False(string.IsNullOrWhiteSpace(t.EffectNote), $"{t.Id} has no effect note"));
        Assert.All(Catalog.Where(t => t.Effectiveness is Effectiveness.Placebo or Effectiveness.Harmful), t => Assert.False(string.IsNullOrWhiteSpace(t.EffectNote), t.Id));
        Assert.All(Catalog.Where(t => t.Effectiveness == Effectiveness.Harmful), t => Assert.Equal(RiskLevel.High, t.Risk));
        Assert.Equal(Effectiveness.Placebo, Tweak("perf.foreground-priority").Effectiveness);
    }

    [Fact]
    public async Task WindowedGameOptimizationsKeepTheOtherDirectXEntries()
    {
        var tweak = Tweak("lat.windowed-optimizations");
        using var rig = new TestRig(Catalog, DeviceProfiles.Desktop11);
        const string original = "AutoHDREnable=1;SwapEffectUpgradeEnable=0;VRROptimizeEnable=0;";
        rig.Registry.SetValue(RegHive.CurrentUser, DirectXSettings.KeyPath, DirectXSettings.GlobalValue, RegValue.Sz(original));

        Assert.Equal(OperationOutcome.Succeeded, (await rig.Engine.ApplyAsync(tweak, default)).Outcome);
        Assert.Equal("AutoHDREnable=1;SwapEffectUpgradeEnable=1;VRROptimizeEnable=0;", GlobalSettings(rig));
        Assert.Equal(TweakStatusKind.Applied, (await rig.Engine.DetectAsync(tweak, default)).Kind);

        Assert.Equal(OperationOutcome.Succeeded, (await rig.Engine.RevertAsync(tweak, default)).Outcome);
        Assert.Equal(original, GlobalSettings(rig));

        // Without any value: apply adds only this entry, revert removes the value again.
        using var empty = new TestRig(Catalog, DeviceProfiles.Desktop11);
        await empty.Engine.ApplyAsync(tweak, default);
        Assert.Equal("SwapEffectUpgradeEnable=1;", GlobalSettings(empty));
        await empty.Engine.RevertAsync(tweak, default);
        Assert.Null(empty.Registry.GetValue(RegHive.CurrentUser, DirectXSettings.KeyPath, DirectXSettings.GlobalValue));

        using var win10 = new TestRig(Catalog, DeviceProfiles.Desktop10);
        Assert.NotNull(win10.Engine.AvailabilityProblem(tweak));

        static string? GlobalSettings(TestRig rig) => rig.Registry.GetValue(RegHive.CurrentUser, DirectXSettings.KeyPath, DirectXSettings.GlobalValue)?.Text;
    }

    [Fact]
    public void DirectXEntryListsAreEditedWithoutTouchingOtherEntries()
    {
        Assert.Equal("A=1;B=2;", DirectXSettings.With("A=1;", "B", "2"));
        Assert.Equal("a=3;", DirectXSettings.With("a=1", "A", "3"));
        Assert.Equal("B=2;", DirectXSettings.With("A=1;B=2;", "a", null));
        Assert.Equal("Flag;B=2;", DirectXSettings.With("Flag; B=1 ;", "B", "2"));
        Assert.Equal(string.Empty, DirectXSettings.With(null, "A", null));
        Assert.Equal("2", DirectXSettings.Get("GpuPreference=2;", "gpupreference"));
        Assert.Null(DirectXSettings.Get(string.Empty, "GpuPreference"));
    }

    [Fact]
    public void GpuPreferenceIsSetListedAndRemovedPerApp()
    {
        var registry = new InMemoryRegistry();
        var service = new GpuPreferenceService(registry, new MemoryLogger());
        const string game = @"C:\Games\Shooter\shooter.exe";
        registry.SetValue(RegHive.CurrentUser, DirectXSettings.KeyPath, game, RegValue.Sz("SwapEffectUpgradeEnable=1;"));
        registry.SetValue(RegHive.CurrentUser, DirectXSettings.KeyPath, DirectXSettings.GlobalValue, RegValue.Sz("VRROptimizeEnable=1;"));

        service.SetHighPerformance(game);
        Assert.Equal("SwapEffectUpgradeEnable=1;GpuPreference=2;", registry.GetValue(RegHive.CurrentUser, DirectXSettings.KeyPath, game)?.Text);
        var entry = Assert.Single(service.List());
        Assert.Equal(game, entry.Path);
        Assert.Equal("High performance GPU", GpuPreferenceService.Describe(entry.Preference));

        Assert.True(service.Remove(game));
        Assert.Equal("SwapEffectUpgradeEnable=1;", registry.GetValue(RegHive.CurrentUser, DirectXSettings.KeyPath, game)?.Text);
        Assert.False(service.Remove(game));
        Assert.Empty(service.List());

        service.SetHighPerformance(@"D:\Other\game.exe");
        Assert.True(service.Remove(@"D:\Other\game.exe"));
        Assert.Null(registry.GetValue(RegHive.CurrentUser, DirectXSettings.KeyPath, @"D:\Other\game.exe"));
        Assert.Equal("VRROptimizeEnable=1;", registry.GetValue(RegHive.CurrentUser, DirectXSettings.KeyPath, DirectXSettings.GlobalValue)?.Text);

        Assert.Throws<ArgumentException>(() => service.SetHighPerformance("game.exe"));
        Assert.Throws<ArgumentException>(() => service.SetHighPerformance(@"C:\Games\readme.txt"));
    }

    [Fact]
    public async Task GpuPreferenceOperationsUseTheChosenExeAndDoNothingWhenCancelled()
    {
        var registry = new InMemoryRegistry();
        var service = new GpuPreferenceService(registry, new MemoryLogger());
        string? choice = null;
        var operations = service.Operations(() => choice, hybridGraphics: true);
        Assert.Equal(3, operations.Select(o => o.Id).Distinct().Count());

        var set = operations.Single(o => o.Id == "gpu.high-performance");
        var result = await set.Run(_ => { }, default);
        Assert.True(result.Success);
        Assert.True(registry.IsEmpty);

        choice = @"C:\Games\race.exe";
        result = await set.Run(_ => { }, default);
        Assert.True(result.Success);
        Assert.Equal("2", service.Get(choice));

        var lines = new List<string>();
        await operations.Single(o => o.Id == "gpu.list").Run(lines.Add, default);
        Assert.Single(lines);

        await operations.Single(o => o.Id == "gpu.remove").Run(_ => { }, default);
        Assert.Null(service.Get(choice));
    }

    [Fact]
    public async Task PresetsAndRoundTripsWorkOnEveryKindOfDevice()
    {
        foreach (var profile in Profiles)
        {
            var (roundTripped, skipped) = await RoundTripEveryTweakAsync(profile);
            Assert.True(roundTripped >= 250, $"{profile.DeviceText} {profile.Build}: only {roundTripped} tweaks round-tripped ({skipped} skipped)");
        }
    }

    /// <summary>
    /// Applies and reverts every tweak that is available on the given device, on fakes seeded with a state that
    /// differs from the tweak's target. After revert every action must read back exactly what it read before.
    /// Tweaks whose state lives outside the fakes (commands such as powercfg /hibernate) must still apply and
    /// revert without errors.
    /// </summary>
    private static async Task<(int RoundTripped, int Skipped)> RoundTripEveryTweakAsync(SystemProfile profile)
    {
        var roundTripped = 0;
        var skipped = 0;
        foreach (var tweak in Catalog)
        {
            using var rig = Seeded(profile);
            if (rig.Engine.AvailabilityProblem(tweak) is not null)
            {
                skipped++;
                continue;
            }

            var status = await rig.Engine.DetectAsync(tweak, default);
            if (status.Kind is TweakStatusKind.NotAvailable or TweakStatusKind.Error)
            {
                skipped++;
                continue;
            }

            var context = rig.Context();
            var modeled = tweak.Actions.All(a => a is not CommandAction && (a is not CustomAction custom || custom.Key.StartsWith("dxglobal-", StringComparison.Ordinal)));
            var before = new List<(TweakAction Action, ActionSnapshot Snapshot)>();
            foreach (var action in tweak.Actions.Where(a => a.AppliesTo(profile)))
            {
                if ((await action.DetectAsync(context)).Kind != ActionStateKind.NotAvailable)
                {
                    before.Add((action, await action.CaptureAsync(context)));
                }
            }

            var apply = await rig.Engine.ApplyAsync(tweak, default);
            Assert.True(apply.Outcome == OperationOutcome.Succeeded, $"{profile.Build} {tweak.Id} apply: {apply.Message}");
            if (modeled)
            {
                var applied = await rig.Engine.DetectAsync(tweak, default);
                Assert.True(applied.Kind == TweakStatusKind.Applied, $"{profile.Build} {tweak.Id} detected as {applied.Kind} after apply");
                Assert.Empty(apply.NotStuck);
            }

            var revert = await rig.Engine.RevertAsync(tweak, default);
            Assert.True(revert.Outcome is OperationOutcome.Succeeded or OperationOutcome.Skipped, $"{profile.Build} {tweak.Id} revert: {revert.Message}");
            if (!modeled)
            {
                continue;
            }

            foreach (var (action, snapshot) in before)
            {
                var after = await action.CaptureAsync(context);
                Assert.True(action.SameState(snapshot, after), $"{profile.Build} {tweak.Id}: {action.Describe()} was {snapshot.Summary}, after revert {after.Summary}");
            }

            roundTripped++;
        }

        return (roundTripped, skipped);
    }

    /// <summary>A test rig whose services, tasks, apps, features and power values start in a state the tweaks change.</summary>
    private static TestRig Seeded(SystemProfile profile)
    {
        var rig = new TestRig(Catalog, profile);
        foreach (var action in Catalog.SelectMany(t => t.Actions))
        {
            switch (action)
            {
                case ServiceStartAction service:
                    rig.Services.Modes[service.ServiceName] = service.Target == ServiceStartMode.Manual ? ServiceStartMode.Automatic : ServiceStartMode.Manual;
                    break;
                case ScheduledTaskAction task:
                    rig.Tasks.Tasks[task.TaskPath] = task.Enable ? ScheduledTaskState.Disabled : ScheduledTaskState.Enabled;
                    break;
                case AppxRemoveAction appx when !rig.Appx.Installed.Any(p => p.Name == appx.PackageName):
                    var name = appx.MatchContains ? $"Publisher.{appx.PackageName}" : appx.PackageName;
                    rig.Appx.Installed.Add(new AppxPackageInfo(name, $"{name}_1.0.0.0_x64__8wekyb3d8bbwe", $"{name}_8wekyb3d8bbwe", null, false));
                    break;
                case OptionalFeatureAction feature:
                    rig.Features.Features[feature.FeatureName] = feature.Enable ? FeatureState.Disabled : FeatureState.Enabled;
                    break;
                case CapabilityAction capability:
                    rig.Features.Capabilities[capability.CapabilityName] = capability.Install ? FeatureState.Disabled : FeatureState.Enabled;
                    break;
                case PowerSettingAction power:
                    rig.Power.Values[(rig.Power.Active, power.Setting, true)] = (power.Ac ?? 0) + 1;
                    rig.Power.Values[(rig.Power.Active, power.Setting, false)] = (power.Dc ?? 0) + 1;
                    break;
                case RegistryEachSubkeyAction each:
                    rig.Registry.CreateKey(each.Hive, $@"{each.BasePath}\{each.SubkeyPrefix}{{11111111-2222-3333-4444-555555555555}}");
                    break;
            }
        }

        return rig;
    }
}
