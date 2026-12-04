using CommunityToolkit.Mvvm.ComponentModel;
using MixonTweaks.Core.Engine;

namespace MixonTweaks.ViewModels;

public enum StatusFilter
{
    All,
    Applied,
    NotApplied,
    Available,
}

public enum RiskFilter
{
    All,
    Low,
    LowMedium,
    High,
}

/// <summary>Filters shared by all tweak lists and the global search.</summary>
public sealed partial class TweakFilter : ObservableObject
{
    [ObservableProperty]
    private StatusFilter _status;

    [ObservableProperty]
    private RiskFilter _risk;

    [ObservableProperty]
    private bool _recommendedOnly;

    public event Action? Changed;

    public static IReadOnlyList<KeyValuePair<StatusFilter, string>> StatusOptions { get; } = new[]
    {
        new KeyValuePair<StatusFilter, string>(StatusFilter.All, "Any status"),
        new KeyValuePair<StatusFilter, string>(StatusFilter.Applied, "Applied"),
        new KeyValuePair<StatusFilter, string>(StatusFilter.NotApplied, "Not applied"),
        new KeyValuePair<StatusFilter, string>(StatusFilter.Available, "Available here"),
    };

    public static IReadOnlyList<KeyValuePair<RiskFilter, string>> RiskOptions { get; } = new[]
    {
        new KeyValuePair<RiskFilter, string>(RiskFilter.All, "Any risk"),
        new KeyValuePair<RiskFilter, string>(RiskFilter.Low, "Low risk"),
        new KeyValuePair<RiskFilter, string>(RiskFilter.LowMedium, "Low + medium"),
        new KeyValuePair<RiskFilter, string>(RiskFilter.High, "High risk"),
    };

    public bool IsActive => Status != StatusFilter.All || Risk != RiskFilter.All || RecommendedOnly;

    public bool Accepts(TweakItemViewModel item)
    {
        var statusOk = Status switch
        {
            StatusFilter.Applied => item.Status.Kind is TweakStatusKind.Applied or TweakStatusKind.Partial,
            StatusFilter.NotApplied => item.Status.Kind is TweakStatusKind.NotApplied or TweakStatusKind.Partial,
            StatusFilter.Available => item.IsAvailable,
            _ => true,
        };
        var riskOk = Risk switch
        {
            RiskFilter.Low => item.Risk == RiskLevel.Low,
            RiskFilter.LowMedium => item.Risk != RiskLevel.High,
            RiskFilter.High => item.Risk == RiskLevel.High,
            _ => true,
        };
        return statusOk && riskOk && (!RecommendedOnly || item.Recommended);
    }

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void Reset()
    {
        Status = StatusFilter.All;
        Risk = RiskFilter.All;
        RecommendedOnly = false;
    }

    partial void OnStatusChanged(StatusFilter value) => RaiseChanged();

    partial void OnRiskChanged(RiskFilter value) => RaiseChanged();

    partial void OnRecommendedOnlyChanged(bool value) => RaiseChanged();

    private void RaiseChanged()
    {
        OnPropertyChanged(nameof(IsActive));
        Changed?.Invoke();
    }
}
