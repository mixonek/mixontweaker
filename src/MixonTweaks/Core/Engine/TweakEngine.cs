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

public sealed record OperationResult(string TweakId, string TweakName, OperationOutcome Outcome, string Message, RestartKind Restart)
{
    /// <summary>Settings that were changed but read back different (overridden by policy, a driver or OEM software).</summary>
    public IReadOnlyList<string> NotStuck { get; init; } = Array.Empty<string>();

    /// <summary>Planned changes of a dry run.</summary>
    public IReadOnlyList<string> Planned { get; init; } = Array.Empty<string>();
}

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

    /// <summary>The PC's state before MixonTweaks changed anything.</summary>
    public OriginalStateStore Original => _backups.Original;

    public IReadOnlyList<TweakDefinition> Catalog => _catalog;

    public TweakDefinition? Find(string id) => _byId.TryGetValue(id, out var t) ? t : null;

    /// <summary>Returns why a tweak cannot be used on this system, or null when it can.</summary>
    public string? AvailabilityProblem(TweakDefinition tweak) => SystemProblem(tweak) ?? DeviceProblem(tweak);

    /// <summary>Why the tweak cannot work on this Windows build or edition at all.</summary>
    public string? SystemProblem(TweakDefinition tweak)
    {
        if (Profile.Build < tweak.MinBuild)
        {
            return tweak.MinBuild >= 22000 && !Profile.IsWindows11 ? "Requires Windows 11" : $"Requires Windows build {tweak.MinBuild} or newer";
        }

        if (Profile.Build > tweak.MaxBuild)
        {
            return tweak.MaxBuild < 22000 ? "Only for Windows 10" : $"Only for Windows builds up to {tweak.MaxBuild}";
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

    /// <summary>
    /// Why the tweak is not offered on this kind of device (laptop, desktop, Modern Standby). It works
    /// technically, so a tweak applied before this rule existed is still detected and can be reverted.
    /// </summary>
    public string? DeviceProblem(TweakDefinition tweak)
    {
        if (tweak.Device == DeviceScope.LaptopOnly && !Profile.IsLaptop)
        {
            return "Laptops only (this PC is a desktop)";
        }

        if (tweak.Device == DeviceScope.DesktopOnly && Profile.IsLaptop)
        {
            return "Desktops only (not safe or not useful on laptops)";
        }

        if (tweak.NotOnModernStandby && Profile.IsModernStandby)
        {
            return "Not on Modern Standby devices: Windows hides the classic High and Ultimate Performance plans there. Use Settings > System > Power > Power mode instead.";
        }

        if (tweak.ModernStandbyOnly && !Profile.IsModernStandby)
        {
            return "Only for devices that sleep with Modern Standby (S0); this PC already uses classic sleep";
        }

        return null;
    }

    public TweakContext CreateContext(CancellationToken token, Action<string>? output = null) => new(_platform, Profile, _log, Options, token, output);

    public async Task<TweakStatus> DetectAsync(TweakDefinition tweak, CancellationToken token)
    {
        var problem = SystemProblem(tweak);
        if (problem is not null)
        {
            return new TweakStatus(TweakStatusKind.NotAvailable, problem);
        }

        // A tweak that is not offered on this device is still detected when MixonTweaks applied it
        // earlier (for example a power plan applied on a laptop by an older build), so it can be reverted.
        var deviceProblem = DeviceProblem(tweak);
        if (deviceProblem is not null && !_backups.Has(tweak.Id))
        {
            return new TweakStatus(TweakStatusKind.NotAvailable, deviceProblem);
        }

        var status = await DetectStateAsync(tweak, token).ConfigureAwait(false);
        if (deviceProblem is null)
        {
            return status;
        }

        return status.Kind is TweakStatusKind.Applied or TweakStatusKind.Partial
            ? status with { Detail = $"Not recommended on this PC: {deviceProblem}. Turn it off to restore your previous setting." }
            : new TweakStatus(TweakStatusKind.NotAvailable, deviceProblem);
    }

    private async Task<TweakStatus> DetectStateAsync(TweakDefinition tweak, CancellationToken token)
    {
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
    /// Sets every action of the tweak that is currently applied to its documented Windows default
    /// (not to the saved original). Used by "Reset to Windows defaults" only, never by Revert.
    /// </summary>
    public async Task<OperationResult> ResetToDefaultsAsync(TweakDefinition tweak, CancellationToken token, Action<string>? output = null)
    {
        await _writeLock.WaitAsync(token).ConfigureAwait(false);
        try
        {
            return await ResetCoreAsync(tweak, token, output).ConfigureAwait(false);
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
    private async Task RevertReplacedSiblingsAsync(TweakDefinition tweak, CancellationToken token, Action<string>? output = null)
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

    private async Task<OperationResult> ApplyCoreAsync(TweakDefinition tweak, CancellationToken token, Action<string>? output = null)
    {
        token.ThrowIfCancellationRequested();
        _log.Info($"{(Options.DryRun ? "DRY RUN " : string.Empty)}APPLY {tweak.Id} – {tweak.Name}");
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
        var planned = new List<string>();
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

                // The original is the state before the first change: the tweak's own backup, the backup of an
                // alternative in the same exclusive group, the backup of another tweak that changed the same
                // setting, or (when nobody changed it yet) the current state.
                var snapshot = existing?.Find(action.Signature)
                    ?? siblings.Select(s => s.Find(action.Signature)).FirstOrDefault(s => s is not null)
                    ?? _backups.FindOriginal(action.Signature, tweak.Id)?.Snapshot
                    ?? await action.CaptureAsync(context).ConfigureAwait(false);
                snapshots.Add(snapshot);
                toApply.Add(action);
                if (state.Kind != ActionStateKind.Applied)
                {
                    planned.Add($"{action.Describe()}   (now: {snapshot.Summary})");
                }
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

        if (Options.DryRun)
        {
            foreach (var line in planned)
            {
                _log.Info($"  WOULD APPLY: {line}");
            }

            var text = planned.Count == 0 ? "Dry run: already applied, nothing would change." : $"Dry run: {planned.Count} change(s) would be made.";
            return Result(tweak, OperationOutcome.Skipped, text) with { Planned = planned };
        }

        // Write the backup and the original state before changing anything. Keep originals from an earlier backup.
        var merged = existing?.Actions.ToList() ?? new List<ActionSnapshot>();
        foreach (var snapshot in snapshots.Where(s => merged.All(m => !string.Equals(m.Signature, s.Signature, StringComparison.OrdinalIgnoreCase))))
        {
            merged.Add(snapshot);
        }

        try
        {
            foreach (var snapshot in snapshots)
            {
                Original.TryAdd(snapshot, "before-change", Profile.Build);
                Original.MarkTouched(snapshot.Signature);
            }

            Original.Save();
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

        // Verify: read every change back. Group Policy, OEM software or a driver can override a setting.
        var notStuck = new List<string>();
        var verifyContext = CreateContext(CancellationToken.None, null);
        foreach (var (action, _) in done)
        {
            try
            {
                var after = await action.CaptureAsync(verifyContext).ConfigureAwait(false);
                _log.Info($"  AFTER: {after.Summary}");
                if (!action.CountsForStatus)
                {
                    continue;
                }

                var state = await action.DetectAsync(verifyContext).ConfigureAwait(false);
                if (state.Kind is ActionStateKind.NotApplied)
                {
                    notStuck.Add(action.Describe());
                    _log.Warn($"  DID NOT STICK: {action.Describe()} – read back: {after.Summary}");
                }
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
        if (notStuck.Count > 0)
        {
            message += $" {notStuck.Count} setting(s) did not stick (something else, such as a policy, a driver or OEM software, sets them back).";
        }

        _log.Info($"DONE {tweak.Id}: {message}");
        return new OperationResult(tweak.Id, tweak.Name, OperationOutcome.Succeeded, message, restart) { NotStuck = notStuck };
    }

    private async Task<OperationResult> RevertCoreAsync(TweakDefinition tweak, CancellationToken token, Action<string>? output = null)
    {
        token.ThrowIfCancellationRequested();
        _log.Info($"{(Options.DryRun ? "DRY RUN " : string.Empty)}REVERT {tweak.Id} – {tweak.Name}");
        var context = CreateContext(token, output);
        var backup = _backups.Get(tweak.Id);
        var errors = new List<string>();
        var notes = new List<string>();
        var planned = new List<string>();
        var notRestored = new List<string>();
        var changed = 0;
        var actions = tweak.Actions.Where(a => a.AppliesTo(Profile)).Reverse().ToList();
        foreach (var action in actions)
        {
            try
            {
                token.ThrowIfCancellationRequested();
                var state = await action.DetectAsync(context).ConfigureAwait(false);
                if (state.Kind is ActionStateKind.NotAvailable)
                {
                    continue;
                }

                // Revert always goes back to a recorded value: the backup made right before this tweak
                // changed the setting, or the original state recorded before MixonTweaks changed anything.
                // It never writes a guessed "Windows default".
                var snapshot = backup?.Find(action.Signature);
                if (snapshot is null)
                {
                    if (state.Kind != ActionStateKind.Applied)
                    {
                        continue;
                    }

                    snapshot = Original.Find(action.Signature);
                    if (snapshot is null)
                    {
                        notes.Add($"{action.Describe()}: no record of the value before this change");
                        _log.Info($"  NO RECORD: {action.Describe()} – there is no saved original value; left as it is.");
                        continue;
                    }

                    var now = await action.CaptureAsync(context).ConfigureAwait(false);
                    if (action.SameState(snapshot, now))
                    {
                        notes.Add($"{action.Describe()}: it was already like this before MixonTweaks made any change");
                        _log.Info($"  ORIGINAL: {action.Describe()} – the original state recorded on {Original.Entry(action.Signature)?.CapturedUtc.ToLocalTime():yyyy-MM-dd} already had this value.");
                        continue;
                    }
                }

                var holder = await FindOtherHolderAsync(tweak, action, context).ConfigureAwait(false);
                if (holder is not null)
                {
                    _log.Info($"  KEPT: {action.Describe()} – still required by \"{holder}\".");
                    continue;
                }

                var before = await action.CaptureAsync(context).ConfigureAwait(false);
                if (Options.DryRun)
                {
                    if (!action.SameState(snapshot, before))
                    {
                        planned.Add($"{before.Summary}  →  {snapshot.Summary}");
                        _log.Info($"  WOULD RESTORE: {before.Summary} -> {snapshot.Summary}");
                    }

                    continue;
                }

                _log.Info($"  BEFORE: {before.Summary}");
                await action.RestoreAsync(context, snapshot).ConfigureAwait(false);
                _log.Info($"  RESTORED: {snapshot.Summary}");
                changed++;
                var after = await action.CaptureAsync(CreateContext(CancellationToken.None, null)).ConfigureAwait(false);
                _log.Info($"  AFTER: {after.Summary}");
                if (action.CountsForStatus && !action.SameState(snapshot, after))
                {
                    notRestored.Add(action.Describe());
                    _log.Warn($"  NOT CONFIRMED: {action.Describe()} reads {after.Summary}, expected {snapshot.Summary}.");
                }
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

        if (Options.DryRun)
        {
            var text = planned.Count == 0 ? "Dry run: nothing would change." : $"Dry run: {planned.Count} setting(s) would be restored.";
            return Result(tweak, OperationOutcome.Skipped, text) with { Planned = planned };
        }

        if (errors.Count > 0)
        {
            return Result(tweak, OperationOutcome.Failed, $"{string.Join("; ", errors)} (backup kept, you can retry)");
        }

        if (backup is not null)
        {
            _backups.Archive(tweak.Id);
        }

        if (changed == 0)
        {
            if (notes.Count > 0)
            {
                var message = "MixonTweaks did not change these settings, so there is no earlier value to go back to. Use \"Reset to Windows defaults\" to set them to the Windows default instead.";
                _log.Info($"SKIP revert {tweak.Id}: {string.Join("; ", notes)}");
                return Result(tweak, OperationOutcome.Skipped, message);
            }

            _log.Info($"SKIP revert {tweak.Id}: already in its original state.");
            return Result(tweak, OperationOutcome.Skipped, "Already in the original state.");
        }

        var done = notRestored.Count == 0 ? "Reverted to the saved original state." : $"Reverted, but {notRestored.Count} setting(s) read back different from the saved original: {string.Join("; ", notRestored)}";
        _log.Info($"DONE revert {tweak.Id}: {done}");
        return new OperationResult(tweak.Id, tweak.Name, OperationOutcome.Succeeded, done, context.RestartRequested ? RestartKind.Reboot : tweak.Restart) { NotStuck = notRestored };
    }

    private async Task<OperationResult> ResetCoreAsync(TweakDefinition tweak, CancellationToken token, Action<string>? output = null)
    {
        token.ThrowIfCancellationRequested();
        _log.Info($"{(Options.DryRun ? "DRY RUN " : string.Empty)}RESET TO WINDOWS DEFAULTS {tweak.Id} – {tweak.Name}");
        var context = CreateContext(token, output);
        var errors = new List<string>();
        var planned = new List<string>();
        var changed = 0;
        foreach (var action in tweak.Actions.Where(a => a.AppliesTo(Profile)).Reverse())
        {
            try
            {
                token.ThrowIfCancellationRequested();
                var state = await action.DetectAsync(context).ConfigureAwait(false);
                var applied = state.Kind == ActionStateKind.Applied || (state.Kind == ActionStateKind.Absent && _backups.Has(tweak.Id));
                if (!applied)
                {
                    continue;
                }

                var holder = await FindOtherHolderAsync(tweak, action, context).ConfigureAwait(false);
                if (holder is not null)
                {
                    _log.Info($"  KEPT: {action.Describe()} – still required by \"{holder}\".");
                    continue;
                }

                if (Options.DryRun)
                {
                    planned.Add($"{action.Describe()} → {action.DescribeRevert()}");
                    continue;
                }

                var before = await action.CaptureAsync(context).ConfigureAwait(false);
                _log.Info($"  BEFORE: {before.Summary}");
                await action.RevertToDefaultAsync(context).ConfigureAwait(false);
                changed++;
                var after = await action.CaptureAsync(CreateContext(CancellationToken.None, null)).ConfigureAwait(false);
                _log.Info($"  AFTER (Windows default): {after.Summary}");
            }
            catch (OperationCanceledException)
            {
                return Result(tweak, OperationOutcome.Cancelled, "Cancelled; run Reset again to finish.");
            }
            catch (Exception ex) when (action.BestEffort)
            {
                _log.Warn($"  WARNING (optional step failed): {action.Describe()} – {ex.Message}");
            }
            catch (Exception ex)
            {
                errors.Add(ex.Message);
                _log.Error($"  FAILED to reset: {action.Describe()}", ex);
            }
        }

        if (Options.DryRun)
        {
            return Result(tweak, OperationOutcome.Skipped, planned.Count == 0 ? "Dry run: nothing would change." : $"Dry run: {planned.Count} setting(s) would be reset.") with { Planned = planned };
        }

        if (errors.Count > 0)
        {
            return Result(tweak, OperationOutcome.Failed, string.Join("; ", errors));
        }

        if (_backups.Has(tweak.Id))
        {
            _backups.Archive(tweak.Id);
        }

        return changed == 0
            ? Result(tweak, OperationOutcome.Skipped, "Not applied; nothing to reset.")
            : new OperationResult(tweak.Id, tweak.Name, OperationOutcome.Succeeded, "Reset to the Windows default.", context.RestartRequested ? RestartKind.Reboot : tweak.Restart);
    }

    /// <summary>
    /// Records the original state of every setting the catalog can change (first start). Backups made by
    /// earlier builds are added first, because they hold the values from before those changes. Entries
    /// that already exist are never replaced.
    /// </summary>
    public async Task<int> CaptureOriginalStateAsync(IProgress<(int Done, int Total)>? progress, CancellationToken token)
    {
        var added = 0;
        foreach (var backup in _backups.All.OrderBy(b => b.CreatedUtc))
        {
            foreach (var snapshot in backup.Actions)
            {
                if (Original.TryAdd(snapshot, "backup", backup.OsBuild))
                {
                    added++;
                }

                Original.MarkTouched(snapshot.Signature);
            }
        }

        var tweaks = _catalog.Where(t => AvailabilityProblem(t) is null).ToList();
        for (var i = 0; i < tweaks.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            progress?.Report((i, tweaks.Count));
            await _writeLock.WaitAsync(token).ConfigureAwait(false);
            try
            {
                var context = CreateContext(token, null);
                foreach (var action in tweaks[i].Actions.Where(a => a.AppliesTo(Profile) && a.CountsForStatus && !Original.Has(a.Signature)))
                {
                    try
                    {
                        var state = await action.DetectAsync(context).ConfigureAwait(false);
                        if (state.Kind is ActionStateKind.NotAvailable or ActionStateKind.Absent)
                        {
                            continue;
                        }

                        if (Original.TryAdd(await action.CaptureAsync(context).ConfigureAwait(false), "first-start", Profile.Build))
                        {
                            added++;
                        }
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _log.Warn($"Original state of {action.Describe()} could not be read: {ex.Message}");
                    }
                }
            }
            finally
            {
                _writeLock.Release();
            }

            if (i % 50 == 49)
            {
                Original.Save();
            }
        }

        Original.MarkComplete();
        Original.Save();
        progress?.Report((tweaks.Count, tweaks.Count));
        _log.Info($"Original state recorded: {Original.Count} settings ({added} new) in {Original.FilePath}.");
        return added;
    }

    /// <summary>
    /// Puts every setting MixonTweaks ever changed back to the recorded original state, also when its
    /// per-tweak backup is gone (run after reverting the tweaks that still have backups). Verifies each one.
    /// </summary>
    public async Task<IReadOnlyList<OperationResult>> RestoreTouchedOriginalsAsync(CancellationToken token, Action<string>? output = null)
    {
        var results = new List<OperationResult>();
        await _writeLock.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var context = CreateContext(token, output);
            var actions = _catalog
                .SelectMany(t => t.Actions.Where(a => a.AppliesTo(Profile) && a.CountsForStatus).Select(a => (Tweak: t, Action: a)))
                .GroupBy(x => x.Action.Signature, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            foreach (var signature in Original.Touched)
            {
                token.ThrowIfCancellationRequested();
                var original = Original.Find(signature);
                if (original is null || !actions.TryGetValue(signature, out var item))
                {
                    continue;
                }

                var (tweak, action) = item;
                try
                {
                    if (_backups.All.Any(b => b.Find(signature) is not null))
                    {
                        continue;
                    }

                    var state = await action.DetectAsync(context).ConfigureAwait(false);
                    if (state.Kind is ActionStateKind.NotAvailable)
                    {
                        continue;
                    }

                    var now = await action.CaptureAsync(context).ConfigureAwait(false);
                    if (action.SameState(original, now))
                    {
                        continue;
                    }

                    if (Options.DryRun)
                    {
                        _log.Info($"  WOULD RESTORE ORIGINAL: {now.Summary} -> {original.Summary}");
                        results.Add(new OperationResult(tweak.Id, tweak.Name, OperationOutcome.Skipped, $"Dry run: {now.Summary} → {original.Summary}", RestartKind.None) { Planned = new[] { $"{now.Summary} → {original.Summary}" } });
                        continue;
                    }

                    _log.Info($"RESTORE ORIGINAL {signature}: {now.Summary} -> {original.Summary}");
                    await action.RestoreAsync(context, original).ConfigureAwait(false);
                    var after = await action.CaptureAsync(CreateContext(CancellationToken.None, null)).ConfigureAwait(false);
                    var ok = action.SameState(original, after);
                    if (!ok)
                    {
                        _log.Warn($"  NOT CONFIRMED: reads {after.Summary}, expected {original.Summary}.");
                    }

                    results.Add(new OperationResult(tweak.Id, tweak.Name, OperationOutcome.Succeeded, ok ? $"Original restored: {original.Summary}" : $"Restored, but reads {after.Summary}", tweak.Restart)
                    {
                        NotStuck = ok ? Array.Empty<string>() : new[] { action.Describe() },
                    });
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _log.Error($"  FAILED to restore the original of {action.Describe()}", ex);
                    results.Add(new OperationResult(tweak.Id, tweak.Name, OperationOutcome.Failed, ex.Message, RestartKind.None));
                }
            }
        }
        finally
        {
            _writeLock.Release();
        }

        return results;
    }

    /// <summary>Reads back every recorded original setting and lists those that differ now (for the UI and tests).</summary>
    public async Task<IReadOnlyList<string>> CompareWithOriginalAsync(bool touchedOnly, CancellationToken token)
    {
        var differences = new List<string>();
        var context = CreateContext(token, null);
        var signatures = touchedOnly ? Original.Touched.ToHashSet(StringComparer.OrdinalIgnoreCase) : null;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var action in _catalog.SelectMany(t => t.Actions).Where(a => a.AppliesTo(Profile) && a.CountsForStatus))
        {
            token.ThrowIfCancellationRequested();
            if (!seen.Add(action.Signature) || (signatures is not null && !signatures.Contains(action.Signature)))
            {
                continue;
            }

            var original = Original.Find(action.Signature);
            if (original is null)
            {
                continue;
            }

            var state = await action.DetectAsync(context).ConfigureAwait(false);
            if (state.Kind is ActionStateKind.NotAvailable)
            {
                continue;
            }

            var now = await action.CaptureAsync(context).ConfigureAwait(false);
            if (!action.SameState(original, now))
            {
                differences.Add($"{now.Summary} (original: {original.Summary})");
            }
        }

        return differences;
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
