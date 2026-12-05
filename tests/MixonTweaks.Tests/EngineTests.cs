using MixonTweaks.Core.Engine;
using MixonTweaks.Core.Engine.Actions;
using MixonTweaks.Core.Platform;
using Xunit;

namespace MixonTweaks.Tests;

public sealed class EngineTests
{
    private const string TestKey = @"Software\MixonTest\Sub\Deep";

    private static TweakDefinition Tweak(string id, params TweakAction[] actions) => new()
    {
        Id = id,
        Name = id,
        Description = "test",
        Category = TweakCategory.Privacy,
        Group = "Test",
        Actions = actions,
    };

    private static TweakDefinition Exclusive(string id, string group, params TweakAction[] actions) => new()
    {
        Id = id,
        Name = id,
        Description = "test",
        Category = TweakCategory.Privacy,
        Group = "Test",
        ExclusiveGroup = group,
        Actions = actions,
    };

    private static RegistryValueAction Reg(string name, long value, string path = TestKey) =>
        new(RegHive.CurrentUser, path, name, RegValue.DWord(value));

    [Fact]
    public async Task ApplyThenRevertRestoresMissingValueAndPrunesCreatedKeys()
    {
        var tweak = Tweak("t1", Reg("V", 1));
        using var rig = new TestRig(new[] { tweak });
        rig.Registry.CreateKey(RegHive.CurrentUser, "Software");

        Assert.Equal(TweakStatusKind.NotApplied, (await rig.Engine.DetectAsync(tweak, default)).Kind);
        var apply = await rig.Engine.ApplyAsync(tweak, default);
        Assert.Equal(OperationOutcome.Succeeded, apply.Outcome);
        Assert.Equal(RegValue.DWord(1), rig.Registry.GetValue(RegHive.CurrentUser, TestKey, "V"));
        Assert.True(rig.Backups.Has("t1"));
        Assert.Equal(TweakStatusKind.Applied, (await rig.Engine.DetectAsync(tweak, default)).Kind);

        var revert = await rig.Engine.RevertAsync(tweak, default);
        Assert.Equal(OperationOutcome.Succeeded, revert.Outcome);
        Assert.Null(rig.Registry.GetValue(RegHive.CurrentUser, TestKey, "V"));
        Assert.False(rig.Registry.KeyExists(RegHive.CurrentUser, @"Software\MixonTest"));
        Assert.True(rig.Registry.KeyExists(RegHive.CurrentUser, "Software"));
        Assert.False(rig.Backups.Has("t1"));
        Assert.Equal(TweakStatusKind.NotApplied, (await rig.Engine.DetectAsync(tweak, default)).Kind);
    }

    [Fact]
    public async Task RevertRestoresOriginalTypeAndData()
    {
        var tweak = Tweak("t1", Reg("V", 0));
        using var rig = new TestRig(new[] { tweak });
        rig.Registry.SetValue(RegHive.CurrentUser, TestKey, "V", RegValue.Sz("original text"));

        await rig.Engine.ApplyAsync(tweak, default);
        Assert.Equal(RegValue.DWord(0), rig.Registry.GetValue(RegHive.CurrentUser, TestKey, "V"));
        await rig.Engine.RevertAsync(tweak, default);
        Assert.Equal(RegValue.Sz("original text"), rig.Registry.GetValue(RegHive.CurrentUser, TestKey, "V"));
    }

    [Fact]
    public async Task ApplyTwiceKeepsTheFirstOriginal()
    {
        var tweak = Tweak("t1", Reg("V", 1));
        using var rig = new TestRig(new[] { tweak });
        rig.Registry.SetValue(RegHive.CurrentUser, TestKey, "V", RegValue.DWord(7));

        await rig.Engine.ApplyAsync(tweak, default);
        var second = await rig.Engine.ApplyAsync(tweak, default);
        Assert.Equal(OperationOutcome.Succeeded, second.Outcome);
        Assert.Equal(RegValue.DWord(1), rig.Registry.GetValue(RegHive.CurrentUser, TestKey, "V"));

        await rig.Engine.RevertAsync(tweak, default);
        Assert.Equal(RegValue.DWord(7), rig.Registry.GetValue(RegHive.CurrentUser, TestKey, "V"));
    }

    [Fact]
    public async Task RevertWithoutAnyRecordLeavesTheValueAndResetWritesTheWindowsDefault()
    {
        var withDefault = Tweak("d", new RegistryValueAction(RegHive.CurrentUser, TestKey, "A", RegValue.DWord(0), RegValue.DWord(1)));
        var noDefault = Tweak("n", Reg("B", 0));
        using var rig = new TestRig(new[] { withDefault, noDefault });
        rig.Registry.SetValue(RegHive.CurrentUser, TestKey, "A", RegValue.DWord(0));
        rig.Registry.SetValue(RegHive.CurrentUser, TestKey, "B", RegValue.DWord(0));

        // Revert never writes a guessed default: without a backup or a recorded original nothing changes.
        var r1 = await rig.Engine.RevertAsync(withDefault, default);
        Assert.Equal(OperationOutcome.Skipped, r1.Outcome);
        Assert.Contains("Reset to Windows defaults", r1.Message, StringComparison.Ordinal);
        Assert.Equal(RegValue.DWord(0), rig.Registry.GetValue(RegHive.CurrentUser, TestKey, "A"));

        // "Reset to Windows defaults" is the separate, explicit way to get the documented default.
        var r2 = await rig.Engine.ResetToDefaultsAsync(withDefault, default);
        Assert.Equal(OperationOutcome.Succeeded, r2.Outcome);
        Assert.Equal(RegValue.DWord(1), rig.Registry.GetValue(RegHive.CurrentUser, TestKey, "A"));

        // Without a documented default, reset deletes the value MixonTweaks would have created.
        var r3 = await rig.Engine.ResetToDefaultsAsync(noDefault, default);
        Assert.Equal(OperationOutcome.Succeeded, r3.Outcome);
        Assert.Null(rig.Registry.GetValue(RegHive.CurrentUser, TestKey, "B"));
    }

    [Fact]
    public async Task PartialStateIsDetected()
    {
        var tweak = Tweak("t1", Reg("A", 1), Reg("B", 1));
        using var rig = new TestRig(new[] { tweak });
        rig.Registry.SetValue(RegHive.CurrentUser, TestKey, "A", RegValue.DWord(1));
        Assert.Equal(TweakStatusKind.Partial, (await rig.Engine.DetectAsync(tweak, default)).Kind);
    }

    [Fact]
    public async Task FailureRollsBackEarlierActionsAndRemovesBackup()
    {
        const string locked = @"Software\Locked";
        var tweak = Tweak("t1", Reg("A", 1), Reg("B", 1, locked));
        using var rig = new TestRig(new[] { tweak });
        rig.Registry.SetValue(RegHive.CurrentUser, TestKey, "A", RegValue.DWord(5));
        rig.Registry.CreateKey(RegHive.CurrentUser, locked);
        rig.Registry.Locked.Add($"{RegHive.CurrentUser}\\{locked}");

        var result = await rig.Engine.ApplyAsync(tweak, default);
        Assert.Equal(OperationOutcome.Failed, result.Outcome);
        Assert.Contains("rolled back", result.Message, StringComparison.Ordinal);
        Assert.Equal(RegValue.DWord(5), rig.Registry.GetValue(RegHive.CurrentUser, TestKey, "A"));
        Assert.False(rig.Backups.Has("t1"));
    }

    [Fact]
    public async Task BestEffortFailureIsOnlyAWarning()
    {
        var tweak = Tweak("t1", Reg("A", 1), new ScheduledTaskAction(@"\Microsoft\Test") { BestEffort = true });
        using var rig = new TestRig(new[] { tweak });
        rig.Tasks.Tasks[@"\Microsoft\Test"] = ScheduledTaskState.Enabled;
        rig.Tasks.Protected.Add(@"\Microsoft\Test");

        var result = await rig.Engine.ApplyAsync(tweak, default);
        Assert.Equal(OperationOutcome.Succeeded, result.Outcome);
        Assert.Contains("warning", result.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(RegValue.DWord(1), rig.Registry.GetValue(RegHive.CurrentUser, TestKey, "A"));
    }

    [Fact]
    public async Task CancelBeforeStartChangesNothing()
    {
        var tweak = Tweak("t1", Reg("A", 1));
        using var rig = new TestRig(new[] { tweak });
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Engine.ApplyAsync(tweak, cts.Token));
        Assert.Null(rig.Registry.GetValue(RegHive.CurrentUser, TestKey, "A"));
        Assert.False(rig.Backups.Has("t1"));
    }

    [Fact]
    public async Task CancelDuringApplyRollsBack()
    {
        using var cts = new CancellationTokenSource();
        var cancelling = new CustomAction
        {
            Key = "cancel",
            Label = "Cancel",
            Description = "cancels",
            RevertDescription = "none",
            Detect = _ => Task.FromResult(ActionState.NotApplied),
            Capture = _ => Task.FromResult(("none", new System.Text.Json.Nodes.JsonObject())),
            Apply = ctx =>
            {
                cts.Cancel();
                ctx.Token.ThrowIfCancellationRequested();
                return Task.CompletedTask;
            },
            Restore = (_, _) => Task.CompletedTask,
            Default = _ => Task.CompletedTask,
        };
        var tweak = Tweak("t1", Reg("A", 1), cancelling);
        using var rig = new TestRig(new[] { tweak });

        var result = await rig.Engine.ApplyAsync(tweak, cts.Token);
        Assert.Equal(OperationOutcome.Cancelled, result.Outcome);
        Assert.Null(rig.Registry.GetValue(RegHive.CurrentUser, TestKey, "A"));
        Assert.False(rig.Backups.Has("t1"));
    }

    [Fact]
    public async Task OverlappingTweaksShareTheOriginalAndKeepValueWhileHeld()
    {
        var a = Tweak("a", Reg("Shared", 0));
        var b = Tweak("b", Reg("Shared", 0), Reg("OnlyB", 1));
        using var rig = new TestRig(new[] { a, b });
        rig.Registry.SetValue(RegHive.CurrentUser, TestKey, "Shared", RegValue.DWord(3));

        await rig.Engine.ApplyAsync(a, default);
        await rig.Engine.ApplyAsync(b, default);
        Assert.NotNull(rig.Backups.Get("b")!.Find(Reg("Shared", 0).Signature));

        await rig.Engine.RevertAsync(a, default);
        Assert.Equal(RegValue.DWord(0), rig.Registry.GetValue(RegHive.CurrentUser, TestKey, "Shared"));

        await rig.Engine.RevertAsync(b, default);
        Assert.Equal(RegValue.DWord(3), rig.Registry.GetValue(RegHive.CurrentUser, TestKey, "Shared"));
        Assert.Null(rig.Registry.GetValue(RegHive.CurrentUser, TestKey, "OnlyB"));
    }

    [Fact]
    public async Task ExclusiveSiblingHandsOverTheOriginal()
    {
        var off = Exclusive("off", "g", Reg("Mode", 0));
        var on = Exclusive("on", "g", Reg("Mode", 1));
        using var rig = new TestRig(new[] { off, on });
        rig.Registry.SetValue(RegHive.CurrentUser, TestKey, "Mode", RegValue.DWord(2));

        await rig.Engine.ApplyAsync(off, default);
        await rig.Engine.ApplyAsync(on, default);
        Assert.False(rig.Backups.Has("off"));
        Assert.True(rig.Backups.Has("on"));

        await rig.Engine.RevertAsync(on, default);
        Assert.Equal(RegValue.DWord(2), rig.Registry.GetValue(RegHive.CurrentUser, TestKey, "Mode"));
    }

    [Fact]
    public async Task AvailabilityGatesBuildEditionAndDevice()
    {
        var win11 = new TweakDefinition { Id = "w11", Name = "w11", Description = "d", Category = TweakCategory.Interface, Group = "g", MinBuild = 22000, Actions = new[] { Reg("A", 1) } };
        var laptop = new TweakDefinition { Id = "lap", Name = "lap", Description = "d", Category = TweakCategory.Laptop, Group = "g", Device = DeviceScope.LaptopOnly, Actions = new[] { Reg("B", 1) } };
        var pro = new TweakDefinition { Id = "pro", Name = "pro", Description = "d", Category = TweakCategory.Updates, Group = "g", Edition = EditionRequirement.NotHome, Actions = new[] { Reg("C", 1) } };
        var win10 = new SystemProfile(19045, 5000, "22H2", "Core", false);
        using var rig = new TestRig(new[] { win11, laptop, pro }, win10);

        Assert.Equal("Requires Windows 11", rig.Engine.AvailabilityProblem(win11));
        Assert.NotNull(rig.Engine.AvailabilityProblem(laptop));
        Assert.NotNull(rig.Engine.AvailabilityProblem(pro));
        var result = await rig.Engine.ApplyAsync(win11, default);
        Assert.Equal(OperationOutcome.Skipped, result.Outcome);
        Assert.Equal(TweakStatusKind.NotAvailable, (await rig.Engine.DetectAsync(laptop, default)).Kind);
        Assert.Equal(0, rig.Registry.Writes);
    }

    [Fact]
    public async Task ActionBuildRangeSkipsOnlyThatAction()
    {
        var tweak = Tweak("t", Reg("Old", 1) , new RegistryValueAction(RegHive.CurrentUser, TestKey, "New", RegValue.DWord(1)) { MinBuild = 26100 });
        using var rig = new TestRig(new[] { tweak });
        await rig.Engine.ApplyAsync(tweak, default);
        Assert.NotNull(rig.Registry.GetValue(RegHive.CurrentUser, TestKey, "Old"));
        Assert.Null(rig.Registry.GetValue(RegHive.CurrentUser, TestKey, "New"));
        Assert.Equal(TweakStatusKind.Applied, (await rig.Engine.DetectAsync(tweak, default)).Kind);
    }

    [Fact]
    public async Task RequireKeyExistsMakesMissingKeysUnavailable()
    {
        var tweak = Tweak("t", new RegistryValueAction(RegHive.CurrentUser, @"Software\Missing", "A", RegValue.DWord(1)) { RequireKeyExists = true });
        using var rig = new TestRig(new[] { tweak });
        Assert.Equal(TweakStatusKind.NotAvailable, (await rig.Engine.DetectAsync(tweak, default)).Kind);
        Assert.Equal(OperationOutcome.Skipped, (await rig.Engine.ApplyAsync(tweak, default)).Outcome);
        Assert.False(rig.Registry.KeyExists(RegHive.CurrentUser, @"Software\Missing"));
    }

    [Fact]
    public async Task DeleteValueAndDeleteKeyAreRestored()
    {
        var tweak = Tweak(
            "t",
            new RegistryDeleteValueAction(RegHive.LocalMachine, @"SOFTWARE\X", "Gone"),
            new RegistryDeleteKeyAction(RegHive.CurrentUser, @"Software\Classes\CLSID\{abc}"));
        using var rig = new TestRig(new[] { tweak });
        rig.Registry.SetValue(RegHive.LocalMachine, @"SOFTWARE\X", "Gone", RegValue.ExpandSz("%SystemRoot%\\x.exe"));
        rig.Registry.SetValue(RegHive.CurrentUser, @"Software\Classes\CLSID\{abc}", "", RegValue.Sz("root"));
        rig.Registry.SetValue(RegHive.CurrentUser, @"Software\Classes\CLSID\{abc}\InprocServer32", "", RegValue.Sz("dll"));
        rig.Registry.SetValue(RegHive.CurrentUser, @"Software\Classes\CLSID\{abc}\InprocServer32", "Bin", RegValue.Binary("0a0b"));

        await rig.Engine.ApplyAsync(tweak, default);
        Assert.Null(rig.Registry.GetValue(RegHive.LocalMachine, @"SOFTWARE\X", "Gone"));
        Assert.False(rig.Registry.KeyExists(RegHive.CurrentUser, @"Software\Classes\CLSID\{abc}"));
        Assert.Equal(TweakStatusKind.Applied, (await rig.Engine.DetectAsync(tweak, default)).Kind);

        await rig.Engine.RevertAsync(tweak, default);
        Assert.Equal(RegValue.ExpandSz("%SystemRoot%\\x.exe"), rig.Registry.GetValue(RegHive.LocalMachine, @"SOFTWARE\X", "Gone"));
        Assert.Equal(RegValue.Binary("0a0b"), rig.Registry.GetValue(RegHive.CurrentUser, @"Software\Classes\CLSID\{abc}\InprocServer32", "Bin"));
        Assert.Equal(RegValue.Sz("root"), rig.Registry.GetValue(RegHive.CurrentUser, @"Software\Classes\CLSID\{abc}", ""));
    }

    [Fact]
    public async Task EachSubkeyActionAppliesAndRestoresPerKey()
    {
        const string basePath = @"SYSTEM\Net\Interfaces";
        var tweak = Tweak("t", new RegistryEachSubkeyAction(RegHive.LocalMachine, basePath, "TcpAckFrequency", RegValue.DWord(1)));
        using var rig = new TestRig(new[] { tweak });
        rig.Registry.CreateKey(RegHive.LocalMachine, basePath + @"\{1}");
        rig.Registry.SetValue(RegHive.LocalMachine, basePath + @"\{2}", "TcpAckFrequency", RegValue.DWord(2));

        await rig.Engine.ApplyAsync(tweak, default);
        Assert.Equal(RegValue.DWord(1), rig.Registry.GetValue(RegHive.LocalMachine, basePath + @"\{1}", "TcpAckFrequency"));
        Assert.Equal(RegValue.DWord(1), rig.Registry.GetValue(RegHive.LocalMachine, basePath + @"\{2}", "TcpAckFrequency"));
        await rig.Engine.RevertAsync(tweak, default);
        Assert.Null(rig.Registry.GetValue(RegHive.LocalMachine, basePath + @"\{1}", "TcpAckFrequency"));
        Assert.Equal(RegValue.DWord(2), rig.Registry.GetValue(RegHive.LocalMachine, basePath + @"\{2}", "TcpAckFrequency"));
    }

    [Fact]
    public async Task ServiceStartupIsChangedAndRestored()
    {
        var tweak = Tweak("svc", new ServiceStartAction("DiagTrack", ServiceStartMode.Disabled, ServiceStartMode.Automatic), new ServiceStartAction("NotInstalled", ServiceStartMode.Manual, ServiceStartMode.Automatic));
        using var rig = new TestRig(new[] { tweak });
        rig.Services.Modes["DiagTrack"] = ServiceStartMode.AutomaticDelayed;
        rig.Services.Running.Add("DiagTrack");

        Assert.Equal(TweakStatusKind.NotApplied, (await rig.Engine.DetectAsync(tweak, default)).Kind);
        await rig.Engine.ApplyAsync(tweak, default);
        Assert.Equal(ServiceStartMode.Disabled, rig.Services.Modes["DiagTrack"]);
        Assert.DoesNotContain("DiagTrack", rig.Services.Running);
        Assert.Equal(TweakStatusKind.Applied, (await rig.Engine.DetectAsync(tweak, default)).Kind);

        await rig.Engine.RevertAsync(tweak, default);
        Assert.Equal(ServiceStartMode.AutomaticDelayed, rig.Services.Modes["DiagTrack"]);
        Assert.Contains("DiagTrack", rig.Services.Running);
    }

    [Fact]
    public async Task ScheduledTaskIsDisabledAndRestored()
    {
        var tweak = Tweak("task", new ScheduledTaskAction(@"\Microsoft\Windows\Customer Experience Improvement Program\Consolidator"));
        using var rig = new TestRig(new[] { tweak });
        rig.Tasks.Tasks[@"\Microsoft\Windows\Customer Experience Improvement Program\Consolidator"] = ScheduledTaskState.Enabled;

        await rig.Engine.ApplyAsync(tweak, default);
        Assert.Equal(ScheduledTaskState.Disabled, rig.Tasks.Tasks.Values.Single());
        await rig.Engine.RevertAsync(tweak, default);
        Assert.Equal(ScheduledTaskState.Enabled, rig.Tasks.Tasks.Values.Single());
    }

    [Fact]
    public async Task AppxRemovalIsDetectedRestoredAndProtectedAppsAreSkipped()
    {
        var bing = Tweak("bing", new AppxRemoveAction("Microsoft.BingNews", "9WZDNCRFHVFW"));
        var store = Tweak("store", new AppxRemoveAction("Microsoft.WindowsStore", null));
        using var rig = new TestRig(new[] { bing, store });
        rig.Options.ProtectedApps = new ProtectedApps(Array.Empty<string>());
        rig.Appx.Installed.Add(new AppxPackageInfo("Microsoft.BingNews", "Microsoft.BingNews_1.0_x64__8wekyb3d8bbwe", "Microsoft.BingNews_8wekyb3d8bbwe", null, false));
        rig.Appx.Provisioned.Add(new ProvisionedPackageInfo("Microsoft.BingNews", "Microsoft.BingNews_1.0_neutral_~_8wekyb3d8bbwe"));
        rig.Appx.Installed.Add(new AppxPackageInfo("Microsoft.WindowsStore", "Microsoft.WindowsStore_1_x64__8wekyb3d8bbwe", "Microsoft.WindowsStore_8wekyb3d8bbwe", null, false));

        Assert.Equal(TweakStatusKind.NotApplied, (await rig.Engine.DetectAsync(bing, default)).Kind);
        Assert.Equal(OperationOutcome.Succeeded, (await rig.Engine.ApplyAsync(bing, default)).Outcome);
        Assert.DoesNotContain(rig.Appx.Installed, p => p.Name == "Microsoft.BingNews");
        Assert.Empty(rig.Appx.Provisioned);
        Assert.True(rig.Registry.KeyExists(RegHive.LocalMachine, AppxRemoveAction.DeprovisionedKey + @"\Microsoft.BingNews_8wekyb3d8bbwe"));
        Assert.Equal(TweakStatusKind.Applied, (await rig.Engine.DetectAsync(bing, default)).Kind);

        var storeResult = await rig.Engine.ApplyAsync(store, default);
        Assert.NotEqual(OperationOutcome.Succeeded, storeResult.Outcome);
        Assert.Contains(rig.Appx.Installed, p => p.Name == "Microsoft.WindowsStore");

        Assert.Equal(OperationOutcome.Succeeded, (await rig.Engine.RevertAsync(bing, default)).Outcome);
        Assert.Contains(rig.Appx.Installed, p => p.Name == "Microsoft.BingNews");
        Assert.False(rig.Registry.KeyExists(RegHive.LocalMachine, AppxRemoveAction.DeprovisionedKey + @"\Microsoft.BingNews_8wekyb3d8bbwe"));
    }

    [Fact]
    public async Task AppxRestoreFallsBackToStoreInstall()
    {
        var tweak = Tweak("weather", new AppxRemoveAction("Microsoft.BingWeather", "9WZDNCRFJ3Q2"));
        using var rig = new TestRig(new[] { tweak });
        rig.Appx.Installed.Add(new AppxPackageInfo("Microsoft.BingWeather", "Microsoft.BingWeather_1_x64__8wekyb3d8bbwe", "Microsoft.BingWeather_8wekyb3d8bbwe", null, false));

        await rig.Engine.ApplyAsync(tweak, default);
        rig.Appx.Staged.Clear();
        var result = await rig.Engine.RevertAsync(tweak, default);
        Assert.Equal(OperationOutcome.Succeeded, result.Outcome);
        Assert.Contains("9WZDNCRFJ3Q2", rig.Appx.StoreInstalls);
    }

    [Fact]
    public async Task AppNotInstalledIsNotAvailable()
    {
        var tweak = Tweak("x", new AppxRemoveAction("Microsoft.ZuneMusic", "9WZDNCRFJ3PT"));
        using var rig = new TestRig(new[] { tweak });
        Assert.Equal(TweakStatusKind.NotAvailable, (await rig.Engine.DetectAsync(tweak, default)).Kind);
        Assert.Equal(OperationOutcome.Skipped, (await rig.Engine.ApplyAsync(tweak, default)).Outcome);
    }

    [Fact]
    public async Task OptionalFeatureRequestsRebootAndRestores()
    {
        var tweak = Tweak("wsl", new OptionalFeatureAction("Microsoft-Windows-Subsystem-Linux", true));
        using var rig = new TestRig(new[] { tweak });
        rig.Features.Features["Microsoft-Windows-Subsystem-Linux"] = FeatureState.Disabled;
        rig.Features.NextExitCode = 3010;

        var result = await rig.Engine.ApplyAsync(tweak, default);
        Assert.Equal(OperationOutcome.Succeeded, result.Outcome);
        Assert.Equal(RestartKind.Reboot, result.Restart);
        Assert.Equal(FeatureState.Enabled, rig.Features.Features["Microsoft-Windows-Subsystem-Linux"]);

        rig.Features.NextExitCode = 0;
        await rig.Engine.RevertAsync(tweak, default);
        Assert.Equal(FeatureState.Disabled, rig.Features.Features["Microsoft-Windows-Subsystem-Linux"]);
    }

    [Fact]
    public async Task FeatureFailureExitCodeFails()
    {
        var tweak = Tweak("f", new OptionalFeatureAction("Containers", true));
        using var rig = new TestRig(new[] { tweak });
        rig.Features.Features["Containers"] = FeatureState.Disabled;
        rig.Features.NextExitCode = 87;
        var result = await rig.Engine.ApplyAsync(tweak, default);
        Assert.Equal(OperationOutcome.Failed, result.Outcome);
        Assert.False(rig.Backups.Has("f"));
    }

    [Fact]
    public async Task PowerSettingIsAppliedToActivePlanAndRestored()
    {
        var tweak = Tweak("lid", new PowerSettingAction("Lid", PowerGuids.SubButtons, PowerGuids.LidAction, 0, 1, 1, 1));
        using var rig = new TestRig(new[] { tweak });
        rig.Power.Values[(PowerGuids.Balanced, PowerGuids.LidAction, true)] = 1;
        rig.Power.Values[(PowerGuids.Balanced, PowerGuids.LidAction, false)] = 2;

        await rig.Engine.ApplyAsync(tweak, default);
        Assert.Equal(0u, rig.Power.Values[(PowerGuids.Balanced, PowerGuids.LidAction, true)]);
        Assert.Equal(1u, rig.Power.Values[(PowerGuids.Balanced, PowerGuids.LidAction, false)]);
        await rig.Engine.RevertAsync(tweak, default);
        Assert.Equal(1u, rig.Power.Values[(PowerGuids.Balanced, PowerGuids.LidAction, true)]);
        Assert.Equal(2u, rig.Power.Values[(PowerGuids.Balanced, PowerGuids.LidAction, false)]);
    }

    [Fact]
    public async Task PowerPlanIsCreatedActivatedAndRemovedOnRevert()
    {
        var tweak = Tweak("ult", new PowerPlanAction("MixonTweaks Ultimate Performance", PowerGuids.UltimatePerformance, PowerGuids.MixonUltimate));
        using var rig = new TestRig(new[] { tweak });

        await rig.Engine.ApplyAsync(tweak, default);
        Assert.Equal(PowerGuids.MixonUltimate, rig.Power.Active);
        Assert.Equal(TweakStatusKind.Applied, (await rig.Engine.DetectAsync(tweak, default)).Kind);
        await rig.Engine.RevertAsync(tweak, default);
        Assert.Equal(PowerGuids.Balanced, rig.Power.Active);
        Assert.False(rig.Power.Schemes.ContainsKey(PowerGuids.MixonUltimate));
    }

    [Fact]
    public async Task HostsBlockIsAddedOnceAndRemoved()
    {
        var tweak = Tweak("hosts", new HostsBlockAction(new[] { "vortex.data.microsoft.com", "settings-win.data.microsoft.com" }));
        using var rig = new TestRig(new[] { tweak });
        var original = rig.Hosts.Content;

        await rig.Engine.ApplyAsync(tweak, default);
        await rig.Engine.ApplyAsync(tweak, default);
        Assert.Equal(1, CountOccurrences(rig.Hosts.Content, HostsBlockAction.BeginMarker));
        Assert.Contains("0.0.0.0 vortex.data.microsoft.com", rig.Hosts.Content, StringComparison.Ordinal);
        Assert.Equal(TweakStatusKind.Applied, (await rig.Engine.DetectAsync(tweak, default)).Kind);

        await rig.Engine.RevertAsync(tweak, default);
        Assert.Equal(original, rig.Hosts.Content);
    }

    [Fact]
    public async Task BatchRunnerReportsCountsAndStopsOnCancel()
    {
        var a = Tweak("a", Reg("A", 1));
        var b = Tweak("b", Reg("B", 1));
        using var rig = new TestRig(new[] { a, b });
        var runner = new BatchRunner(rig.Engine, rig.Log);

        var summary = await runner.RunAsync(new[] { a, b }, true, null, default);
        Assert.Equal(2, summary.Succeeded);
        Assert.False(summary.Cancelled);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var cancelled = await runner.RunAsync(new[] { a, b }, false, null, cts.Token);
        Assert.True(cancelled.Cancelled);
        Assert.Empty(cancelled.Results);
    }

    [Fact]
    public async Task RegExportIsWrittenOnFirstApply()
    {
        var tweak = Tweak("t1", Reg("V", 1));
        using var rig = new TestRig(new[] { tweak });
        rig.Registry.SetValue(RegHive.CurrentUser, TestKey, "Existing", RegValue.Sz("x"));
        await rig.Engine.ApplyAsync(tweak, default);
        var file = rig.Backups.RegExportPath("t1");
        Assert.True(File.Exists(file));
        var text = File.ReadAllText(file);
        Assert.StartsWith("Windows Registry Editor Version 5.00", text, StringComparison.Ordinal);
        Assert.Contains("\"Existing\"=\"x\"", text, StringComparison.Ordinal);
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }
}
