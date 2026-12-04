using System.Text.Json.Nodes;
using MixonTweaks.Core.Platform;

namespace MixonTweaks.Core.Engine.Actions;

/// <summary>Enables or disables a Windows optional feature with DISM.</summary>
public sealed class OptionalFeatureAction : TweakAction
{
    public OptionalFeatureAction(string featureName, bool enable)
    {
        FeatureName = featureName;
        Enable = enable;
    }

    public string FeatureName { get; }

    public bool Enable { get; }

    public override string Signature => $"feature|{FeatureName}".ToLowerInvariant();

    public override string KindLabel => "Feature";

    public override string Describe() =>
        $"DISM /Online /{(Enable ? "Enable" : "Disable")}-Feature /FeatureName:{FeatureName}{(Enable ? " /All" : string.Empty)} /NoRestart";

    public override string DescribeRevert() => "Puts the feature back into its original state with DISM.";

    public override async Task<ActionState> DetectAsync(TweakContext context)
    {
        var features = await context.Platform.Features.GetFeaturesAsync(false, context.Token).ConfigureAwait(false);
        if (!features.TryGetValue(FeatureName, out var state) || state == FeatureState.Absent)
        {
            return ActionState.Unavailable($"Feature {FeatureName} is not available on this edition/version");
        }

        return ActionState.From(state == (Enable ? FeatureState.Enabled : FeatureState.Disabled));
    }

    public override async Task<ActionSnapshot> CaptureAsync(TweakContext context)
    {
        var features = await context.Platform.Features.GetFeaturesAsync(false, context.Token).ConfigureAwait(false);
        var state = features.TryGetValue(FeatureName, out var s) ? s : FeatureState.Absent;
        return Snapshot($"Feature {FeatureName}: {state}", new JsonObject { ["state"] = state.ToString() });
    }

    public override Task ApplyAsync(TweakContext context) => SetAsync(context, Enable);

    public override Task RestoreAsync(TweakContext context, ActionSnapshot snapshot)
    {
        var text = snapshot.Data["state"]?.GetValue<string>();
        if (text is null || !Enum.TryParse<FeatureState>(text, out var state) || state == FeatureState.Absent)
        {
            return Task.CompletedTask;
        }

        return SetAsync(context, state == FeatureState.Enabled);
    }

    public override Task RevertToDefaultAsync(TweakContext context) => SetAsync(context, !Enable);

    private async Task SetAsync(TweakContext context, bool enable)
    {
        var features = context.Platform.Features;
        var current = await features.GetFeaturesAsync(false, context.Token).ConfigureAwait(false);
        if (current.TryGetValue(FeatureName, out var state) && state == (enable ? FeatureState.Enabled : FeatureState.Disabled))
        {
            return;
        }

        var code = await features.SetFeatureAsync(FeatureName, enable, context.Output, context.Token).ConfigureAwait(false);
        context.Token.ThrowIfCancellationRequested();
        if (code == 3010)
        {
            context.RequestRestart();
        }
        else if (code != 0)
        {
            throw new InvalidOperationException($"DISM returned exit code {code} for feature {FeatureName}.");
        }

        await features.GetFeaturesAsync(true, context.Token).ConfigureAwait(false);
    }
}

/// <summary>Adds or removes a Windows capability (Features on Demand) with DISM.</summary>
public sealed class CapabilityAction : TweakAction
{
    public CapabilityAction(string capabilityName, bool install)
    {
        CapabilityName = capabilityName;
        Install = install;
    }

    /// <summary>Full capability name, e.g. OpenSSH.Server~~~~0.0.1.0.</summary>
    public string CapabilityName { get; }

    public bool Install { get; }

    public override string Signature => $"capability|{CapabilityName}".ToLowerInvariant();

    public override string KindLabel => "Capability";

    public override string Describe() =>
        $"DISM /Online /{(Install ? "Add" : "Remove")}-Capability /CapabilityName:{CapabilityName} /NoRestart{(Install ? " (downloaded from Windows Update)" : string.Empty)}";

    public override string DescribeRevert() => "Puts the capability back into its original state with DISM.";

    public override async Task<ActionState> DetectAsync(TweakContext context)
    {
        var caps = await context.Platform.Features.GetCapabilitiesAsync(false, context.Token).ConfigureAwait(false);
        if (!caps.TryGetValue(CapabilityName, out var state))
        {
            return ActionState.Unavailable($"Capability {CapabilityName} is not offered on this version");
        }

        return ActionState.From(Install ? state == FeatureState.Enabled : state != FeatureState.Enabled);
    }

    public override async Task<ActionSnapshot> CaptureAsync(TweakContext context)
    {
        var caps = await context.Platform.Features.GetCapabilitiesAsync(false, context.Token).ConfigureAwait(false);
        var state = caps.TryGetValue(CapabilityName, out var s) ? s : FeatureState.Absent;
        return Snapshot($"Capability {CapabilityName}: {(state == FeatureState.Enabled ? "installed" : "not installed")}", new JsonObject { ["installed"] = state == FeatureState.Enabled });
    }

    public override Task ApplyAsync(TweakContext context) => SetAsync(context, Install);

    public override Task RestoreAsync(TweakContext context, ActionSnapshot snapshot) =>
        SetAsync(context, snapshot.Data["installed"]?.GetValue<bool>() == true);

    public override Task RevertToDefaultAsync(TweakContext context) => SetAsync(context, !Install);

    private async Task SetAsync(TweakContext context, bool install)
    {
        var features = context.Platform.Features;
        var caps = await features.GetCapabilitiesAsync(false, context.Token).ConfigureAwait(false);
        if (caps.TryGetValue(CapabilityName, out var state) && (state == FeatureState.Enabled) == install)
        {
            return;
        }

        var code = await features.SetCapabilityAsync(CapabilityName, install, context.Output, context.Token).ConfigureAwait(false);
        context.Token.ThrowIfCancellationRequested();
        if (code == 3010)
        {
            context.RequestRestart();
        }
        else if (code != 0)
        {
            throw new InvalidOperationException($"DISM returned exit code {code} for capability {CapabilityName}.");
        }

        await features.GetCapabilitiesAsync(true, context.Token).ConfigureAwait(false);
    }
}
