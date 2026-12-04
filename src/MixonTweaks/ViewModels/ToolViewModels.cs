using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MixonTweaks.Core.Services;

namespace MixonTweaks.ViewModels;

public sealed partial class CleanupItemViewModel : ObservableObject
{
    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private string _sizeText = "Not scanned";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasResult))]
    private string? _resultText;

    public CleanupItemViewModel(CleanupTarget target)
    {
        Target = target;
        _isSelected = target.Recommended;
        if (target.Kind == CleanupKind.ComponentStore)
        {
            _sizeText = "Measured after cleanup";
        }
    }

    public CleanupTarget Target { get; }

    public string Name => Target.Name;

    public string Description => Target.Description;

    public long MeasuredBytes { get; set; }

    public bool HasResult => !string.IsNullOrEmpty(ResultText);
}

public sealed partial class CleanupViewModel : PageViewModel
{
    [ObservableProperty]
    private string _totalText = "Scan to see how much space can be freed.";

    [ObservableProperty]
    private string? _resultText;

    public CleanupViewModel(IShellHost host)
        : base(host, "cleanup", "Cleanup", "", "Delete temporary files and caches. Sizes are measured, and the freed space is what was actually deleted.", "Tools")
    {
        Items = CleanupService.DefaultTargets().Select(t => new CleanupItemViewModel(t)).ToList();
        foreach (var item in Items)
        {
            item.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(CleanupItemViewModel.IsSelected) && Items.Any(i => i.MeasuredBytes > 0))
                {
                    UpdateTotal();
                }
            };
        }
    }

    public IReadOnlyList<CleanupItemViewModel> Items { get; }

    protected override Task LoadAsync() => ScanAsync();

    [RelayCommand]
    private Task ScanAsync() => Host.RunAsync("Measuring files", async scope =>
    {
        var service = Host.Services.Cleanup;
        for (var i = 0; i < Items.Count; i++)
        {
            var item = Items[i];
            scope.Report(100.0 * i / Items.Count, $"Measuring {item.Name}");
            if (item.Target.Kind == CleanupKind.ComponentStore)
            {
                continue;
            }

            var bytes = await Task.Run(() => service.Measure(item.Target, scope.Token), scope.Token).ConfigureAwait(true);
            item.MeasuredBytes = bytes;
            item.SizeText = CleanupService.Format(bytes);
        }

        UpdateTotal();
    });

    [RelayCommand]
    private async Task CleanAsync()
    {
        var selected = Items.Where(i => i.IsSelected).ToList();
        if (selected.Count == 0)
        {
            Host.Dialogs.Info("Cleanup", "Select at least one item to clean.");
            return;
        }

        var permanent = selected.Where(i => i.Target.Kind != CleanupKind.Files || i.Target.Id is "dumps").Select(i => i.Name).ToList();
        if (!Host.Dialogs.Confirm("Cleanup", $"{selected.Count} item(s) will be deleted permanently. Files that are in use are skipped.", "Clean",
                permanent.Count > 0 ? new[] { new DialogSection("Note", "These cannot be undone:", permanent) } : null))
        {
            return;
        }

        long total = 0;
        var errors = new List<string>();
        await Host.RunAsync("Cleaning", async scope =>
        {
            var service = Host.Services.Cleanup;
            for (var i = 0; i < selected.Count; i++)
            {
                var item = selected[i];
                scope.Report(100.0 * i / selected.Count, $"Cleaning {item.Name}");
                var result = await Task.Run(() => service.CleanAsync(item.Target, scope.Output, scope.Token), scope.Token).ConfigureAwait(true);
                total += result.BytesFreed;
                item.ResultText = result.Error is null
                    ? $"{CleanupService.Format(result.BytesFreed)} freed{(result.FilesSkipped > 0 ? $", {result.FilesSkipped} file(s) in use skipped" : string.Empty)}"
                    : $"Failed: {result.Error}";
                if (result.Error is not null)
                {
                    errors.Add($"{item.Name}: {result.Error}");
                }

                if (item.Target.Kind != CleanupKind.ComponentStore)
                {
                    item.MeasuredBytes = service.Measure(item.Target, scope.Token);
                    item.SizeText = CleanupService.Format(item.MeasuredBytes);
                }
            }
        }).ConfigureAwait(true);

        UpdateTotal();
        ResultText = $"{CleanupService.Format(total)} freed.";
        Host.Services.Log.Info($"Cleanup finished: {CleanupService.Format(total)} freed.");
        Host.Dialogs.Info("Cleanup finished", $"{CleanupService.Format(total)} freed.", errors.Count > 0 ? new[] { new DialogSection("Problems", null, errors) } : null);
    }

    [RelayCommand]
    private void SelectRecommended()
    {
        foreach (var item in Items)
        {
            item.IsSelected = item.Target.Recommended;
        }
    }

    private void UpdateTotal()
    {
        var selected = Items.Where(i => i.IsSelected).Sum(i => i.MeasuredBytes);
        var all = Items.Sum(i => i.MeasuredBytes);
        TotalText = $"{CleanupService.Format(all)} found in total, {CleanupService.Format(selected)} in the selected items.";
    }
}

/// <summary>Repair tools grouped by area.</summary>
public sealed class RepairViewModel : PageViewModel
{
    public RepairViewModel(IShellHost host)
        : base(host, "repair", "Repair", "", "Built-in Windows repair tools. Output is shown live in the log panel.", "Tools")
    {
        Operations = host.Services.Repair.Operations().Select(o => new OperationItemViewModel(o, host)).ToList();
        View = new ListCollectionView(Operations.ToList());
        View.GroupDescriptions.Add(new PropertyGroupDescription(nameof(OperationItemViewModel.Group)));
    }

    public IReadOnlyList<OperationItemViewModel> Operations { get; }

    public ListCollectionView View { get; }
}

public sealed partial class StartupItemViewModel : ObservableObject
{
    private readonly StartupAppsViewModel _owner;

    [ObservableProperty]
    private bool _isEnabled;

    public StartupItemViewModel(StartupEntry entry, StartupAppsViewModel owner)
    {
        Entry = entry;
        _owner = owner;
        _isEnabled = entry.Enabled;
    }

    public StartupEntry Entry { get; private set; }

    public string Name => Entry.Name;

    public string Command => Entry.Command;

    public string Location => Entry.Location;

    public string Scope => Entry.Scope;

    partial void OnIsEnabledChanged(bool value)
    {
        if (value == Entry.Enabled)
        {
            return;
        }

        if (_owner.SetEnabled(Entry, value))
        {
            Entry = Entry with { Enabled = value };
        }
        else
        {
            IsEnabled = Entry.Enabled;
        }
    }
}

public sealed partial class StartupAppsViewModel : PageViewModel
{
    [ObservableProperty]
    private string? _message;

    public StartupAppsViewModel(IShellHost host)
        : base(host, "startup", "Startup apps", "", "Programs that start when you sign in. Turning one off works like Task Manager: nothing is deleted and it can be turned on again.", "Tools")
    {
    }

    public ObservableCollection<StartupItemViewModel> Items { get; } = new();

    protected override Task LoadAsync()
    {
        Refresh();
        return Task.CompletedTask;
    }

    [RelayCommand]
    private void Refresh()
    {
        Items.Clear();
        try
        {
            foreach (var entry in Host.Services.Startup.List())
            {
                Items.Add(new StartupItemViewModel(entry, this));
            }

            Message = Items.Count == 0 ? "No startup programs were found." : $"{Items.Count} startup program(s), {Items.Count(i => i.IsEnabled)} enabled.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Host.Services.Log.Error("Startup programs could not be read", ex);
            Message = $"Startup programs could not be read: {ex.Message}";
        }
    }

    public bool SetEnabled(StartupEntry entry, bool enabled)
    {
        try
        {
            Host.Services.Startup.SetEnabled(entry, enabled);
            Message = $"{entry.Name} {(enabled ? "enabled" : "disabled")}. The change applies at the next sign-in.";
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Host.Services.Log.Error($"Startup entry {entry.Name} could not be changed", ex);
            Message = $"{entry.Name} could not be changed: {ex.Message}";
            return false;
        }
    }

    [RelayCommand]
    private void OpenUserFolder() => Host.OpenPath(Environment.GetFolderPath(Environment.SpecialFolder.Startup));

    [RelayCommand]
    private void OpenCommonFolder() => Host.OpenPath(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup));
}

public sealed class LegacyItemViewModel
{
    public LegacyItemViewModel(LegacyPanel panel, bool isHome)
    {
        Panel = panel;
        IsSupported = !(panel.NotOnHome && isHome);
    }

    public LegacyPanel Panel { get; }

    public string Name => Panel.Name;

    public string Description => IsSupported ? Panel.Description : $"{Panel.Description} Not included in Windows Home.";

    public string Group => Panel.Group;

    public string Glyph => Panel.Glyph;

    public bool IsSupported { get; }
}

public sealed partial class LegacyPanelsViewModel : PageViewModel
{
    public LegacyPanelsViewModel(IShellHost host)
        : base(host, "legacy", "Legacy panels", "", "Classic Control Panel applets and management consoles, one click away.", "Tools")
    {
        Items = LegacyPanel.All.Select(p => new LegacyItemViewModel(p, host.Services.Profile.IsHome)).ToList();
        View = new ListCollectionView(Items.ToList());
        View.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LegacyItemViewModel.Group)));
    }

    public IReadOnlyList<LegacyItemViewModel> Items { get; }

    public ListCollectionView View { get; }

    [RelayCommand]
    private void Launch(LegacyItemViewModel? item)
    {
        if (item is null || !item.IsSupported)
        {
            return;
        }

        var path = item.Panel.ResolvePath();
        Host.Services.Log.Info($"Opening {item.Name}: {path} {item.Panel.Arguments}".TrimEnd());
        try
        {
            Process.Start(new ProcessStartInfo(path, item.Panel.Arguments) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            Host.Services.Log.Warn($"{item.Name} could not be opened: {ex.Message}");
            Host.Dialogs.Info(item.Name, $"{item.Name} could not be opened:\n{ex.Message}");
        }
    }
}

public sealed partial class SystemInfoViewModel : PageViewModel
{
    [ObservableProperty]
    private ListCollectionView? _view;

    [ObservableProperty]
    private string? _message;

    private IReadOnlyList<InfoItem> _items = Array.Empty<InfoItem>();

    public SystemInfoViewModel(IShellHost host)
        : base(host, "sysinfo", "System info", "", "Hardware, Windows, security and battery details (read-only), plus power reports.", "Tools")
    {
        Reports = host.Services.Reports.PowerReports(host.Services.Profile.HasBattery).Select(o => new OperationItemViewModel(o, host)).ToList();
    }

    public IReadOnlyList<OperationItemViewModel> Reports { get; }

    protected override Task LoadAsync() => RefreshAsync();

    [RelayCommand]
    private Task RefreshAsync() => Host.RunAsync("Reading system information", async scope =>
    {
        scope.Report(null, "Reading system information");
        _items = await Host.Services.SystemInfo.CollectAsync(scope.Token).ConfigureAwait(true);
        var view = new ListCollectionView(_items.ToList());
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(InfoItem.Section)));
        View = view;
        Message = null;
    });

    [RelayCommand]
    private void Export()
    {
        if (_items.Count == 0)
        {
            return;
        }

        try
        {
            var file = Host.Services.Reports.Export(_items);
            Message = $"Saved to {file}";
            Host.OpenPath(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Host.Services.Log.Error("System information could not be exported", ex);
            Message = $"Export failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private void Copy()
    {
        if (_items.Count == 0)
        {
            return;
        }

        try
        {
            Clipboard.SetText(SystemReports.Format(_items, DateTime.Now));
            Message = "Copied to the clipboard.";
        }
        catch (System.Runtime.InteropServices.COMException ex)
        {
            Message = $"The clipboard is busy: {ex.Message}";
        }
    }
}
