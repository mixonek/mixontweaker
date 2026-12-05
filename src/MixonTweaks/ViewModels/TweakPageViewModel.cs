using System.ComponentModel;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MixonTweaks.Core.Engine;
using MixonTweaks.Core.Platform;
using MixonTweaks.Core.Services;
using MixonTweaks.Tweaks;

namespace MixonTweaks.ViewModels;

/// <summary>A filtered, grouped, virtualized list of tweak cards.</summary>
public sealed partial class TweakListViewModel : ObservableObject
{
    private readonly IShellHost _host;
    private readonly TweakFilter _filter;
    private readonly Func<TweakItemViewModel, bool>? _extra;

    [ObservableProperty]
    private int _visibleCount;

    public TweakListViewModel(IShellHost host, IReadOnlyList<TweakItemViewModel> items, TweakFilter filter, string groupProperty, Func<TweakItemViewModel, bool>? extraFilter = null)
    {
        _host = host;
        _filter = filter;
        _extra = extraFilter;
        Items = items;
        View = new ListCollectionView(items.ToList());
        View.GroupDescriptions.Add(new PropertyGroupDescription(groupProperty));
        View.Filter = o => o is TweakItemViewModel item && _filter.Accepts(item) && (_extra?.Invoke(item) ?? true);
        _filter.Changed += Refresh;
        Refresh();
    }

    public IReadOnlyList<TweakItemViewModel> Items { get; }

    public ListCollectionView View { get; }

    public int TotalCount => Items.Count;

    public bool IsEmpty => VisibleCount == 0;

    public void Refresh()
    {
        View.Refresh();
        VisibleCount = View.Count;
        OnPropertyChanged(nameof(IsEmpty));
    }

    private IEnumerable<TweakItemViewModel> Visible() => View.Cast<TweakItemViewModel>();

    [RelayCommand]
    private void SelectRecommended()
    {
        foreach (var item in Visible())
        {
            item.IsSelected = item.Recommended && item.IsAvailable && !item.IsApplied;
        }
    }

    [RelayCommand]
    private void SelectAll()
    {
        foreach (var item in Visible().Where(i => i.IsAvailable))
        {
            item.IsSelected = true;
        }
    }

    [RelayCommand]
    private void SelectNone()
    {
        foreach (var item in Items)
        {
            item.IsSelected = false;
        }
    }

    [RelayCommand]
    private Task RefreshStatusAsync() => _host.RunAsync("Checking status", async scope =>
    {
        var platform = _host.Services.Platform;
        if (Items.Any(i => i.Definition.Actions.Any(a => a is Core.Engine.Actions.AppxRemoveAction)))
        {
            scope.Report(null, "Reading installed apps");
            await platform.Appx.GetInventoryAsync(true, scope.Token).ConfigureAwait(true);
        }

        if (Items.Any(i => i.Definition.Category == TweakCategory.Features))
        {
            scope.Report(null, "Reading Windows features");
            await platform.Features.GetFeaturesAsync(true, scope.Token).ConfigureAwait(true);
            await platform.Features.GetCapabilitiesAsync(true, scope.Token).ConfigureAwait(true);
        }

        await MainViewModel.DetectItemsAsync(_host.Services.Engine, Items, scope).ConfigureAwait(true);
        Refresh();
    });
}

/// <summary>A tweak category page (Privacy, Services, Debloat...).</summary>
public sealed partial class TweakPageViewModel : PageViewModel
{
    public TweakPageViewModel(IShellHost host, TweakCategory category, IReadOnlyList<TweakItemViewModel> items, TweakFilter filter, string section)
        : base(host, "cat-" + category.ToString().ToLowerInvariant(), CategoryInfo.Title(category), CategoryInfo.Glyph(category), CategoryInfo.Subtitle(category), section)
    {
        Category = category;
        List = new TweakListViewModel(host, items, filter, nameof(TweakItemViewModel.Group));
        if (category == TweakCategory.Services)
        {
            QuickSelectTitle = "Service presets";
            QuickSelectNote = "A preset only selects services; nothing changes until you press Apply. Every change can be reverted to the exact original startup type.";
            QuickSelections = new[] { Presets.ServiceSafe, Presets.ServiceGaming, Presets.ServiceAggressive }
                .Select(p => new PresetChoice(p, items, "services", host.Services.Profile))
                .ToList();
        }
        else if (category == TweakCategory.Debloat)
        {
            QuickSelectTitle = "Quick selections";
            QuickSelectNote = "These only select apps; nothing is removed until you press Apply. Removed apps can be reinstalled with Revert.";
            QuickSelections = new[]
                {
                    new Preset("apps-recommended", "Recommended", "Apps almost nobody uses (Microsoft and promoted third-party apps).", string.Empty,
                        (t, _) => t.Recommended && t.Actions.Any(a => a is Core.Engine.Actions.AppxRemoveAction)),
                    new Preset("apps-gaming", "Gaming apps", "Xbox apps and Game Bar. Do not remove them if you play Game Pass or Xbox games.", string.Empty,
                        (t, _) => t.Tags.Contains(PresetTags.AppGaming)),
                    new Preset("apps-oem", "Manufacturer apps", "Preinstalled apps from HP, Dell, Lenovo, ASUS and others that are present on this PC.", string.Empty,
                        (t, _) => t.Tags.Contains(PresetTags.AppOem)),
                }
                .Select(p => new PresetChoice(p, items, "apps", host.Services.Profile))
                .ToList();
        }
    }

    public TweakCategory Category { get; }

    public TweakListViewModel List { get; }

    /// <summary>Buttons that select a predefined subset of this page (service presets, app groups).</summary>
    public IReadOnlyList<PresetChoice> QuickSelections { get; } = Array.Empty<PresetChoice>();

    public bool HasQuickSelections => QuickSelections.Count > 0;

    public string QuickSelectTitle { get; } = string.Empty;

    public string QuickSelectNote { get; } = string.Empty;

    /// <summary>Extra one-shot tools shown above the list (e.g. battery reports on the Laptop page).</summary>
    public IReadOnlyList<OperationItemViewModel> Operations { get; init; } = Array.Empty<OperationItemViewModel>();

    public bool HasOperations => Operations.Count > 0;

    [RelayCommand]
    private void SelectPreset(PresetChoice? choice)
    {
        if (choice is null)
        {
            return;
        }

        foreach (var item in List.Items)
        {
            item.IsSelected = choice.Preset.Includes(item.Definition, Host.Services.Profile) && item.IsAvailable && !item.IsApplied;
        }
    }
}

/// <summary>A preset button that selects matching items.</summary>
public sealed class PresetChoice
{
    public PresetChoice(Preset preset, IReadOnlyList<TweakItemViewModel> items, string noun, SystemProfile profile)
    {
        Preset = preset;
        Count = items.Count(i => preset.Includes(i.Definition, profile));
        Noun = noun;
    }

    public string Noun { get; }

    public Preset Preset { get; }

    public string Name => Preset.Name;

    public string Description => Preset.Description;

    public int Count { get; }
}

/// <summary>Results of the global search across all categories.</summary>
public sealed partial class SearchPageViewModel : PageViewModel
{
    private string _query = string.Empty;

    public SearchPageViewModel(IShellHost host, IReadOnlyList<TweakItemViewModel> items, TweakFilter filter)
        : base(host, "search", "Search", "", "Results from every category.", string.Empty)
    {
        List = new TweakListViewModel(host, items, filter, nameof(TweakItemViewModel.CategoryTitle), item => _query.Length > 0 && item.Matches(_query));
    }

    public TweakListViewModel List { get; }

    public string Query => _query;

    public void SetQuery(string query)
    {
        _query = query.Trim();
        OnPropertyChanged(nameof(Query));
        List.Refresh();
    }
}

/// <summary>A one-shot tool with a Run button and its last result.</summary>
public sealed partial class OperationItemViewModel : ObservableObject
{
    private readonly IShellHost _host;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasResult))]
    private string? _resultText;

    [ObservableProperty]
    private bool _lastSucceeded;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOutputPath))]
    private string? _outputPath;

    public OperationItemViewModel(MaintenanceOperation operation, IShellHost host)
    {
        Operation = operation;
        _host = host;
    }

    public MaintenanceOperation Operation { get; }

    public string Name => Operation.Name;

    public string Description => Operation.Description;

    public string Group => Operation.Group;

    public string Glyph => Operation.Glyph;

    public string? Duration => Operation.Duration;

    public bool HasDuration => !string.IsNullOrEmpty(Operation.Duration);

    public bool HasResult => !string.IsNullOrEmpty(ResultText);

    public bool HasOutputPath => !string.IsNullOrEmpty(OutputPath);

    [RelayCommand]
    private async Task RunAsync()
    {
        if (Operation.Confirmation is not null && !_host.Dialogs.Confirm(Operation.Name, Operation.Confirmation, "Continue"))
        {
            return;
        }

        ToolResult? result = null;
        var completed = await _host.RunAsync(Operation.Name, async scope =>
        {
            scope.Report(null, Operation.Name);
            result = await Operation.Run(scope.Output, scope.Token).ConfigureAwait(true);
        }).ConfigureAwait(true);

        if (!completed || result is null)
        {
            ResultText = "Cancelled or failed. See the log for details.";
            LastSucceeded = false;
            return;
        }

        ResultText = result.Summary;
        LastSucceeded = result.Success;
        OutputPath = result.OutputPath;
        _host.Services.Log.Info($"{Operation.Name}: {(result.Success ? "OK" : "FAILED")} – {result.Summary}");
        if (result.NeedsReboot && result.Success)
        {
            var choice = _host.Dialogs.Show(Operation.Name, $"{result.Summary}\n\nA restart is needed to finish.", null,
                new DialogButton("Restart now", "restart", true), new DialogButton("Later", DialogService.Cancel, false, true));
            if (choice == "restart")
            {
                await _host.Services.Shell.RebootAsync(CancellationToken.None).ConfigureAwait(true);
            }
        }
        else if (result.OutputPath is not null && result.Success)
        {
            _host.OpenPath(result.OutputPath);
        }
    }

    [RelayCommand]
    private void OpenOutput()
    {
        if (OutputPath is not null)
        {
            _host.OpenPath(OutputPath);
        }
    }
}
