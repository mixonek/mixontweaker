using System.Text.Json.Nodes;
using MixonTweaks.Core.Platform;

namespace MixonTweaks.Core.Engine.Actions;

/// <summary>
/// A follow-up command that makes a change take effect (for example restarting a service or
/// refreshing a policy). It runs on apply and its counterpart runs on revert. It does not decide
/// whether the tweak counts as applied; the other actions of the tweak do.
/// </summary>
public sealed class CommandAction : TweakAction
{
    public CommandAction(string key, CommandSpec apply, CommandSpec? revert, params int[] okCodes)
    {
        Key = key;
        ApplyCommand = apply;
        RevertCommand = revert;
        OkCodes = okCodes.Length == 0 ? new[] { 0 } : okCodes;
        CountsForStatus = false;
    }

    public string Key { get; }

    public CommandSpec ApplyCommand { get; }

    public CommandSpec? RevertCommand { get; }

    public IReadOnlyList<int> OkCodes { get; }

    public override string Signature => $"cmd|{Key}".ToLowerInvariant();

    public override string KindLabel => "Command";

    public override string Describe() => $"Runs: {ApplyCommand.Describe()}";

    public override string DescribeRevert() => RevertCommand is null ? "Nothing to undo for this step." : $"Runs: {RevertCommand.Describe()}";

    public override Task<ActionState> DetectAsync(TweakContext context) => Task.FromResult(ActionState.NotApplied);

    public override Task<ActionSnapshot> CaptureAsync(TweakContext context) =>
        Task.FromResult(Snapshot($"Command step {Key}", new JsonObject()));

    public override async Task ApplyAsync(TweakContext context) =>
        await context.RunCheckedAsync(ApplyCommand, OkCodes.ToArray()).ConfigureAwait(false);

    public override Task RestoreAsync(TweakContext context, ActionSnapshot snapshot) => RevertToDefaultAsync(context);

    public override async Task RevertToDefaultAsync(TweakContext context)
    {
        if (RevertCommand is not null)
        {
            await context.RunCheckedAsync(RevertCommand, OkCodes.ToArray()).ConfigureAwait(false);
        }
    }
}
