using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using MixonTweaks.Core.Engine;
using MixonTweaks.Core.Platform;
using MixonTweaks.Core.Services;
using MixonTweaks.Tweaks;

namespace MixonTweaks.ViewModels;

public sealed partial class AppItemViewModel : ObservableObject
{
    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    private bool _isInstalled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    private string? _lastResult;

    public AppItemViewModel(AppEntry entry)
    {
        Entry = entry;
    }

    public AppEntry Entry { get; }

    public string Name => Entry.Name;

    public string WingetId => Entry.WingetId;

    public string Category => Entry.Category;

    public bool OpenSource => Entry.OpenSource;

    public string StatusText => LastResult ?? (IsInstalled ? "Installed" : string.Empty);
}

public sealed partial class AppInstallerViewModel : PageViewModel
{
    private const string AppInstallerStoreId = "9NBLGGH4NNS1";

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private bool _installedOnly;

    [ObservableProperty]
    private bool? _wingetAvailable;

    [ObservableProperty]
    private string? _message;

    [ObservableProperty]
    private int _selectedCount;

    public AppInstallerViewModel(IShellHost host)
        : base(host, "apps", "App Installer", "", "Install, upgrade and remove programs with winget from the official winget source. Nothing is downloaded from anywhere else.", "Tools")
    {
        Items = AppCatalog.All.Select(a => new AppItemViewModel(a)).ToList();
        foreach (var item in Items)
        {
            item.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(AppItemViewModel.IsSelected))
                {
                    SelectedCount = Items.Count(i => i.IsSelected);
                }
            };
        }

        View = new ListCollectionView(Items.ToList());
        View.GroupDescriptions.Add(new PropertyGroupDescription(nameof(AppItemViewModel.Category)));
        View.Filter = o => o is AppItemViewModel a
            && (!InstalledOnly || a.IsInstalled)
            && (SearchText.Trim().Length == 0 || a.Name.Contains(SearchText.Trim(), StringComparison.OrdinalIgnoreCase) || a.WingetId.Contains(SearchText.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    public IReadOnlyList<AppItemViewModel> Items { get; }

    public ListCollectionView View { get; }

    public bool WingetMissing => WingetAvailable == false;

    partial void OnSearchTextChanged(string value) => View.Refresh();

    partial void OnInstalledOnlyChanged(bool value) => View.Refresh();

    partial void OnWingetAvailableChanged(bool? value) => OnPropertyChanged(nameof(WingetMissing));

    protected override Task LoadAsync() => RefreshAsync();

    [RelayCommand]
    private Task RefreshAsync() => Host.RunAsync("Reading installed programs", async scope =>
    {
        scope.Report(null, "Checking winget");
        WingetAvailable = await Host.Services.Winget.IsAvailableAsync(scope.Token).ConfigureAwait(true);
        if (WingetAvailable != true)
        {
            Message = "winget (App Installer) was not found. Install or update \"App Installer\" from the Microsoft Store, or use Repair > Repair winget.";
            return;
        }

        scope.Report(null, "Reading installed programs (winget export)");
        var installed = await Host.Services.Winget.GetInstalledIdsAsync(scope.Token).ConfigureAwait(true);
        foreach (var item in Items)
        {
            item.IsInstalled = installed.Contains(item.WingetId);
        }

        Message = $"{Items.Count(i => i.IsInstalled)} of the {Items.Count} listed programs are installed.";
        View.Refresh();
    });

    [RelayCommand]
    private Task InstallSelectedAsync() => RunWingetAsync(WingetOperation.Install);

    [RelayCommand]
    private Task UpgradeSelectedAsync() => RunWingetAsync(WingetOperation.Upgrade);

    [RelayCommand]
    private Task UninstallSelectedAsync() => RunWingetAsync(WingetOperation.Uninstall);

    [RelayCommand]
    private async Task UpgradeAllAsync()
    {
        if (!Host.Dialogs.Confirm("Upgrade all", "winget will upgrade every installed program that has a newer version in the winget source, including programs not listed here.", "Upgrade all"))
        {
            return;
        }

        ToolResult? result = null;
        await Host.RunAsync("Upgrading all programs", async scope =>
        {
            scope.Report(null, "winget upgrade --all");
            result = await Host.Services.Winget.UpgradeAllAsync(scope.Output, scope.Token).ConfigureAwait(true);
        }).ConfigureAwait(true);
        if (result is not null)
        {
            Message = result.Summary;
            Host.Dialogs.Info("Upgrade all", result.Summary);
        }
    }

    [RelayCommand]
    private void ClearSelection()
    {
        foreach (var item in Items)
        {
            item.IsSelected = false;
        }
    }

    [RelayCommand]
    private void OpenAppInstallerInStore() => Host.OpenPath($"ms-windows-store://pdp/?productid={AppInstallerStoreId}");

    private async Task RunWingetAsync(WingetOperation operation)
    {
        var selected = Items.Where(i => i.IsSelected).ToList();
        if (selected.Count == 0)
        {
            Host.Dialogs.Info("App Installer", "Select at least one program first.");
            return;
        }

        if (WingetAvailable != true)
        {
            Host.Dialogs.Info("App Installer", Message ?? "winget is not available.");
            return;
        }

        var verb = operation switch
        {
            WingetOperation.Install => "Install",
            WingetOperation.Upgrade => "Upgrade",
            _ => "Uninstall",
        };
        if (operation == WingetOperation.Uninstall &&
            !Host.Dialogs.Confirm("Uninstall", $"{selected.Count} program(s) will be uninstalled silently.", "Uninstall", new[] { new DialogSection("Programs", null, selected.Select(s => s.Name).ToList()) }))
        {
            return;
        }

        var results = new List<(AppItemViewModel Item, ToolResult Result)>();
        await Host.RunAsync($"{verb} programs", async scope =>
        {
            for (var i = 0; i < selected.Count; i++)
            {
                var item = selected[i];
                scope.Report(100.0 * i / selected.Count, $"{verb} {item.Name} ({i + 1}/{selected.Count})");
                var result = await Host.Services.Winget.RunAsync(operation, item.WingetId, scope.Output, scope.Token).ConfigureAwait(true);
                results.Add((item, result));
                item.LastResult = result.Success ? null : "Failed";
                if (result.Success)
                {
                    item.IsInstalled = operation != WingetOperation.Uninstall;
                    item.IsSelected = false;
                }
            }
        }).ConfigureAwait(true);

        var failed = results.Where(r => !r.Result.Success).ToList();
        var reboot = results.Any(r => r.Result.NeedsReboot);
        var message = $"{results.Count - failed.Count} of {selected.Count} succeeded.{(results.Count < selected.Count ? " The rest was cancelled." : string.Empty)}{(reboot ? " Restart the PC to finish." : string.Empty)}";
        Message = message;
        View.Refresh();
        Host.Dialogs.Info($"{verb} finished", message, failed.Count > 0 ? new[] { new DialogSection("Failed", null, failed.Select(f => f.Result.Summary).ToList()) } : null);
    }
}

public sealed class PresetCardViewModel
{
    public PresetCardViewModel(Preset preset, IReadOnlyList<TweakItemViewModel> items, SystemProfile profile)
    {
        Preset = preset;
        Matching = items.Where(i => preset.Includes(i.Definition, profile)).ToList();
    }

    public Preset Preset { get; }

    public IReadOnlyList<TweakItemViewModel> Matching { get; }

    public string Name => Preset.Name;

    public string Description => Preset.Description;

    public string Glyph => Preset.Glyph;

    public bool RevertsEverything => Preset.RevertsEverything;

    public string CountText => RevertsEverything
        ? "Uses the saved backups"
        : $"{Matching.Count} tweaks, {Matching.Count(i => i.IsAvailable)} available on this PC";
}

public sealed partial class PresetsViewModel : PageViewModel
{
    [ObservableProperty]
    private string? _message;

    public PresetsViewModel(MainViewModel main)
        : base(main, "presets", "Presets", "", "Ready-made selections, plus import and export of your own selection as a JSON file.", "Tools")
    {
        Main = main;
        Cards = Presets.BuiltIn.Select(p => new PresetCardViewModel(p, main.AllItems, main.Services.Profile)).ToList();
    }

    public MainViewModel Main { get; }

    public IReadOnlyList<PresetCardViewModel> Cards { get; }

    public string OriginalStateText
    {
        get
        {
            var original = Main.Services.Engine.Original;
            var backups = Main.Services.Backups.All.Count;
            var recorded = original.CreatedUtc is { } created
                ? $"Original state recorded on {created.ToLocalTime():d} ({original.Count} settings{(original.IsComplete ? string.Empty : ", still recording")})."
                : "The original state is being recorded.";
            return $"{recorded} MixonTweaks has changed {original.Touched.Count} of them; {backups} tweak(s) have a backup of the value before the change.";
        }
    }

    protected override Task LoadAsync()
    {
        OnPropertyChanged(nameof(OriginalStateText));
        return Task.CompletedTask;
    }

    [RelayCommand]
    private async Task RestoreOriginalAsync()
    {
        await Main.RestoreOriginalStateAsync().ConfigureAwait(true);
        OnPropertyChanged(nameof(OriginalStateText));
    }

    [RelayCommand]
    private async Task RevertLastBatchAsync()
    {
        await Main.RevertLastBatchAsync().ConfigureAwait(true);
        OnPropertyChanged(nameof(OriginalStateText));
    }

    [RelayCommand]
    private async Task ResetDefaultsAsync()
    {
        await Main.ResetAllToWindowsDefaultsAsync().ConfigureAwait(true);
        OnPropertyChanged(nameof(OriginalStateText));
    }

    [RelayCommand]
    private void ExportBackups()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export backups",
            Filter = "MixonTweaks backup (*.zip)|*.zip",
            FileName = $"mixontweaks-backup_{DateTime.Now:yyyy-MM-dd_HH-mm}.zip",
            InitialDirectory = Main.Services.Folders.Exports,
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            Main.Services.Engine.Original.Save();
            var count = BackupArchive.Export(Main.Services.Backups.Directory, dialog.FileName, Main.Services.Profile.Build);
            Main.Services.Log.Info($"{count} backup file(s) exported to {dialog.FileName}");
            Message = $"{count} backup file(s) exported to {dialog.FileName}. Keep this file to restore your PC after reinstalling MixonTweaks.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Main.Services.Log.Error("Backup export failed", ex);
            Message = $"Export failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task ImportBackupsAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import backups",
            Filter = "MixonTweaks backup (*.zip)|*.zip",
            InitialDirectory = Main.Services.Folders.Exports,
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            var result = BackupArchive.Import(dialog.FileName, Main.Services.Backups.Directory, Main.Services.Engine.Original);
            Main.Services.Backups.Reload();
            Main.Services.Log.Info($"Backups imported from {dialog.FileName}: {result.Added} added, {result.Replaced} replaced by older originals, {result.OriginalEntries} original-state entries added.");
            Message = $"Imported: {result.Added} file(s) added, {result.Replaced} backup(s) replaced by older originals, {result.OriginalEntries} original setting(s) added.";
            OnPropertyChanged(nameof(OriginalStateText));
            await Main.DetectAllAsync().ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException or FormatException)
        {
            Main.Services.Log.Error("Backup import failed", ex);
            Message = $"Import failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private void Select(PresetCardViewModel? card)
    {
        if (card is null || card.RevertsEverything)
        {
            return;
        }

        foreach (var item in Main.AllItems)
        {
            item.IsSelected = false;
        }

        var count = 0;
        foreach (var item in card.Matching.Where(i => i.IsAvailable))
        {
            item.IsSelected = true;
            count++;
        }

        Message = $"{card.Name}: {count} tweaks selected. Review them on their pages or use Apply in the bottom bar.";
    }

    [RelayCommand]
    private async Task ApplyAsync(PresetCardViewModel? card)
    {
        if (card is null)
        {
            return;
        }

        if (card.RevertsEverything)
        {
            await Main.RestoreOriginalStateAsync().ConfigureAwait(true);
            OnPropertyChanged(nameof(OriginalStateText));
            return;
        }

        var items = card.Matching.Where(i => i.IsAvailable && !i.IsApplied).ToList();
        if (items.Count == 0)
        {
            Main.Dialogs.Info(card.Name, "Every tweak of this preset that is available on this PC is already applied.");
            return;
        }

        if (!Main.Dialogs.Confirm(card.Name, $"{items.Count} tweaks will be applied.", "Apply preset", new[] { new DialogSection("Tweaks", null, items.Select(i => $"{i.Name} ({i.CategoryTitle})").ToList()) }))
        {
            return;
        }

        await Main.ApplyTweaksAsync(items, true).ConfigureAwait(true);
    }

    [RelayCommand]
    private void Export()
    {
        var ids = Main.AllItems.Where(i => i.IsSelected).Select(i => i.Id).ToList();
        if (ids.Count == 0)
        {
            ids = Main.AllItems.Where(i => i.IsApplied).Select(i => i.Id).ToList();
        }

        if (ids.Count == 0)
        {
            Main.Dialogs.Info("Export preset", "Select tweaks first (or apply some): the export contains the selected tweaks, or the applied ones when nothing is selected.");
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Export preset",
            Filter = "MixonTweaks preset (*.json)|*.json",
            FileName = $"mixontweaks-preset_{DateTime.Now:yyyy-MM-dd}.json",
            InitialDirectory = Main.Services.Folders.Exports,
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            File.WriteAllText(dialog.FileName, Presets.Export(Path.GetFileNameWithoutExtension(dialog.FileName), ids));
            Main.Services.Log.Info($"Preset with {ids.Count} tweaks exported to {dialog.FileName}");
            Message = $"{ids.Count} tweaks exported to {dialog.FileName}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Main.Services.Log.Error("Preset export failed", ex);
            Message = $"Export failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private void Import()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import preset",
            Filter = "MixonTweaks preset (*.json)|*.json|All files (*.*)|*.*",
            InitialDirectory = Main.Services.Folders.Exports,
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            var (name, tweaks, unknown) = Presets.Import(File.ReadAllText(dialog.FileName), Main.Services.Engine.Catalog);
            foreach (var item in Main.AllItems)
            {
                item.IsSelected = false;
            }

            var unavailable = new List<string>();
            var selected = 0;
            foreach (var tweak in tweaks)
            {
                if (Main.FindItem(tweak.Id) is not { } item)
                {
                    continue;
                }

                if (item.IsAvailable)
                {
                    item.IsSelected = true;
                    selected++;
                }
                else
                {
                    unavailable.Add($"{item.Name}: {item.StatusDetail}");
                }
            }

            Main.Services.Log.Info($"Preset \"{name}\" imported from {dialog.FileName}: {selected} selected, {unavailable.Count} not available, {unknown.Count} unknown.");
            Message = $"\"{name}\": {selected} tweaks selected. Use Apply in the bottom bar.";
            var sections = new List<DialogSection>();
            if (unavailable.Count > 0)
            {
                sections.Add(new DialogSection("Not available on this PC", null, unavailable));
            }

            if (unknown.Count > 0)
            {
                sections.Add(new DialogSection("Unknown ids (ignored)", null, unknown));
            }

            Main.Dialogs.Info("Preset imported", Message, sections);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Main.Services.Log.Warn($"Preset import failed: {ex.Message}");
            Main.Dialogs.Info("Import failed", ex.Message);
        }
    }
}
