using MixonTweaks.Core.Logging;
using MixonTweaks.Core.Platform;

namespace MixonTweaks.Core.Engine;

/// <summary>Progress of a batch operation.</summary>
public sealed record BatchProgress(int Done, int Total, string CurrentName);

/// <summary>Summary shown after an operation.</summary>
public sealed class BatchSummary
{
    public required bool IsApply { get; init; }

    public List<OperationResult> Results { get; } = new();

    public bool Cancelled { get; set; }

    public int Succeeded => Results.Count(r => r.Outcome == OperationOutcome.Succeeded);

    public int Failed => Results.Count(r => r.Outcome == OperationOutcome.Failed);

    public int Skipped => Results.Count(r => r.Outcome == OperationOutcome.Skipped);

    public RestartKind Restart => Results
        .Where(r => r.Outcome == OperationOutcome.Succeeded)
        .Select(r => r.Restart)
        .DefaultIfEmpty(RestartKind.None)
        .Max();
}

/// <summary>Runs apply or revert for a list of tweaks, one after another.</summary>
public sealed class BatchRunner
{
    private readonly TweakEngine _engine;
    private readonly ILogger _log;

    public BatchRunner(TweakEngine engine, ILogger log)
    {
        _engine = engine;
        _log = log;
    }

    public async Task<BatchSummary> RunAsync(IReadOnlyList<TweakDefinition> tweaks, bool apply, IProgress<BatchProgress>? progress, CancellationToken token, Action<string>? output = null)
    {
        var summary = new BatchSummary { IsApply = apply };
        _log.Info($"===== {(apply ? "Apply" : "Revert")} {tweaks.Count} tweak(s) =====");
        for (var i = 0; i < tweaks.Count; i++)
        {
            var tweak = tweaks[i];
            progress?.Report(new BatchProgress(i, tweaks.Count, tweak.Name));
            if (token.IsCancellationRequested)
            {
                summary.Cancelled = true;
                break;
            }

            OperationResult result;
            try
            {
                result = apply
                    ? await _engine.ApplyAsync(tweak, token, output).ConfigureAwait(false)
                    : await _engine.RevertAsync(tweak, token, output).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                result = new OperationResult(tweak.Id, tweak.Name, OperationOutcome.Cancelled, "Cancelled.", RestartKind.None);
            }
            catch (Exception ex)
            {
                _log.Error($"Unexpected error for {tweak.Id}", ex);
                result = new OperationResult(tweak.Id, tweak.Name, OperationOutcome.Failed, ex.Message, RestartKind.None);
            }

            summary.Results.Add(result);
            if (result.Outcome == OperationOutcome.Cancelled)
            {
                summary.Cancelled = true;
                break;
            }
        }

        progress?.Report(new BatchProgress(tweaks.Count, tweaks.Count, string.Empty));
        _log.Info($"===== Finished: {summary.Succeeded} succeeded, {summary.Failed} failed, {summary.Skipped} skipped{(summary.Cancelled ? ", cancelled" : string.Empty)} =====");
        return summary;
    }
}

/// <summary>Result of creating a restore point.</summary>
public enum RestorePointOutcome
{
    Created,
    ProtectionDisabled,
    Failed,
}

/// <summary>Creates System Restore points, handling the 24 hour limit and disabled System Protection.</summary>
public sealed class RestorePointService
{
    public const string FrequencyKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore";
    public const string FrequencyValue = "SystemRestorePointCreationFrequency";
    private const string SppClientsKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SPP\Clients";
    private const string SppClientValue = "{09F7EDC5-294E-4180-AF6A-FB0E6A0E9513}";

    private readonly IRegistry _registry;
    private readonly ICommandRunner _commands;
    private readonly ILogger _log;

    public RestorePointService(IRegistry registry, ICommandRunner commands, ILogger log)
    {
        _registry = registry;
        _commands = commands;
        _log = log;
    }

    /// <summary>True when System Protection is turned on for at least one volume.</summary>
    public bool IsProtectionEnabled()
    {
        var value = _registry.GetValue(RegHive.LocalMachine, SppClientsKey, SppClientValue);
        return value?.Lines?.Any(l => !string.IsNullOrWhiteSpace(l)) == true;
    }

    public async Task<(RestorePointOutcome Outcome, string Message)> CreateAsync(string description, bool enableProtection, CancellationToken token)
    {
        if (!IsProtectionEnabled())
        {
            if (!enableProtection)
            {
                return (RestorePointOutcome.ProtectionDisabled, "System Protection is turned off.");
            }

            _log.Info("Turning on System Protection for the system drive.");
            var enable = await _commands.RunAsync(
                CommandSpec.PowerShell("Enable-ComputerRestore -Drive ($env:SystemDrive + '\\') -ErrorAction Stop; 'ENABLED'", "Enable-ComputerRestore"),
                token).ConfigureAwait(false);
            if (enable.ExitCode != 0 || !enable.StdOut.Contains("ENABLED", StringComparison.Ordinal))
            {
                return (RestorePointOutcome.Failed, $"System Protection could not be turned on: {enable.Combined.Trim()}");
            }
        }

        // Windows only creates one restore point per 24 hours by default. The documented
        // SystemRestorePointCreationFrequency value lifts that limit; the original is restored afterwards.
        var original = _registry.GetValue(RegHive.LocalMachine, FrequencyKey, FrequencyValue);
        _registry.SetValue(RegHive.LocalMachine, FrequencyKey, FrequencyValue, RegValue.DWord(0));
        try
        {
            var safe = description.Replace("'", "''", StringComparison.Ordinal);
            var script =
                "$ErrorActionPreference='Stop';" +
                "$before=@(Get-ComputerRestorePoint -ErrorAction SilentlyContinue).Count;" +
                $"Checkpoint-Computer -Description '{safe}' -RestorePointType 'MODIFY_SETTINGS';" +
                "$after=@(Get-ComputerRestorePoint -ErrorAction SilentlyContinue).Count;" +
                "if($after -gt $before){'CREATED'}else{'NOT_CREATED'}";
            var result = await _commands.RunAsync(CommandSpec.PowerShell(script, "Checkpoint-Computer"), token).ConfigureAwait(false);
            if (result.ExitCode == 0 && result.StdOut.Contains("CREATED", StringComparison.Ordinal) && !result.StdOut.Contains("NOT_CREATED", StringComparison.Ordinal))
            {
                return (RestorePointOutcome.Created, "Restore point created.");
            }

            return (RestorePointOutcome.Failed, string.IsNullOrWhiteSpace(result.Combined) ? $"Exit code {result.ExitCode}" : result.Combined.Trim());
        }
        finally
        {
            if (original is null)
            {
                _registry.DeleteValue(RegHive.LocalMachine, FrequencyKey, FrequencyValue);
            }
            else
            {
                _registry.SetValue(RegHive.LocalMachine, FrequencyKey, FrequencyValue, original);
            }
        }
    }
}
