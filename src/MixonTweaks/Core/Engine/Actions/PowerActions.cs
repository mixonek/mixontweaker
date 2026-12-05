using System.Globalization;
using System.Text.Json.Nodes;

namespace MixonTweaks.Core.Engine.Actions;

/// <summary>Well known power GUIDs.</summary>
public static class PowerGuids
{
    public static readonly Guid Balanced = new("381b4222-f694-41f0-9685-ff5bb260df2e");
    public static readonly Guid HighPerformance = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
    public static readonly Guid UltimatePerformance = new("e9a42b02-d5df-448d-aa00-03f14749eb61");

    /// <summary>Plans created by MixonTweaks (fixed ids so they can be detected and removed again).</summary>
    public static readonly Guid MixonUltimate = new("a3e1f6c2-7b4d-4e9a-9c1b-6d2f8e0a5b31");
    public static readonly Guid MixonHigh = new("b4f2a7d3-8c5e-4fab-8d2c-7e3a9f1b6c42");

    public static readonly Guid SubButtons = new("4f971e89-eebd-4455-a8de-9e59040e7347");
    public static readonly Guid LidAction = new("5ca83367-6e45-459f-a27b-476b1d01c936");
    public static readonly Guid PowerButtonAction = new("7648efa3-dd9c-4e3e-b566-50f929386280");
    public static readonly Guid SubUsb = new("2a737441-1930-4402-8d77-b2bebba308a3");
    public static readonly Guid UsbSelectiveSuspend = new("48e6b7a6-50f5-4782-a5d4-53bb8f07e226");
    public static readonly Guid SubEnergySaver = new("de830923-a562-41af-a086-e3a2c6bad2da");
    public static readonly Guid EnergySaverThreshold = new("e69653ca-cf7f-4f05-aa73-cb833fa90ad4");
    public static readonly Guid SubProcessor = new("54533251-82be-4824-96c1-47b60b740d00");
    public static readonly Guid ProcessorMax = new("bc5038f7-23e0-4960-96da-33abaf5935ec");
    public static readonly Guid PerfBoostMode = new("be337238-0d82-4146-a960-4f3749d470c7");
    public static readonly Guid SubVideo = new("7516b95f-f776-4464-8c53-06167f40cc99");
    public static readonly Guid VideoIdle = new("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e");
    public static readonly Guid SubSleep = new("238c9fa8-0aad-41ed-83f4-97be242c8f20");
    public static readonly Guid StandbyIdle = new("29f6c1db-86da-48c5-9fdb-f2b67b1f44da");
    public static readonly Guid HibernateIdle = new("9d7815a6-7ee4-497e-8888-515a05f02364");
    public static readonly Guid SubBattery = new("e73a048d-bf27-4f12-9731-8b2076e8891f");
    public static readonly Guid CriticalBatteryAction = new("637ea02f-bbcb-4015-8e2c-a1c7b9c0b546");
    public static readonly Guid SubWireless = new("19cbb8fa-5279-450e-9fac-8a3d5fedd0c1");
    public static readonly Guid WirelessPowerSaving = new("12bbebe6-58d6-4636-95bb-3217ef867c1a");
}

/// <summary>Sets the AC and/or DC index of a power setting on the active power plan.</summary>
public sealed class PowerSettingAction : TweakAction
{
    public PowerSettingAction(string settingLabel, Guid subgroup, Guid setting, uint? ac, uint? dc, uint? defaultAc, uint? defaultDc)
    {
        SettingLabel = settingLabel;
        Subgroup = subgroup;
        Setting = setting;
        Ac = ac;
        Dc = dc;
        DefaultAc = defaultAc;
        DefaultDc = defaultDc;
    }

    public string SettingLabel { get; }

    public Guid Subgroup { get; }

    public Guid Setting { get; }

    public uint? Ac { get; }

    public uint? Dc { get; }

    public uint? DefaultAc { get; }

    public uint? DefaultDc { get; }

    public override string Signature => $"power|{Subgroup}|{Setting}|{(Ac.HasValue ? "ac" : string.Empty)}{(Dc.HasValue ? "dc" : string.Empty)}";

    public override string KindLabel => "Power";

    protected override IReadOnlyList<string>? StateKeys { get; } = new[] { "ac", "dc" };

    public override string Describe()
    {
        var parts = new List<string>();
        if (Ac.HasValue)
        {
            parts.Add($"plugged in = {Ac}");
        }

        if (Dc.HasValue)
        {
            parts.Add($"on battery = {Dc}");
        }

        return $"Active power plan: {SettingLabel} ({Setting}): {string.Join(", ", parts)}";
    }

    public override string DescribeRevert() => "Restores the original plugged-in / on-battery values on the plan that was active.";

    public override async Task<ActionState> DetectAsync(TweakContext context)
    {
        var power = context.Platform.Power;
        var scheme = await power.GetActiveSchemeAsync(context.Token).ConfigureAwait(false);
        if (scheme is null)
        {
            return ActionState.Unavailable("No active power plan found");
        }

        var values = await power.GetValueAsync(scheme.Value, Subgroup, Setting, context.Token).ConfigureAwait(false);
        if (values.Ac is null && values.Dc is null)
        {
            return ActionState.Unavailable($"Power setting {SettingLabel} is not available on this device");
        }

        var applied = (!Ac.HasValue || values.Ac == Ac) && (!Dc.HasValue || values.Dc == Dc);
        return ActionState.From(applied);
    }

    public override async Task<ActionSnapshot> CaptureAsync(TweakContext context)
    {
        var power = context.Platform.Power;
        var scheme = await power.GetActiveSchemeAsync(context.Token).ConfigureAwait(false) ?? PowerGuids.Balanced;
        var values = await power.GetValueAsync(scheme, Subgroup, Setting, context.Token).ConfigureAwait(false);
        var data = new JsonObject
        {
            ["scheme"] = scheme.ToString(),
            ["ac"] = values.Ac,
            ["dc"] = values.Dc,
        };
        return Snapshot($"Power plan {scheme}: {SettingLabel} AC={values.Ac?.ToString(CultureInfo.InvariantCulture) ?? "?"} DC={values.Dc?.ToString(CultureInfo.InvariantCulture) ?? "?"}", data);
    }

    public override async Task ApplyAsync(TweakContext context)
    {
        var power = context.Platform.Power;
        var scheme = await power.GetActiveSchemeAsync(context.Token).ConfigureAwait(false)
            ?? throw new InvalidOperationException("No active power plan found.");
        await SetAsync(context, scheme, Ac, Dc).ConfigureAwait(false);
    }

    public override async Task RestoreAsync(TweakContext context, ActionSnapshot snapshot)
    {
        var scheme = Guid.TryParse(snapshot.Data["scheme"]?.GetValue<string>(), out var parsed)
            ? parsed
            : await context.Platform.Power.GetActiveSchemeAsync(context.Token).ConfigureAwait(false) ?? PowerGuids.Balanced;
        var schemes = await context.Platform.Power.ListSchemesAsync(context.Token).ConfigureAwait(false);
        if (!schemes.Any(s => s.Id == scheme))
        {
            context.Log.Warn($"Power plan {scheme} no longer exists; {SettingLabel} was not restored.");
            return;
        }

        var ac = Ac.HasValue ? ReadUInt(snapshot.Data["ac"]) : null;
        var dc = Dc.HasValue ? ReadUInt(snapshot.Data["dc"]) : null;
        await SetAsync(context, scheme, ac, dc).ConfigureAwait(false);
    }

    public override async Task RevertToDefaultAsync(TweakContext context)
    {
        var scheme = await context.Platform.Power.GetActiveSchemeAsync(context.Token).ConfigureAwait(false)
            ?? throw new InvalidOperationException("No active power plan found.");
        await SetAsync(context, scheme, Ac.HasValue ? DefaultAc : null, Dc.HasValue ? DefaultDc : null).ConfigureAwait(false);
    }

    private static uint? ReadUInt(JsonNode? node) => node is null ? null : node.GetValue<uint>();

    private async Task SetAsync(TweakContext context, Guid scheme, uint? ac, uint? dc)
    {
        var power = context.Platform.Power;
        if (ac.HasValue)
        {
            await power.SetValueAsync(scheme, Subgroup, Setting, true, ac.Value, context.Token).ConfigureAwait(false);
        }

        if (dc.HasValue)
        {
            await power.SetValueAsync(scheme, Subgroup, Setting, false, dc.Value, context.Token).ConfigureAwait(false);
        }

        var active = await power.GetActiveSchemeAsync(context.Token).ConfigureAwait(false);
        if (active == scheme)
        {
            await power.SetActiveSchemeAsync(scheme, context.Token).ConfigureAwait(false);
        }
    }
}

/// <summary>Creates a power plan by duplicating a built-in scheme and activates it.</summary>
public sealed class PowerPlanAction : TweakAction
{
    public PowerPlanAction(string planName, Guid sourceScheme, Guid planId)
    {
        PlanName = planName;
        SourceScheme = sourceScheme;
        PlanId = planId;
    }

    public string PlanName { get; }

    public Guid SourceScheme { get; }

    public Guid PlanId { get; }

    public override string Signature => "powerplan|active";

    public override string KindLabel => "Power";

    public override string Describe() =>
        $"powercfg -duplicatescheme {SourceScheme} {PlanId} (named \"{PlanName}\") and powercfg /setactive {PlanId}";

    public override string DescribeRevert() => "Activates the previously active power plan again and deletes the plan created by MixonTweaks.";

    public override async Task<ActionState> DetectAsync(TweakContext context)
    {
        var active = await context.Platform.Power.GetActiveSchemeAsync(context.Token).ConfigureAwait(false);
        return ActionState.From(active == PlanId);
    }

    public override async Task<ActionSnapshot> CaptureAsync(TweakContext context)
    {
        var power = context.Platform.Power;
        var active = await power.GetActiveSchemeAsync(context.Token).ConfigureAwait(false) ?? PowerGuids.Balanced;
        var schemes = await power.ListSchemesAsync(context.Token).ConfigureAwait(false);
        var activeName = schemes.FirstOrDefault(s => s.Id == active)?.Name ?? active.ToString();
        var data = new JsonObject { ["previous"] = active.ToString() };
        return Snapshot($"Active power plan: {activeName} ({active})", data);
    }

    public override async Task ApplyAsync(TweakContext context)
    {
        var power = context.Platform.Power;
        var schemes = await power.ListSchemesAsync(context.Token).ConfigureAwait(false);
        if (!schemes.Any(s => s.Id == PlanId))
        {
            await power.DuplicateSchemeAsync(SourceScheme, PlanId, PlanName, context.Token).ConfigureAwait(false);
        }

        await power.SetActiveSchemeAsync(PlanId, context.Token).ConfigureAwait(false);
    }

    public override async Task RestoreAsync(TweakContext context, ActionSnapshot snapshot)
    {
        var previous = Guid.TryParse(snapshot.Data["previous"]?.GetValue<string>(), out var parsed) ? parsed : PowerGuids.Balanced;
        await ActivateAndCleanUpAsync(context, previous).ConfigureAwait(false);
    }

    public override Task RevertToDefaultAsync(TweakContext context) => ActivateAndCleanUpAsync(context, PowerGuids.Balanced);

    private async Task ActivateAndCleanUpAsync(TweakContext context, Guid target)
    {
        var power = context.Platform.Power;
        var schemes = await power.ListSchemesAsync(context.Token).ConfigureAwait(false);
        if (target == PlanId || !schemes.Any(s => s.Id == target))
        {
            target = PowerGuids.Balanced;
        }

        await power.SetActiveSchemeAsync(target, context.Token).ConfigureAwait(false);

        // Only plans created by MixonTweaks are removed; never a plan the user owned before.
        foreach (var own in new[] { PowerGuids.MixonUltimate, PowerGuids.MixonHigh })
        {
            if (own != target && schemes.Any(s => s.Id == own))
            {
                await power.DeleteSchemeAsync(own, context.Token).ConfigureAwait(false);
            }
        }
    }
}
