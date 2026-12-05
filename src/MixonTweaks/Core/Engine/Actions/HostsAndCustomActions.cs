using System.Text;
using System.Text.Json.Nodes;

namespace MixonTweaks.Core.Engine.Actions;

/// <summary>
/// Adds a marked block of "0.0.0.0 domain" lines to the hosts file. The original hosts file is copied
/// to the backup folder first. Revert removes exactly the marked block and leaves other edits untouched.
/// </summary>
public sealed class HostsBlockAction : TweakAction
{
    public const string BeginMarker = "# >>> MixonTweaks telemetry block (do not edit inside this block) >>>";
    public const string EndMarker = "# <<< MixonTweaks telemetry block <<<";

    public HostsBlockAction(IReadOnlyList<string> domains)
    {
        Domains = domains;
    }

    public IReadOnlyList<string> Domains { get; }

    public override string Signature => "hosts|mixontweaks-block";

    public override string KindLabel => "Hosts file";

    protected override IReadOnlyList<string>? StateKeys { get; } = new[] { "hadBlock" };

    public override string Describe() => $"Adds {Domains.Count} entries to the hosts file: {string.Join(", ", Domains.Select(d => $"0.0.0.0 {d}"))}";

    public override string DescribeRevert() => "Removes the MixonTweaks block from the hosts file (the original file is also kept in Backups/Hosts).";

    public override Task<ActionState> DetectAsync(TweakContext context)
    {
        var content = SafeRead(context);
        if (content is null)
        {
            return Task.FromResult(ActionState.Unavailable("The hosts file could not be read"));
        }

        return Task.FromResult(ActionState.From(content.Contains(BeginMarker, StringComparison.Ordinal)));
    }

    /// <summary>Reads only: the copy of the hosts file is made by <see cref="ApplyAsync"/>, right before it is changed.</summary>
    public override Task<ActionSnapshot> CaptureAsync(TweakContext context)
    {
        var content = SafeRead(context) ?? string.Empty;
        var data = new JsonObject
        {
            ["hadBlock"] = content.Contains(BeginMarker, StringComparison.Ordinal),
            ["lines"] = content.Split('\n').Length,
        };
        return Task.FromResult(Snapshot($"Hosts file: {content.Split('\n').Length} lines, MixonTweaks block {(data["hadBlock"]!.GetValue<bool>() ? "present" : "not present")}", data));
    }

    public override Task ApplyAsync(TweakContext context)
    {
        var original = context.Platform.Hosts.Read();
        var folder = Path.Combine(context.Options.BackupDirectory, "Hosts");
        Directory.CreateDirectory(folder);
        var copy = Path.Combine(folder, $"hosts_before_{DateTime.Now:yyyy-MM-dd_HH-mm-ss-fff}.txt");
        File.WriteAllText(copy, original, new UTF8Encoding(false));
        context.Log.Info($"  Hosts file copied to {copy} before the change.");
        var content = RemoveBlock(original);
        var builder = new StringBuilder(content.TrimEnd('\r', '\n'));
        builder.Append("\r\n\r\n").Append(BeginMarker).Append("\r\n");
        foreach (var domain in Domains)
        {
            builder.Append("0.0.0.0 ").Append(domain).Append("\r\n");
        }

        builder.Append(EndMarker).Append("\r\n");
        context.Platform.Hosts.Write(builder.ToString());
        return Task.CompletedTask;
    }

    public override Task RestoreAsync(TweakContext context, ActionSnapshot snapshot)
    {
        context.Platform.Hosts.Write(RemoveBlock(context.Platform.Hosts.Read()));
        return Task.CompletedTask;
    }

    public override Task RevertToDefaultAsync(TweakContext context) => RestoreAsync(context, Snapshot(string.Empty, new JsonObject()));

    /// <summary>Removes the marked block (if present) and returns the remaining text.</summary>
    public static string RemoveBlock(string content)
    {
        var start = content.IndexOf(BeginMarker, StringComparison.Ordinal);
        if (start < 0)
        {
            return content;
        }

        var end = content.IndexOf(EndMarker, start, StringComparison.Ordinal);
        end = end < 0 ? content.Length : end + EndMarker.Length;
        var before = content[..start].TrimEnd('\r', '\n', ' ');
        var after = content[end..].TrimStart('\r', '\n');
        var result = before + "\r\n";
        if (after.Length > 0)
        {
            result += after;
        }

        return result;
    }

    private static string? SafeRead(TweakContext context)
    {
        try
        {
            return context.Platform.Hosts.Read();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            context.Log.Warn($"Could not read the hosts file: {ex.Message}");
            return null;
        }
    }
}

/// <summary>An action implemented with delegates (commands, PowerShell, computed values).</summary>
public sealed class CustomAction : TweakAction
{
    public required string Key { get; init; }

    public required string Label { get; init; }

    public required string Description { get; init; }

    public required string RevertDescription { get; init; }

    public required Func<TweakContext, Task<ActionState>> Detect { get; init; }

    public required Func<TweakContext, Task<(string Summary, JsonObject Data)>> Capture { get; init; }

    public required Func<TweakContext, Task> Apply { get; init; }

    public required Func<TweakContext, JsonObject, Task> Restore { get; init; }

    public required Func<TweakContext, Task> Default { get; init; }

    public override string Signature => $"custom|{Key}".ToLowerInvariant();

    public override string KindLabel => Label;

    public override string Describe() => Description;

    public override string DescribeRevert() => RevertDescription;

    public override Task<ActionState> DetectAsync(TweakContext context) => Detect(context);

    public override async Task<ActionSnapshot> CaptureAsync(TweakContext context)
    {
        var (summary, data) = await Capture(context).ConfigureAwait(false);
        return Snapshot(summary, data);
    }

    public override Task ApplyAsync(TweakContext context) => Apply(context);

    public override Task RestoreAsync(TweakContext context, ActionSnapshot snapshot) => Restore(context, snapshot.Data);

    public override Task RevertToDefaultAsync(TweakContext context) => Default(context);
}
