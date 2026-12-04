using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MixonTweaks.Core.Engine;
using MixonTweaks.Core.Services;

namespace MixonTweaks.ViewModels;

/// <summary>A DNS option in the drop-down (null provider = automatic).</summary>
public sealed record DnsChoice(DnsProvider? Provider)
{
    public string Name => Provider?.Name ?? "Automatic (from router / DHCP)";

    public string Detail => Provider is null ? "Use the DNS servers handed out by the network." : $"{string.Join(", ", Provider.IPv4)} · {Provider.Description}";
}

public sealed partial class NetworkViewModel : PageViewModel
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAdapter), nameof(HasBackup))]
    private NetworkAdapter? _selectedAdapter;

    [ObservableProperty]
    private DnsChoice _selectedDns;

    [ObservableProperty]
    private bool _includeIPv6 = true;

    [ObservableProperty]
    private string _staticIp = string.Empty;

    [ObservableProperty]
    private string _staticMask = "24";

    [ObservableProperty]
    private string _staticGateway = string.Empty;

    [ObservableProperty]
    private string _staticDns1 = string.Empty;

    [ObservableProperty]
    private string _staticDns2 = string.Empty;

    [ObservableProperty]
    private string? _message;

    public NetworkViewModel(IShellHost host, IReadOnlyList<TweakItemViewModel> items, TweakFilter filter)
        : base(host, "network", "Network & IP", CategoryInfo.Glyph(TweakCategory.Network), "Adapters, DNS, static IP, quick fixes and TCP/IP tweaks.", "Tweaks")
    {
        List = new TweakListViewModel(host, items, filter, nameof(TweakItemViewModel.Group));
        DnsChoices = new[] { new DnsChoice(null) }.Concat(DnsProvider.All.Select(p => new DnsChoice(p))).ToList();
        _selectedDns = DnsChoices[1];
        Operations = host.Services.Network.Operations().Select(o => new OperationItemViewModel(o, host)).ToList();
    }

    public TweakListViewModel List { get; }

    public ObservableCollection<NetworkAdapter> Adapters { get; } = new();

    public IReadOnlyList<DnsChoice> DnsChoices { get; }

    public IReadOnlyList<OperationItemViewModel> Operations { get; }

    public bool HasAdapter => SelectedAdapter is not null;

    public bool HasBackup => SelectedAdapter is not null && Host.Services.Network.HasBackup(SelectedAdapter);

    protected override Task LoadAsync() => RefreshAsync();

    [RelayCommand]
    private Task RefreshAsync() => Host.RunAsync("Reading network adapters", async scope =>
    {
        scope.Report(null, "Reading network adapters");
        var previous = SelectedAdapter?.InterfaceGuid;
        var adapters = await Host.Services.Network.GetAdaptersAsync(scope.Token).ConfigureAwait(true);
        Adapters.Clear();
        foreach (var adapter in adapters.OrderByDescending(a => a.IsUp).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase))
        {
            Adapters.Add(adapter);
        }

        SelectedAdapter = Adapters.FirstOrDefault(a => a.InterfaceGuid == previous) ?? Adapters.FirstOrDefault(a => a.IsUp) ?? Adapters.FirstOrDefault();
        Message = Adapters.Count == 0 ? "No network adapters were found." : null;
    });

    partial void OnSelectedAdapterChanged(NetworkAdapter? value)
    {
        if (value is null)
        {
            return;
        }

        StaticIp = value.IPv4 ?? string.Empty;
        StaticMask = value.PrefixLength > 0 ? value.PrefixLength.ToString(System.Globalization.CultureInfo.InvariantCulture) : "24";
        StaticGateway = value.Gateway ?? string.Empty;
        StaticDns1 = value.DnsV4.ElementAtOrDefault(0) ?? string.Empty;
        StaticDns2 = value.DnsV4.ElementAtOrDefault(1) ?? string.Empty;
    }

    [RelayCommand]
    private async Task ApplyDnsAsync()
    {
        if (SelectedAdapter is not { } adapter)
        {
            return;
        }

        await RunNetworkAsync($"Setting DNS on {adapter.Name}", token => Host.Services.Network.SetDnsAsync(adapter, SelectedDns.Provider, IncludeIPv6, token)).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task ApplyStaticAsync()
    {
        if (SelectedAdapter is not { } adapter)
        {
            return;
        }

        var prefix = int.TryParse(StaticMask.Trim().TrimStart('/'), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var p) ? p : NetworkService.MaskToPrefix(StaticMask.Trim());
        if (prefix is null)
        {
            Message = "The subnet must be a prefix length (24) or a mask (255.255.255.0).";
            return;
        }

        var dns = new[] { StaticDns1, StaticDns2 }.Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
        var error = NetworkService.ValidateStatic(StaticIp.Trim(), prefix.Value, StaticGateway.Trim(), dns);
        if (error is not null)
        {
            Message = error;
            return;
        }

        if (!Host.Dialogs.Confirm("Static IP address", $"{adapter.Name} will use {StaticIp.Trim()}/{prefix} with gateway {(StaticGateway.Trim().Length == 0 ? "(none)" : StaticGateway.Trim())}. A wrong address disconnects this PC from the network; the original configuration can be restored on this page.", "Apply"))
        {
            return;
        }

        await RunNetworkAsync($"Setting a static IP on {adapter.Name}", token => Host.Services.Network.SetStaticAsync(adapter, StaticIp.Trim(), prefix.Value, StaticGateway.Trim(), dns, token)).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task UseDhcpAsync()
    {
        if (SelectedAdapter is not { } adapter)
        {
            return;
        }

        await RunNetworkAsync($"Enabling DHCP on {adapter.Name}", token => Host.Services.Network.SetDhcpAsync(adapter, true, token)).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task RestoreOriginalAsync()
    {
        if (SelectedAdapter is not { } adapter)
        {
            return;
        }

        await RunNetworkAsync($"Restoring {adapter.Name}", token => Host.Services.Network.RestoreOriginalAsync(adapter, token)).ConfigureAwait(true);
    }

    private async Task RunNetworkAsync(string title, Func<CancellationToken, Task<ToolResult>> work)
    {
        ToolResult? result = null;
        await Host.RunAsync(title, async scope =>
        {
            scope.Report(null, title);
            result = await work(scope.Token).ConfigureAwait(true);
        }).ConfigureAwait(true);
        Message = result?.Summary ?? "Cancelled.";
        await RefreshAsync().ConfigureAwait(true);
        if (result is not null)
        {
            Message = result.Summary;
        }
    }
}
