using MixonTweaks.Core.Engine.Actions;
using MixonTweaks.Core.Logging;
using MixonTweaks.Core.Platform;

namespace MixonTweaks.Core.Engine;

/// <summary>Detected state of a tweak.</summary>
public enum TweakStatusKind
{
    Unknown,
    Applied,
    NotApplied,
    Partial,
    NotAvailable,
    Error,
}

public sealed record TweakStatus(TweakStatusKind Kind, string? Detail = null)
{
    public static TweakStatus Unknown { get; } = new(TweakStatusKind.Unknown);

    public string Text => Kind switch
    {
        TweakStatusKind.Applied => "Applied",
        TweakStatusKind.NotApplied => "Not applied",
        TweakStatusKind.Partial => "Partial",
        TweakStatusKind.NotAvailable => "Not available",
        TweakStatusKind.Error => "Error",
        _ => "Checking…",
    };
}

/// <summary>Outcome of applying or reverting one tweak.</summary>
public enum OperationOutcome
{
    Succeeded,
    Failed,
    Skipped,
    Cancelled,
}

public sealed record OperationResult(string TweakId, string TweakName, OperationOutcome Outcome, string Message, RestartKind Restart);

/// <summary>
/// Applies, reverts and detects tweaks. Captures the original state before any change, rolls back on
/// failure or cancellation and logs BEFORE/AFTER values of every action.
/// </summary>
public sealed class TweakEngine
{
    private readonly PlatformServices _platform;
    private readonly BackupStore _backups;
    private readonly IReadOnlyList<TweakDefinition> _catalog;
    private readonly Dictionary<string, TweakDefinition> _byId;
    private readonly ILogger _log;
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public TweakEngine(PlatformServices platform, BackupStore backups, IReadOnlyList<TweakDefinition> catalog, SystemProfile profile, EngineOptions options, ILogger log)
    {
        _platform = platform;
        _backups = backups;
        _catalog = catalog;
        _byId = catalog.ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
        Profile = profile;
        Options = options;
        _log = log;
    }

    public SystemProfile Profile { get; }

    public EngineOptions Options { get; }

    public BackupStore Backups => _backups;

    public IReadOnlyList<TweakDefinition> Catalog => _catalog;

    public TweakDefinition? Find(string id) => _byId.TryGetValue(id, out var t) ? t : null;

    /// <summary>Returns why a tweak cannot be used on this system, or null when it can.</summary>
    public string? AvailabilityProblem(TweakDefinition tweak)
    {
        if (Profile.Build < tweak.MinBuild)
        {
            return tweak.MinBuild >= 22000 && !Profile.IsWindows11 ? "Requires Windows 11" : $"Requires Windows build {tweak.MinBuild} or newer";
        }

        if (Profile.Build > tweak.MaxBuild)
        {
            return tweak.MaxBuild < 22000 ? "Only for Windows 10" : $"Only for Windows builds up to {tweak.MaxBuild}";
        }

        if (tweak.Device == DeviceScope.LaptopOnly && !Profile.HasBattery)
        {
            return "Laptops only (no battery detected)";
        }

        if (tweak.Device == DeviceScope.DesktopOnly && Profile.HasBattery)
        {
            return "Desktops only (a battery was detected)";
        }

        if (tweak.Edition == EditionRequirement.NotHome && Profile.IsHome)
        {
            return "Not supported by Windows Home";
        }

        if (tweak.Edition == EditionRequirement.EnterpriseOrEducation && !Profile.IsEnterpriseOrEducation)
        {
            return "Honored only by Enterprise and Education editions";
        }

        if (!tweak.Actions.Any(a => a.AppliesTo(Profile)))
        {
            return "Not applicable to this Windows version";
        }

        return null;
    }

    public TweakContext CreateContext(CancellationToken token, Action<string>? output) => new(_platform, Profile, _log, Options, token, output);

    public async Task<TweakStatus> DetectAsync(TweakDefinition tweak, CancellationToken token)
    {
        var problem = AvailabilityProblem(tweak);
        if (problem is not null)
        {
            return new TweakStatus(TweakStatusKind.NotAvailable, problem);
        }

        var context = CreateContext(token, null);
        var applied = 0;
        var notApplied = 0;
        string? reason = null;
        foreach (var action in tweak.Actions.Where(a => a.AppliesTo(Profile) && a.CountsForStatus))
        {
            token.ThrowIfCancellationRequested();
            ActionState state;
            try
            {
                state = await action.DetectAsync(context).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _log.Warn($"Detect failed for {tweak.Id} ({action.Describe()}): {ex.Message}");
                return new TweakStatus(TweakStatusKind.Error, ex.Message);
            }

            switch (state.Kind)
            {
                case ActionStateKind.Applied:
                    applied++;
                    break;
                case ActionStateKind.NotApplied:
                    notApplied++;
                    break;
                case ActionStateKind.Absent when _backups.Has(tweak.Id):
                    applied++;
                    break;
                default:
                    reason ??= state.Detail;
                    break;
            }
        }

        if (applied + notApplied == 0)
        {
            return new TweakStatus(TweakStatusKind.NotAvailable, reason ?? "Not available on this system");
        }

        if (notApplied == 0)
        {
            return new TweakStatus(TweakStatusKind.Applied);
        }

        return applied == 0 ? new TweakStatus(TweakStatusKind.NotApplied) : new TweakStatus(TweakStatusKind.Partial);
    }

    public async Task<OperationResult> ApplyAsync(TweakDefinition tweak, CancellationToken token, Action<string>? output = null)
    {
        var problem = AvailabilityProblem(tweak);
        if (problem is not null)
        {
            _log.Info($"SKIP apply {tweak.Id}: {problem}");
            return Result(tweak, OperationOutcome.Skipped, problem);
        }

        await _writeLock.WaitAsync(token).ConfigureAwait(false);
        try
        {
            await RevertReplacedSiblingsAsync(tweak, token, output).ConfigureAwait(false);
            return await ApplyCoreAsync(tweak, token, output).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task<OperationResult> RevertAsync(TweakDefinition tweak, CancellationToken token, Action<string>? output = null)
    {
        await _writeLock.WaitAsync(token).ConfigureAwait(false);
        try
        {
            return await RevertCoreAsync(tweak, token, output).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    /// <summary>
    /// Options of an exclusive group are alternatives (e.g. "Launch Explorer to This PC" / "to Downloads").
    /// A sibling that changed something this tweak does not touch is reverted first; a sibling whose
    /// changes are all covered by this tweak hands its original values over instead (see ApplyCoreAsync).
    /// </summary>
    private async Task RevertReplacedSiblingsAsync(TweakDefinition tweak, CancellationToken token, Action<string>? output)
    {
        if (tweak.ExclusiveGroup is null)
        {
            return;
        }

        var signatures = tweak.Actions.Where(a => a.AppliesTo(Profile)).Select(a => a.Signature).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var sibling in _catalog.Where(t => t.Id != tweak.Id && t.ExclusiveGroup == tweak.ExclusiveGroup))
        {
            var backup = _backups.Get(sibling.Id);
            if (backup is null || backup.Actions.All(a => signatures.Contains(a.Signature)))
            {
                continue;
            }

            _log.Info($"  {sibling.Id} is an alternative to {tweak.Id}; reverting it first.");
            var result = await RevertCoreAsync(sibling, token, output).ConfigureAwait(false);
            if (result.Outcome is OperationOutcome.Failed or OperationOutcome.Cancelled)
            {
                _log.Warn($"  {sibling.Id} could not be reverted ({result.Message}); continuing.");
            }
        }
    }

    private async Task<OperationResult> ApplyCoreAsync(TweakDefinition tweak, CancellationToken token, Action<string>? output)
    {
        token.ThrowIfCancellationRequested();
        _log.Info($"APPLY {tweak.Id} – {tweak.Name}");
        var context = CreateContext(token, output);
        var existing = _backups.Get(tweak.Id);
        var siblings = tweak.ExclusiveGroup is null
            ? new List<TweakBackup>()
            : _catalog.Where(t => t.Id != tweak.Id && t.ExclusiveGroup == tweak.ExclusiveGroup)
                .Select(t => _backups.Get(t.Id))
                .OfType<TweakBackup>()
                .ToList();

        var toApply = new List<TweakAction>();
        var snapshots = new List<ActionSnapshot>();
        try
        {
            foreach (var action in tweak.Actions.Where(a => a.AppliesTo(Profile)))
            {
                token.ThrowIfCancellationRequested();
                var state = await action.DetectAsync(context).ConfigureAwait(false);
                if (state.Kind is ActionStateKind.NotAvailable)
                {
                    _log.Info($"  skip (not available): {action.Describe()} – {state.Detail}");
                    continue;
                }

                if (state.Kind is ActionStateKind.Absent)
                {
                    _log.Info($"  nothing to do: {action.Describe()} – {state.Detail}");
                    continue;
                }

                var snapshot = existing?.Find(action.Signature)
                    ?? siblings.Select(s => s.Find(action.Signature)).FirstOrDefault(s => s is not null)
                    ?? _backups.FindOriginal(action.Signature, tweak.Id)?.Snapshot
                    ?? await action.CaptureAsync(context).ConfigureAwait(false);
                snapshots.Add(snapshot);
                toApply.Add(action);
            }
        }
        catch (OperationCanceledException)
        {
            _log.Warn($"CANCELLED {tweak.Id} before any change was made.");
            return Result(tweak, OperationOutcome.Cancelled, "Cancelled before any change was made.");
        }
        catch (Exception ex)
        {
            _log.Error($"FAILED {tweak.Id} while reading the original state. Nothing was changed.", ex);
            return Result(tweak, OperationOutcome.Failed, ex.Message);
        }

        if (toApply.Count == 0)
        {
            _log.Info($"SKIP {tweak.Id}: nothing applicable on this system.");
            return Result(tweak, OperationOutcome.Skipped, "Nothing to change on this system.");
        }

        // Write the backup before changing anything. Keep originals from an earlier backup.
        var merged = existing?.Actions.ToList() ?? new List<ActionSnapshot>();
        foreach (var snapshot in snapshots.Where(s => merged.All(m => !string.Equals(m.Signature, s.Signature, StringComparison.OrdinalIgnoreCase))))
        {
            merged.Add(snapshot);
        }

        try
        {
            var backup = new TweakBackup
            {
                TweakId = tweak.Id,
                TweakName = tweak.Name,
                CreatedUtc = existing?.CreatedUtc ?? DateTime.UtcNow,
                OsBuild = Profile.Build,
                Actions = merged,
            };
            _backups.Save(backup);
            if (existing is null)
            {
                ExportRegistryKeys(tweak, toApply);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Error($"FAILED {tweak.Id}: the backup could not be written, so nothing was changed.", ex);
            return Result(tweak, OperationOutcome.Failed, $"Backup could not be written: {ex.Message}");
        }

        foreach (var snapshot in snapshots)
        {
            _log.Info($"  BEFORE: {snapshot.Summary}");
        }

        var done = new List<(TweakAction Action, ActionSnapshot Snapshot)>();
        var warnings = new List<string>();
        for (var i = 0; i < toApply.Count; i++)
        {
            var action = toApply[i];
            try
            {
                token.ThrowIfCancellationRequested();
                await action.ApplyAsync(context).ConfigureAwait(false);
                done.Add((action, snapshots[i]));
                _log.Info($"  APPLIED: {action.Describe()}");
            }
            catch (OperationCanceledException)
            {
                _log.Warn($"CANCELLED {tweak.Id}; rolling back {done.Count} change(s).");
                await RollBackAsync(tweak, done, existing is null).ConfigureAwait(false);
                return Result(tweak, OperationOutcome.Cancelled, "Cancelled; changes were rolled back.");
            }
            catch (Exception ex) when (action.BestEffort)
            {
                warnings.Add(ex.Message);
                _log.Warn($"  WARNING (optional step failed): {action.Describe()} – {ex.Message}");
            }
            catch (Exception ex)
            {
                _log.Error($"FAILED {tweak.Id} at: {action.Describe()}", ex);
                await RollBackAsync(tweak, done, existing is null).ConfigureAwait(false);
                return Result(tweak, OperationOutcome.Failed, $"{ex.Message} (changes were rolled back)");
            }
        }

        foreach (var action in toApply)
        {
            try
            {
                var after = await action.CaptureAsync(CreateContext(CancellationToken.None, null)).ConfigureAwait(false);
                _log.Info($"  AFTER: {after.Summary}");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _log.Warn($"  AFTER state could not be read: {ex.Message}");
            }
        }

        foreach (var sibling in siblings)
        {
            var covered = sibling.Actions.All(s => merged.Any(m => string.Equals(m.Signature, s.Signature, StringComparison.OrdinalIgnoreCase)));
            if (!covered)
            {
                continue;
            }

            _log.Info($"  {sibling.TweakId} is replaced by {tweak.Id}; its original values were taken over.");
            _backups.Remove(sibling.TweakId);
        }

        var restart = context.RestartRequested && tweak.Restart != RestartKind.Reboot ? RestartKind.Reboot : tweak.Restart;
        var message = warnings.Count == 0 ? "Applied." : $"Applied with {warnings.Count} warning(s): {string.Join("; ", warnings)}";
        _log.Info($"DONE {tweak.Id}: {message}");
        return new OperationResult(tweak.Id, tweak.Name, OperationOutcome.Succeeded, message, restart);
    }

    private async Task<OperationResult> RevertCoreAsync(TweakDefinition tweak, CancellationToken token, Action<string>? output)
    {
        token.ThrowIfCancellationRequested();
        _log.Info($"REVERT {tweak.Id} – {tweak.Name}");
        var context = CreateContext(token, output);
        var backup = _backups.Get(tweak.Id);
        var errors = new List<string>();
        var changed = 0;
        var actions = tweak.Actions.Where(a => a.AppliesTo(Profile)).Reverse().ToList();
        foreach (var action in actions)
        {
            try
            {
                token.ThrowIfCancellationRequested();
                var state = await action.DetectAsync(context).ConfigureAwait(false);
                var snapshot = backup?.Find(action.Signature);
                if (state.Kind is ActionStateKind.NotAvailable)
                {
                    continue;
                }

                if (snapshot is null && state.Kind != ActionStateKind.Applied)
                {
                    // Nothing was changed by this action (and it is not applied now): leave it alone.
                    continue;
                }

                var holder = await FindOtherHolderAsync(tweak, action, context).ConfigureAwait(false);
                if (holder is not null)
                {
                    _log.Info($"  KEPT: {action.Describe()} – still required by \"{holder}\".");
                    continue;
                }

                var before = await action.CaptureAsync(context).ConfigureAwait(false);
                _log.Info($"  BEFORE: {before.Summary}");
                if (snapshot is not null)
                {
                    await action.RestoreAsync(context, snapshot).ConfigureAwait(false);
                    _log.Info($"  RESTORED: {snapshot.Summary}");
                }
                else
                {
                    await action.RevertToDefaultAsync(context).ConfigureAwait(false);
                    _log.Info($"  RESET TO WINDOWS DEFAULT: {action.Describe()}");
                }

                changed++;
                var after = await action.CaptureAsync(CreateContext(CancellationToken.None, null)).ConfigureAwait(false);
                _log.Info($"  AFTER: {after.Summary}");
            }
            catch (OperationCanceledException)
            {
                _log.Warn($"CANCELLED revert of {tweak.Id}; the backup is kept so it can be reverted again.");
                return Result(tweak, OperationOutcome.Cancelled, "Cancelled; run Revert again to finish.");
            }
            catch (Exception ex) when (action.BestEffort)
            {
                _log.Warn($"  WARNING (optional step failed): {action.Describe()} – {ex.Message}");
            }
            catch (Exception ex)
            {
                errors.Add(ex.Message);
                _log.Error($"  FAILED to revert: {action.Describe()}", ex);
            }
        }

        if (errors.Count > 0)
        {
            return Result(tweak, OperationOutcome.Failed, $"{string.Join("; ", errors)} (backup kept, you can retry)");
        }

        if (backup is not null)
        {
            _backups.Archive(tweak.Id);
        }

        if (backup is null && changed == 0)
        {
            _log.Info($"SKIP revert {tweak.Id}: already in its original state.");
            return Result(tweak, OperationOutcome.Skipped, "Already in the original state.");
        }

        _log.Info($"DONE revert {tweak.Id}.");
        return new OperationResult(tweak.Id, tweak.Name, OperationOutcome.Succeeded, "Reverted.", context.RestartRequested ? RestartKind.Reboot : tweak.Restart);
    }

    private async Task<string?> FindOtherHolderAsync(TweakDefinition tweak, TweakAction action, TweakContext context)
    {
        foreach (var backup in _backups.All)
        {
            if (string.Equals(backup.TweakId, tweak.Id, StringComparison.OrdinalIgnoreCase) || backup.Find(action.Signature) is null)
            {
                continue;
            }

            var other = Find(backup.TweakId);
            var otherAction = other?.Actions.FirstOrDefault(a => a.AppliesTo(Profile) && string.Equals(a.Signature, action.Signature, StringComparison.OrdinalIgnoreCase));
            if (other is null || otherAction is null)
            {
                continue;
            }

            var state = await otherAction.DetectAsync(context).ConfigureAwait(false);
            if (state.Kind == ActionStateKind.Applied)
            {
                return other.Name;
            }
        }

        return null;
    }

    private async Task RollBackAsync(TweakDefinition tweak, List<(TweakAction Action, ActionSnapshot Snapshot)> done, bool removeBackup)
    {
        var context = CreateContext(CancellationToken.None, null);
        for (var i = done.Count - 1; i >= 0; i--)
        {
            var (action, snapshot) = done[i];
            try
            {
                await action.RestoreAsync(context, snapshot).ConfigureAwait(false);
                _log.Info($"  ROLLED BACK: {snapshot.Summary}");
            }
            catch (Exception ex)
            {
                _log.Error($"  ROLLBACK FAILED for {action.Describe()} – the backup file is kept so you can use Revert.", ex);
                return;
            }
        }

        if (removeBackup)
        {
            _backups.Remove(tweak.Id);
        }
    }

    private void ExportRegistryKeys(TweakDefinition tweak, IEnumerable<TweakAction> actions)
    {
        var keys = new List<(RegHive, string)>();
        foreach (var action in actions)
        {
            switch (action)
            {
                case RegistryValueAction v:
                    keys.Add((v.Hive, v.Path));
                    break;
                case RegistryDeleteValueAction d:
                    keys.Add((d.Hive, d.Path));
                    break;
                case RegistryDeleteKeyAction k:
                    keys.Add((k.Hive, k.Path));
                    break;
                case RegistryEachSubkeyAction e:
                    keys.AddRange(_platform.Registry.GetSubKeyNames(e.Hive, e.BasePath).Select(s => (e.Hive, $"{e.BasePath}\\{s}")));
                    break;
            }
        }

        if (keys.Count == 0)
        {
            return;
        }

        try
        {
            RegExporter.Export(_platform.Registry, keys, _backups.RegExportPath(tweak.Id));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            _log.Warn($"  .reg export for {tweak.Id} failed (the JSON backup is still complete): {ex.Message}");
        }
    }

    private static OperationResult Result(TweakDefinition tweak, OperationOutcome outcome, string message) =>
        new(tweak.Id, tweak.Name, outcome, message, RestartKind.None);
}
