using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MixonTweaks.Core.Engine;

namespace MixonTweaks.ViewModels;

/// <summary>One tweak card. A single instance per tweak is shared by all pages, so selection and status stay in sync.</summary>
public sealed partial class TweakItemViewModel : ObservableObject
{
    private readonly IShellHost _host;
    private IReadOnlyList<string>? _changes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(IsOn), nameof(IsAvailable), nameof(StatusDetail), nameof(IsApplied), nameof(IsPartial), nameof(CanToggle), nameof(HasStatusDetail))]
    private TweakStatus _status = TweakStatus.Unknown;

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private bool _isExpanded;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanToggle))]
    private bool _isWorking;

    public TweakItemViewModel(TweakDefinition definition, IShellHost host, string? availabilityProblem)
    {
        Definition = definition;
        _host = host;
        if (availabilityProblem is not null)
        {
            _status = new TweakStatus(TweakStatusKind.NotAvailable, availabilityProblem);
        }
    }

    public TweakDefinition Definition { get; }

    public string Id => Definition.Id;

    public string Name => Definition.Name;

    public string Description => Definition.Description;

    public string Group => Definition.Group;

    public string CategoryTitle => CategoryInfo.Title(Definition.Category);

    /// <summary>Risk on this PC (power management tweaks are riskier on laptops).</summary>
    public RiskLevel Risk => Definition.RiskFor(_host.Services.Profile);

    public string RiskText => Risk switch
    {
        RiskLevel.High => "High risk",
        RiskLevel.Medium => "Medium risk",
        _ => "Low risk",
    };

    public bool Recommended => Definition.Recommended;

    public string? Warning => Definition.WarningFor(_host.Services.Profile);

    public bool HasWarning => !string.IsNullOrWhiteSpace(Warning);

    public Effectiveness Effectiveness => Definition.Effectiveness;

    /// <summary>Badge text for performance tweaks; null for tweaks without an effect note (privacy, interface...).</summary>
    public string? EffectivenessText => Definition.EffectNote is null ? null : Definition.Effectiveness switch
    {
        Effectiveness.Effective => "Effective",
        Effectiveness.Situational => "Situational",
        Effectiveness.Placebo => "Placebo",
        _ => "Harmful",
    };

    public bool HasEffectiveness => EffectivenessText is not null;

    public string? EffectNote => Definition.EffectNote;

    public bool HasEffectNote => !string.IsNullOrWhiteSpace(Definition.EffectNote);

    public string? RestartText => Definition.Restart switch
    {
        RestartKind.Reboot => "Restart required",
        RestartKind.SignOut => "Sign out required",
        RestartKind.ExplorerRestart => "Explorer restart",
        _ => null,
    };

    public bool HasRestart => RestartText is not null;

    public string Compatibility => Definition.CompatibilityText;

    public string StatusText => Status.Text;

    public string? StatusDetail => Status.Detail;

    public bool HasStatusDetail => !string.IsNullOrWhiteSpace(Status.Detail);

    public bool IsApplied => Status.Kind == TweakStatusKind.Applied;

    public bool IsPartial => Status.Kind == TweakStatusKind.Partial;

    public bool IsAvailable => Status.Kind != TweakStatusKind.NotAvailable;

    /// <summary>State of the toggle switch: on when applied, mixed when partially applied.</summary>
    public bool? IsOn => Status.Kind switch
    {
        TweakStatusKind.Applied => true,
        TweakStatusKind.Partial => null,
        _ => false,
    };

    public bool CanToggle => IsAvailable && !IsWorking && Status.Kind != TweakStatusKind.Unknown;

    /// <summary>What the tweak changes and how it is reverted (shown when the card is expanded).</summary>
    public IReadOnlyList<string> Changes => _changes ??= BuildChanges();

    public bool Matches(string query)
    {
        return Definition.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
            || Definition.Description.Contains(query, StringComparison.OrdinalIgnoreCase)
            || Definition.Id.Contains(query, StringComparison.OrdinalIgnoreCase)
            || Definition.Group.Contains(query, StringComparison.OrdinalIgnoreCase)
            || Definition.Tags.Any(t => t.Contains(query, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Forces the toggle to show the real state again (after a cancelled or failed click).</summary>
    public void RefreshToggle() => OnPropertyChanged(nameof(IsOn));

    [RelayCommand]
    private async Task ToggleAsync()
    {
        if (!CanToggle || _host.IsBusy)
        {
            RefreshToggle();
            return;
        }

        var apply = Status.Kind != TweakStatusKind.Applied;
        await _host.ApplyTweaksAsync(new[] { this }, apply).ConfigureAwait(true);
        RefreshToggle();
    }

    [RelayCommand]
    private void ToggleDetails() => IsExpanded = !IsExpanded;

    private List<string> BuildChanges()
    {
        var profile = _host.Services.Profile;
        var list = new List<string>();
        foreach (var action in Definition.Actions)
        {
            var scope = action.AppliesTo(profile) ? string.Empty : " (not used on this Windows version)";
            list.Add($"{action.KindLabel}: {action.Describe()}{scope}");
        }

        list.Add($"Revert: {(Definition.Actions.Count > 0 ? Definition.Actions[0].DescribeRevert() : "Restores the original state from the backup.")}");
        list.Add($"Id: {Definition.Id}");
        return list;
    }
}
