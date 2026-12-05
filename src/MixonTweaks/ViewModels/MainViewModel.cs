using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MixonTweaks.Core.Engine;
using MixonTweaks.Core.Logging;

namespace MixonTweaks.ViewModels;

/// <summary>Main window: navigation, global search, selection, busy state, batch apply/revert and the live log.</summary>
public sealed partial class MainViewModel : ObservableObject, IShellHost
{
    private const int MaxLogEntries = 4000;

    private readonly ConcurrentQueue<LogEntry> _pendingLog = new();
    private readonly DispatcherTimer _logTimer;
    private readonly Dictionary<string, TweakItemViewModel> _items;
    private readonly Dictionary<string, List<TweakItemViewModel>> _bySignature = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _cts;
    private CancellationTokenSource? _detectCts;
    private bool _restorePointSkipped;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentPage))]
    private PageViewModel? _selectedNavItem;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentPage), nameof(IsSearching))]
    private string _searchText = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplySelectedCommand), nameof(RevertSelectedCommand), nameof(CancelCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string _busyTitle = string.Empty;

    [ObservableProperty]
    private string _progressText = string.Empty;

    [ObservableProperty]
    private double _progressValue;

    [ObservableProperty]
    private bool _isIndeterminate;

    [ObservableProperty]
    private bool _isCancelling;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectionText), nameof(HasSelection))]
    [NotifyCanExecuteChangedFor(nameof(ApplySelectedCommand), nameof(RevertSelectedCommand), nameof(ClearSelectionCommand))]
    private int _selectedCount;

    [ObservableProperty]
    private bool _isLogOpen;

    [ObservableProperty]
    private bool _isDetecting;

    [ObservableProperty]
    private string _detectText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingRestart), nameof(PendingRestartText), nameof(PendingRestartAction))]
    private RestartKind _pendingRestart;

    [ObservableProperty]
    private int _appliedCount;

    /// <summary>Preview mode: apply, revert and reset only report what they would change.</summary>
    [ObservableProperty]
    private bool _isDryRun;

    partial void OnIsDryRunChanged(bool value)
    {
        Services.Options.DryRun = value;
        Services.Log.Info(value ? "Preview mode (dry run) is on: nothing will be changed." : "Preview mode (dry run) is off.");
    }

    public MainViewModel(AppServices services)
    {
        Services = services;
        Dialogs = new DialogService();
        Filter = new TweakFilter();

        _items = new Dictionary<string, TweakItemViewModel>(StringComparer.OrdinalIgnoreCase);
        foreach (var definition in services.Engine.Catalog)
        {
            var item = new TweakItemViewModel(definition, this, services.Engine.SystemProblem(definition) ?? (services.Backups.Has(definition.Id) ? null : services.Engine.DeviceProblem(definition)));
            item.PropertyChanged += OnItemPropertyChanged;
            _items[definition.Id] = item;
            foreach (var signature in definition.Actions.Select(a => a.Signature).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!_bySignature.TryGetValue(signature, out var list))
                {
                    _bySignature[signature] = list = new List<TweakItemViewModel>();
                }

                list.Add(item);
            }
        }

        AllItems = _items.Values.ToList();
        Search = new SearchPageViewModel(this, AllItems, Filter);

        var pages = new List<PageViewModel>
        {
            new HomeViewModel(this),
            Category(TweakCategory.Privacy),
            Category(TweakCategory.Services),
            Category(TweakCategory.Debloat),
            Category(TweakCategory.Performance),
            new TweakPageViewModel(this, TweakCategory.Latency, ItemsIn(TweakCategory.Latency), Filter, "Tweaks")
            {
                Operations = services.GpuPreferences.Operations(PickGameExe, services.Profile.IsHybridGraphics).Select(o => new OperationItemViewModel(o, this)).ToList(),
            },
        };
        pages.Add(new TweakPageViewModel(this, TweakCategory.Laptop, ItemsIn(TweakCategory.Laptop), Filter, "Tweaks")
        {
            IsVisible = services.Profile.IsLaptop,
            Operations = services.Reports.PowerReports(services.Profile.HasBattery).Select(o => new OperationItemViewModel(o, this)).ToList(),
        });
        pages.Add(new NetworkViewModel(this, ItemsIn(TweakCategory.Network), Filter));
        pages.Add(Category(TweakCategory.Interface));
        pages.Add(Category(TweakCategory.Updates));
        pages.Add(Category(TweakCategory.Features));
        pages.Add(new CleanupViewModel(this));
        pages.Add(new RepairViewModel(this));
        pages.Add(new StartupAppsViewModel(this));
        pages.Add(new AppInstallerViewModel(this));
        pages.Add(new LegacyPanelsViewModel(this));
        pages.Add(new SystemInfoViewModel(this));
        pages.Add(new PresetsViewModel(this));
        pages.Add(new AboutViewModel(this));
        Pages = pages;
        NavItems = pages.Where(p => p.IsVisible).ToList();

        _logTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(150) };
        _logTimer.Tick += (_, _) => FlushLog();
        _logTimer.Start();
        services.Log.EntryWritten += entry => _pendingLog.Enqueue(entry);

        _selectedNavItem = pages[0];

        TweakPageViewModel Category(TweakCategory category) => new(this, category, ItemsIn(category), Filter, "Tweaks");
    }

    public AppServices Services { get; }

    public DialogService Dialogs { get; }

    public TweakFilter Filter { get; }

    public IReadOnlyList<TweakItemViewModel> AllItems { get; }

    public IReadOnlyList<PageViewModel> Pages { get; }

    public IReadOnlyList<PageViewModel> NavItems { get; }

    public SearchPageViewModel Search { get; }

    public ObservableCollection<LogEntry> LogEntries { get; } = new();

    public string? LogFilePath => Services.Log.FilePath;

    public bool IsSearching => SearchText.Trim().Length > 0;

    public PageViewModel? CurrentPage => IsSearching ? Search : SelectedNavItem;

    public bool HasSelection => SelectedCount > 0;

    public string SelectionText => SelectedCount switch
    {
        0 => "No tweaks selected",
        1 => "1 tweak selected",
        _ => $"{SelectedCount} tweaks selected",
    };

    public bool HasPendingRestart => PendingRestart != RestartKind.None;

    public string PendingRestartText => PendingRestart switch
    {
        RestartKind.Reboot => "Restart the PC to finish applying changes.",
        RestartKind.SignOut => "Sign out to finish applying changes.",
        RestartKind.ExplorerRestart => "Restart Explorer to see all changes.",
        _ => string.Empty,
    };

    public string PendingRestartAction => PendingRestart switch
    {
        RestartKind.Reboot => "Restart now",
        RestartKind.SignOut => "Sign out now",
        _ => "Restart Explorer",
    };

    public TweakItemViewModel? FindItem(string id) => _items.TryGetValue(id, out var item) ? item : null;

    /// <summary>First load after the window is shown: Home page and status detection of every tweak.</summary>
    public async Task InitializeAsync()
    {
        if (SelectedNavItem is not null)
        {
            await SelectedNavItem.OnNavigatedToAsync().ConfigureAwait(true);
        }

        await RecoverInterruptedBatchAsync().ConfigureAwait(true);
        await DetectAllAsync().ConfigureAwait(true);
        await CaptureOriginalStateAsync().ConfigureAwait(true);
    }

    /// <summary>
    /// First start (or a start after an update that added tweaks): records the current value of every
    /// setting MixonTweaks can change, so "Restore my original state" can always go back to it.
    /// </summary>
    private async Task CaptureOriginalStateAsync()
    {
        var original = Services.Engine.Original;
        if (original.IsComplete && !Services.Engine.Catalog.Any(t => Services.Engine.AvailabilityProblem(t) is null && t.Actions.Any(a => a.AppliesTo(Services.Profile) && a.CountsForStatus && !original.Has(a.Signature))))
        {
            return;
        }

        IsDetecting = true;
        try
        {
            var dispatcher = Application.Current.Dispatcher;
            var progress = new Progress<(int Done, int Total)>(p => DetectText = $"Recording the original state {p.Done}/{p.Total}");
            await Task.Run(() => Services.Engine.CaptureOriginalStateAsync(progress, CancellationToken.None)).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Services.Log.Error("The original state could not be saved", ex);
        }
        finally
        {
            IsDetecting = false;
        }
    }

    /// <summary>Offers to roll back or finish a batch that was interrupted by a crash or power loss.</summary>
    private async Task RecoverInterruptedBatchAsync()
    {
        var interrupted = Services.Batch.Journal.Interrupted;
        if (interrupted is null)
        {
            return;
        }

        var verb = interrupted.Kind switch
        {
            BatchKind.Apply => "applying",
            BatchKind.Revert => "reverting",
            _ => "resetting",
        };
        var names = interrupted.Tweaks.Select(id => FindItem(id)?.Name ?? id).ToList();
        var message = $"MixonTweaks was closed while it was {verb} {interrupted.Tweaks.Count} tweak(s) on {interrupted.StartedUtc.ToLocalTime():g}. " +
            $"{interrupted.Completed.Count} were finished{(interrupted.Current is null ? "." : $" and \"{FindItem(interrupted.Current)?.Name ?? interrupted.Current}\" was in progress; it will be returned to a consistent state.")}";
        var rollBackText = interrupted.Kind == BatchKind.Apply ? "Undo the whole batch" : "Stop here";
        var choice = Dialogs.Show(
            "Unfinished changes",
            message,
            new[] { new DialogSection("Tweaks in that batch", null, names) },
            new DialogButton(rollBackText, "rollback", interrupted.Kind == BatchKind.Apply),
            new DialogButton("Finish the batch", "finish", interrupted.Kind != BatchKind.Apply),
            new DialogButton("Decide later", DialogService.Cancel, false, true));
        if (choice is not ("rollback" or "finish"))
        {
            return;
        }

        BatchSummary? summary = null;
        await RunAsync("Recovering the interrupted batch", async scope =>
        {
            var progress = new Progress<BatchProgress>(p =>
                scope.Report(100.0 * p.Done / Math.Max(1, p.Total), p.CurrentName.Length == 0 ? "Finishing" : $"{p.Done + 1}/{p.Total}: {p.CurrentName}"));
            summary = await Services.Batch.RecoverAsync(choice == "rollback", progress, scope.Token, scope.Output).ConfigureAwait(true);
        }).ConfigureAwait(true);
        if (summary is not null)
        {
            await ShowSummaryAsync(summary, false).ConfigureAwait(true);
        }
    }

    /// <summary>Detects every tweak in the background (pages stay usable meanwhile).</summary>
    public async Task DetectAllAsync()
    {
        var previous = _detectCts;
        _detectCts = new CancellationTokenSource();
        if (previous is not null)
        {
            await previous.CancelAsync().ConfigureAwait(true);
            previous.Dispose();
        }

        var token = _detectCts.Token;
        IsDetecting = true;
        try
        {
            var current = (CurrentPage as TweakPageViewModel)?.List.Items ?? Array.Empty<TweakItemViewModel>();
            var ordered = current.Concat(AllItems.Except(current)).Where(i => i.IsAvailable || i.Status.Kind == TweakStatusKind.Unknown).ToList();
            var done = 0;
            foreach (var item in ordered)
            {
                token.ThrowIfCancellationRequested();
                DetectText = $"Checking status {++done}/{ordered.Count}";
                item.Status = await DetectOneAsync(Services.Engine, item, token).ConfigureAwait(true);
            }

            UpdateAppliedCount();
            Services.Log.Info($"Status check finished: {AppliedCount} of {AllItems.Count} tweaks applied.");
        }
        catch (OperationCanceledException)
        {
            // A newer detection run replaced this one.
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                IsDetecting = false;
                RefreshLists();
            }
        }
    }

    /// <summary>Detects a set of items with progress reporting.</summary>
    public static async Task DetectItemsAsync(TweakEngine engine, IReadOnlyList<TweakItemViewModel> items, OperationScope scope)
    {
        for (var i = 0; i < items.Count; i++)
        {
            scope.Token.ThrowIfCancellationRequested();
            scope.Report(100.0 * i / Math.Max(1, items.Count), $"Checking {items[i].Name}");
            items[i].Status = await DetectOneAsync(engine, items[i], scope.Token).ConfigureAwait(true);
        }
    }

    private static async Task<TweakStatus> DetectOneAsync(TweakEngine engine, TweakItemViewModel item, CancellationToken token)
    {
        try
        {
            return await Task.Run(() => engine.DetectAsync(item.Definition, token), token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new TweakStatus(TweakStatusKind.Error, ex.Message);
        }
    }

    public async Task<bool> RunAsync(string title, Func<OperationScope, Task> work)
    {
        if (IsBusy)
        {
            Dialogs.Info("Please wait", $"\"{BusyTitle}\" is still running. Wait for it to finish or cancel it first.");
            return false;
        }

        _cts = new CancellationTokenSource();
        IsBusy = true;
        IsCancelling = false;
        BusyTitle = title;
        ProgressText = title;
        IsIndeterminate = true;
        ProgressValue = 0;
        var dispatcher = Application.Current.Dispatcher;
        var scope = new OperationScope(
            _cts.Token,
            (percent, text) => dispatcher.InvokeAsync(() =>
            {
                IsIndeterminate = percent is null;
                ProgressValue = percent ?? 0;
                ProgressText = text;
            }),
            line => Services.Log.Info($"  > {line}"));
        try
        {
            await work(scope).ConfigureAwait(true);
            return !_cts.IsCancellationRequested;
        }
        catch (OperationCanceledException)
        {
            Services.Log.Warn($"{title}: cancelled.");
            return false;
        }
        catch (Exception ex)
        {
            Services.Log.Error($"{title} failed", ex);
            Dialogs.Info("Something went wrong", $"{title} failed:\n{ex.Message}\n\nThe details are in the log.");
            return false;
        }
        finally
        {
            IsBusy = false;
            IsCancelling = false;
            ProgressText = string.Empty;
            _cts.Dispose();
            _cts = null;
        }
    }

    public Task ApplyTweaksAsync(IReadOnlyList<TweakItemViewModel> items, bool apply) =>
        RunBatchAsync(items, apply ? BatchKind.Apply : BatchKind.Revert, confirmed: false);

    /// <summary>Applies, reverts or resets a set of tweaks with confirmation, restore point, journal and summary.</summary>
    public async Task<BatchSummary?> RunBatchAsync(IReadOnlyList<TweakItemViewModel> items, BatchKind kind, bool confirmed)
    {
        var apply = kind == BatchKind.Apply;
        var batch = items.Where(i => i.IsAvailable).Distinct().ToList();
        if (batch.Count == 0)
        {
            return null;
        }

        if (apply && !CheckExclusiveConflicts(batch))
        {
            return null;
        }

        if (apply && !ConfirmHighRisk(batch))
        {
            return null;
        }

        if (apply && !ConfirmIrreversible(batch))
        {
            return null;
        }

        if (!confirmed && kind == BatchKind.Revert && batch.Count > 1 && !IsDryRun
            && !Dialogs.Confirm("Revert tweaks", $"{batch.Count} tweaks will be returned to the values saved before they were applied. Settings MixonTweaks has no saved value for are left as they are.", "Revert"))
        {
            return null;
        }

        if (!confirmed && kind == BatchKind.ResetToDefaults && !IsDryRun
            && !Dialogs.Confirm("Reset to Windows defaults", $"{batch.Count} tweak(s) will be set to the documented Windows default values instead of your saved original values. Use this only when the original values are not available or not wanted.", "Reset"))
        {
            return null;
        }

        var single = batch.Count == 1;
        BatchSummary? summary = null;
        foreach (var item in batch)
        {
            item.IsWorking = true;
        }

        var title = IsDryRun ? "Previewing changes" : kind switch
        {
            BatchKind.Apply => "Applying tweaks",
            BatchKind.Revert => "Reverting tweaks",
            _ => "Resetting to Windows defaults",
        };
        var ok = await RunAsync(title, async scope =>
        {
            if (!IsDryRun && kind != BatchKind.Revert && !await EnsureRestorePointAsync(scope).ConfigureAwait(true))
            {
                return;
            }

            var progress = new Progress<BatchProgress>(p =>
                scope.Report(100.0 * p.Done / Math.Max(1, p.Total), p.CurrentName.Length == 0 ? "Finishing" : $"{p.Done + 1}/{p.Total}: {p.CurrentName}"));
            summary = await Services.Batch.RunAsync(batch.Select(i => i.Definition).ToList(), kind, progress, scope.Token, scope.Output).ConfigureAwait(true);
            scope.Report(null, "Checking the result");
            await DetectAffectedAsync(batch).ConfigureAwait(true);
        }).ConfigureAwait(true);

        foreach (var item in batch)
        {
            item.IsWorking = false;
            item.RefreshToggle();
        }

        UpdateAppliedCount();
        RefreshLists();
        if (summary is null)
        {
            if (!ok)
            {
                await RedetectAsync(batch).ConfigureAwait(true);
            }

            return null;
        }

        if (!summary.DryRun)
        {
            foreach (var result in summary.Results.Where(r => r.Outcome == OperationOutcome.Succeeded))
            {
                if (FindItem(result.TweakId) is { } done)
                {
                    done.IsSelected = false;
                }
            }
        }

        await ShowSummaryAsync(summary, single).ConfigureAwait(true);
        return summary;
    }

    /// <summary>
    /// Restore my original state: reverts every tweak that has a backup, then puts every other setting
    /// MixonTweaks ever changed back to the recorded original, and verifies the result.
    /// </summary>
    public async Task RestoreOriginalStateAsync()
    {
        var withBackup = AllItems.Where(i => Services.Backups.Has(i.Id)).ToList();
        var touched = Services.Engine.Original.Touched.Count;
        if (withBackup.Count == 0 && touched == 0)
        {
            Dialogs.Info("Restore my original state", "MixonTweaks has not changed anything on this PC, so there is nothing to restore.");
            return;
        }

        if (!IsDryRun && !Dialogs.Confirm(
                "Restore my original state",
                $"Every setting MixonTweaks changed ({touched} recorded, {withBackup.Count} tweak(s) with a backup) is put back to the value it had before MixonTweaks changed it. Settings MixonTweaks never touched stay as they are. Each setting is read back afterwards to confirm it.",
                "Restore"))
        {
            return;
        }

        var summary = new BatchSummary { IsApply = false, Kind = BatchKind.Revert, DryRun = IsDryRun };
        var differences = new List<string>();
        var ok = await RunAsync(IsDryRun ? "Previewing the original state" : "Restoring the original state", async scope =>
        {
            var progress = new Progress<BatchProgress>(p =>
                scope.Report(100.0 * p.Done / Math.Max(1, p.Total), p.CurrentName.Length == 0 ? "Finishing" : $"{p.Done + 1}/{p.Total}: {p.CurrentName}"));
            if (withBackup.Count > 0)
            {
                var reverted = await Services.Batch.RunAsync(withBackup.Select(i => i.Definition).ToList(), BatchKind.Revert, progress, scope.Token, scope.Output).ConfigureAwait(true);
                summary.Results.AddRange(reverted.Results);
                summary.Cancelled = reverted.Cancelled;
            }

            if (summary.Cancelled)
            {
                return;
            }

            scope.Report(null, "Restoring settings without a per-tweak backup");
            summary.Results.AddRange(await Task.Run(() => Services.Engine.RestoreTouchedOriginalsAsync(scope.Token, scope.Output), scope.Token).ConfigureAwait(true));
            if (!IsDryRun)
            {
                scope.Report(null, "Reading every restored setting back");
                differences.AddRange(await Task.Run(() => Services.Engine.CompareWithOriginalAsync(true, scope.Token), scope.Token).ConfigureAwait(true));
            }

            await DetectAffectedAsync(AllItems.Where(i => i.IsAvailable).ToList()).ConfigureAwait(true);
        }).ConfigureAwait(true);

        UpdateAppliedCount();
        RefreshLists();
        if (!ok && summary.Results.Count == 0)
        {
            return;
        }

        if (!IsDryRun)
        {
            Services.Log.Info(differences.Count == 0
                ? "Original state confirmed: every setting MixonTweaks changed reads back as it was originally."
                : $"{differences.Count} setting(s) differ from the original state after the restore.");
        }

        await ShowSummaryAsync(summary, false, differences).ConfigureAwait(true);
    }

    /// <summary>Reverts the tweaks applied by the last batch.</summary>
    public async Task RevertLastBatchAsync()
    {
        var tweaks = Services.Batch.LastBatchToRevert();
        if (tweaks.Count == 0)
        {
            Dialogs.Info("Revert last batch", "The last batch did not apply anything that can still be reverted.");
            return;
        }

        var items = tweaks.Select(t => FindItem(t.Id)).OfType<TweakItemViewModel>().ToList();
        if (!IsDryRun && !Dialogs.Confirm("Revert last batch", $"{items.Count} tweak(s) applied in the last batch will be reverted to their saved values.", "Revert", new[] { new DialogSection("Tweaks", null, items.Select(i => i.Name).ToList()) }))
        {
            return;
        }

        await RunBatchAsync(items, BatchKind.Revert, confirmed: true).ConfigureAwait(true);
    }

    /// <summary>Resets every applied tweak to the documented Windows default.</summary>
    public async Task ResetAllToWindowsDefaultsAsync()
    {
        var applied = AllItems.Where(i => i.IsAvailable && (i.IsApplied || i.Status.Kind == TweakStatusKind.Partial)).ToList();
        if (applied.Count == 0)
        {
            Dialogs.Info("Reset to Windows defaults", "No tweak is applied on this PC.");
            return;
        }

        await RunBatchAsync(applied, BatchKind.ResetToDefaults, confirmed: false).ConfigureAwait(true);
    }

    private bool ConfirmIrreversible(IReadOnlyList<TweakItemViewModel> batch)
    {
        var irreversible = batch.Where(i => i.Definition.IrreversibleReason is not null && !i.IsApplied).ToList();
        if (irreversible.Count == 0 || IsDryRun)
        {
            return true;
        }

        return Dialogs.Confirm(
            "Changes that may not be reversible",
            $"{irreversible.Count} selected tweak(s) may not be fully reversible. Read why before you continue:",
            "I understand, apply",
            irreversible.Select(i => new DialogSection(i.Name, i.Definition.IrreversibleReason, Array.Empty<string>())).ToList());
    }

    private bool CheckExclusiveConflicts(IReadOnlyList<TweakItemViewModel> batch)
    {
        var conflicts = batch.Where(i => i.Definition.ExclusiveGroup is not null)
            .GroupBy(i => i.Definition.ExclusiveGroup!)
            .Where(g => g.Count() > 1)
            .Select(g => new DialogSection("Choose only one of:", null, g.Select(i => i.Name).ToList()))
            .ToList();
        if (conflicts.Count == 0)
        {
            return true;
        }

        Dialogs.Info("Conflicting tweaks selected", "Some selected tweaks are alternatives to each other. Keep only one of each group selected and try again.", conflicts);
        return false;
    }

    private bool ConfirmHighRisk(IReadOnlyList<TweakItemViewModel> batch)
    {
        var risky = batch.Where(i => i.Risk == RiskLevel.High && !i.IsApplied).ToList();
        if (risky.Count == 0 || !Services.Settings.ConfirmHighRisk)
        {
            return true;
        }

        var sections = risky.Select(i => new DialogSection(i.Name, i.Warning ?? i.Description, i.Definition.Actions.Where(a => a.AppliesTo(Services.Profile)).Select(a => a.Describe()).ToList())).ToList();
        return Dialogs.Confirm(
            "High-risk tweaks",
            $"{risky.Count} high-risk tweak(s) will be applied. They can be reverted, but read what each one changes first:",
            "Apply anyway",
            sections);
    }

    /// <summary>
    /// Creates a restore point before every batch that changes something (when enabled in Settings). The
    /// 24-hour limit of Windows is lifted for this. When the user chose to continue without System
    /// Protection, they are not asked again in this session.
    /// </summary>
    private async Task<bool> EnsureRestorePointAsync(OperationScope scope)
    {
        if (_restorePointSkipped || !Services.Settings.CreateRestorePoint)
        {
            return true;
        }

        scope.Report(null, "Creating a restore point");
        var (outcome, message) = await Services.RestorePoints.CreateAsync("MixonTweaks: before changes", false, scope.Token).ConfigureAwait(true);
        if (outcome == RestorePointOutcome.Created)
        {
            return true;
        }

        if (outcome == RestorePointOutcome.ProtectionDisabled)
        {
            var choice = Dialogs.Show("Restore point", "System Protection is turned off on this PC, so no restore point can be created.\n\nMixonTweaks still saves the original value of every change it makes, so tweaks can be reverted either way.", null,
                new DialogButton("Turn on and create", "enable", true),
                new DialogButton("Continue without", "skip"),
                new DialogButton("Cancel", DialogService.Cancel, false, true));
            if (choice == "skip")
            {
                _restorePointSkipped = true;
                return true;
            }

            if (choice != "enable")
            {
                return false;
            }

            scope.Report(null, "Turning on System Protection and creating a restore point");
            (outcome, message) = await Services.RestorePoints.CreateAsync("MixonTweaks: before changes", true, scope.Token).ConfigureAwait(true);
            if (outcome == RestorePointOutcome.Created)
            {
                return true;
            }
        }

        Services.Log.Warn($"Restore point not created: {message}");
        var go = Dialogs.Confirm("Restore point", $"The restore point could not be created:\n{message}\n\nContinue without a restore point? The original values are still backed up by MixonTweaks.", "Continue");
        _restorePointSkipped = go;
        return go;
    }

    private async Task DetectAffectedAsync(IReadOnlyList<TweakItemViewModel> batch)
    {
        var affected = new HashSet<TweakItemViewModel>(batch);
        foreach (var item in batch)
        {
            if (item.Definition.ExclusiveGroup is { } group)
            {
                affected.UnionWith(AllItems.Where(i => i.Definition.ExclusiveGroup == group));
            }

            foreach (var signature in item.Definition.Actions.Select(a => a.Signature))
            {
                if (_bySignature.TryGetValue(signature, out var sharing))
                {
                    affected.UnionWith(sharing);
                }
            }
        }

        if (batch.Any(i => i.Definition.Actions.Any(a => a is Core.Engine.Actions.AppxRemoveAction)))
        {
            await Services.Platform.Appx.GetInventoryAsync(true, CancellationToken.None).ConfigureAwait(true);
        }

        foreach (var item in affected.Where(i => i.IsAvailable))
        {
            item.Status = await DetectOneAsync(Services.Engine, item, CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async Task RedetectAsync(IReadOnlyList<TweakItemViewModel> items)
    {
        foreach (var item in items)
        {
            item.Status = await DetectOneAsync(Services.Engine, item, CancellationToken.None).ConfigureAwait(true);
        }

        RefreshLists();
    }

    private async Task ShowSummaryAsync(BatchSummary summary, bool single, IReadOnlyList<string>? differences = null)
    {
        if (summary.DryRun)
        {
            var planned = summary.Results.SelectMany(r => r.Planned.Select(p => $"{r.TweakName}: {p}")).ToList();
            Dialogs.Info(
                "Preview (dry run)",
                planned.Count == 0 ? "Nothing would change." : $"{planned.Count} change(s) would be made. Nothing was changed. Turn off \"Preview only\" to make them.",
                planned.Count == 0 ? null : new[] { new DialogSection("Planned changes", null, planned) });
            return;
        }

        var verb = summary.Kind switch
        {
            BatchKind.Apply => "applied",
            BatchKind.ResetToDefaults => "reset",
            _ => "reverted",
        };
        var restart = summary.Restart;
        if (restart > PendingRestart)
        {
            PendingRestart = restart;
        }

        var notStuck = summary.Results.SelectMany(r => r.NotStuck.Select(n => $"{r.TweakName}: {n}")).ToList();
        if (single && summary.Failed == 0 && !summary.Cancelled && notStuck.Count == 0)
        {
            var result = summary.Results.FirstOrDefault();
            if (result?.Outcome == OperationOutcome.Skipped)
            {
                Dialogs.Info(result.TweakName, result.Message);
            }

            return;
        }

        var sections = new List<DialogSection>();
        var failed = summary.Results.Where(r => r.Outcome == OperationOutcome.Failed).ToList();
        if (failed.Count > 0)
        {
            sections.Add(new DialogSection($"Failed ({failed.Count})", "These were rolled back to their previous state.", failed.Select(r => $"{r.TweakName}: {r.Message}").ToList()));
        }

        if (notStuck.Count > 0)
        {
            sections.Add(new DialogSection($"Did not stick ({notStuck.Count})", "These were changed, but read back different right away: Group Policy, a driver or OEM software sets them. They are not wrong, they just have no effect on this PC.", notStuck));
        }

        if (differences is not null)
        {
            sections.Add(differences.Count == 0
                ? new DialogSection("Verified", "Every setting MixonTweaks changed reads back exactly as it was before.", Array.Empty<string>())
                : new DialogSection($"Differs from the original ({differences.Count})", "These settings read back different from the recorded original (something else changed them, or they need a restart).", differences));
        }

        var skipped = summary.Results.Where(r => r.Outcome == OperationOutcome.Skipped).ToList();
        if (skipped.Count > 0)
        {
            sections.Add(new DialogSection($"Skipped ({skipped.Count})", null, skipped.Select(r => $"{r.TweakName}: {r.Message}").ToList()));
        }

        var title = summary.Cancelled ? "Cancelled" : failed.Count > 0 ? "Finished with errors" : "Done";
        var message = $"{summary.Succeeded} {verb}, {summary.Failed} failed, {summary.Skipped} skipped{(summary.Cancelled ? "; the rest was cancelled" : string.Empty)}.";

        if (restart == RestartKind.ExplorerRestart && Services.Settings.AutoRestartExplorer && summary.Succeeded > 0 && !single)
        {
            await Services.Shell.RestartExplorerAsync(CancellationToken.None).ConfigureAwait(true);
            PendingRestart = PendingRestart == RestartKind.ExplorerRestart ? RestartKind.None : PendingRestart;
            message += "\n\nExplorer was restarted to show the changes.";
            restart = RestartKind.None;
        }

        var buttons = new List<DialogButton>();
        switch (restart)
        {
            case RestartKind.Reboot:
                message += "\n\nSome changes need a restart of the PC.";
                buttons.Add(new DialogButton("Restart now", "reboot", true));
                break;
            case RestartKind.SignOut:
                message += "\n\nSome changes need you to sign out and back in.";
                buttons.Add(new DialogButton("Sign out now", "signout", true));
                break;
            case RestartKind.ExplorerRestart:
                message += "\n\nSome changes are visible after Explorer restarts.";
                buttons.Add(new DialogButton("Restart Explorer", "explorer", true));
                break;
        }

        buttons.Add(new DialogButton(buttons.Count == 0 ? "OK" : "Later", DialogService.Cancel, buttons.Count == 0, true));
        var choice = Dialogs.Show(title, message, sections, buttons.ToArray());
        await HandleRestartChoiceAsync(choice).ConfigureAwait(true);
    }

    private async Task HandleRestartChoiceAsync(string choice)
    {
        switch (choice)
        {
            case "reboot":
                Services.Log.Info("User chose to restart the PC.");
                await Services.Shell.RebootAsync(CancellationToken.None).ConfigureAwait(true);
                break;
            case "signout":
                Services.Log.Info("User chose to sign out.");
                await Services.Shell.SignOutAsync(CancellationToken.None).ConfigureAwait(true);
                break;
            case "explorer":
                await Services.Shell.RestartExplorerAsync(CancellationToken.None).ConfigureAwait(true);
                if (PendingRestart == RestartKind.ExplorerRestart)
                {
                    PendingRestart = RestartKind.None;
                }

                break;
        }
    }

    public void Navigate(PageViewModel page)
    {
        SearchText = string.Empty;
        SelectedNavItem = page;
    }

    /// <summary>Asks the user for a game's exe. Safe to call from any thread.</summary>
    private static string? PickGameExe()
    {
        return Application.Current.Dispatcher.Invoke(() =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Choose the game's .exe file",
                Filter = "Programs (*.exe)|*.exe",
                CheckFileExists = true,
            };
            return dialog.ShowDialog(Application.Current.MainWindow) == true ? dialog.FileName : null;
        });
    }

    public void OpenPath(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            Services.Log.Warn($"Could not open {path}: {ex.Message}");
            Dialogs.Info("Could not open", $"{path}\n\n{ex.Message}");
        }
    }

    public void RefreshLists()
    {
        foreach (var page in Pages.OfType<TweakPageViewModel>())
        {
            page.List.Refresh();
        }

        foreach (var page in Pages.OfType<NetworkViewModel>())
        {
            page.List.Refresh();
        }

        Search.List.Refresh();
    }

    partial void OnSelectedNavItemChanged(PageViewModel? value)
    {
        if (value is not null)
        {
            _ = value.OnNavigatedToAsync();
        }
    }

    partial void OnSearchTextChanged(string value) => Search.SetQuery(value);

    [RelayCommand(CanExecute = nameof(CanApply))]
    private Task ApplySelectedAsync() => ApplyTweaksAsync(AllItems.Where(i => i.IsSelected).ToList(), true);

    [RelayCommand(CanExecute = nameof(CanApply))]
    private Task RevertSelectedAsync() => ApplyTweaksAsync(AllItems.Where(i => i.IsSelected).ToList(), false);

    private bool CanApply() => !IsBusy && SelectedCount > 0;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void ClearSelection()
    {
        foreach (var item in AllItems)
        {
            item.IsSelected = false;
        }
    }

    [RelayCommand(CanExecute = nameof(IsBusy))]
    private void Cancel()
    {
        if (_cts is { IsCancellationRequested: false })
        {
            IsCancelling = true;
            ProgressText = "Cancelling…";
            Services.Log.Warn("Cancel requested by the user.");
            _cts.Cancel();
        }
    }

    [RelayCommand]
    private void ClearSearch() => SearchText = string.Empty;

    [RelayCommand]
    private void ToggleLog() => IsLogOpen = !IsLogOpen;

    [RelayCommand]
    private void CopyLog()
    {
        var text = string.Join(Environment.NewLine, LogEntries.Select(e => e.Format()));
        try
        {
            Clipboard.SetText(text);
        }
        catch (System.Runtime.InteropServices.COMException ex)
        {
            Services.Log.Warn($"Clipboard is busy: {ex.Message}");
        }
    }

    [RelayCommand]
    private void ClearLogView() => LogEntries.Clear();

    [RelayCommand]
    private void OpenLogFile()
    {
        if (LogFilePath is not null)
        {
            OpenPath(LogFilePath);
        }
    }

    [RelayCommand]
    private void OpenDataFolder(string? sub)
    {
        var folders = Services.Folders;
        var path = sub switch
        {
            "Logs" => folders.Logs,
            "Backups" => folders.Backups,
            "Config" => folders.Config,
            "Exports" => folders.Exports,
            _ => folders.Root,
        };
        Directory.CreateDirectory(path);
        OpenPath(path);
    }

    [RelayCommand]
    private async Task RunPendingRestartAsync()
    {
        var action = PendingRestart switch
        {
            RestartKind.Reboot => "reboot",
            RestartKind.SignOut => "signout",
            _ => "explorer",
        };
        if (action != "explorer" && !Dialogs.Confirm(PendingRestartAction, "Save your work in other programs first.", PendingRestartAction))
        {
            return;
        }

        await HandleRestartChoiceAsync(action).ConfigureAwait(true);
    }

    [RelayCommand]
    private void DismissRestart() => PendingRestart = RestartKind.None;

    private IReadOnlyList<TweakItemViewModel> ItemsIn(TweakCategory category) =>
        _items.Values.Where(i => i.Definition.IsIn(category)).ToList();

    private void UpdateAppliedCount() => AppliedCount = AllItems.Count(i => i.IsApplied);

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TweakItemViewModel.IsSelected))
        {
            SelectedCount = AllItems.Count(i => i.IsSelected);
        }
    }

    private void FlushLog()
    {
        if (_pendingLog.IsEmpty)
        {
            return;
        }

        while (_pendingLog.TryDequeue(out var entry))
        {
            LogEntries.Add(entry);
        }

        while (LogEntries.Count > MaxLogEntries)
        {
            LogEntries.RemoveAt(0);
        }

        LogAppended?.Invoke();
    }

    /// <summary>Raised after new log lines were added (the view scrolls to the end).</summary>
    public event Action? LogAppended;

    /// <summary>Stops background work when the window closes.</summary>
    public void Shutdown()
    {
        _logTimer.Stop();
        _detectCts?.Cancel();
        _cts?.Cancel();
    }
}
