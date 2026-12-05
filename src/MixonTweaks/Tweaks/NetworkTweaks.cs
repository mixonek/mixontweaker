using MixonTweaks.Core.Engine;
using MixonTweaks.Core.Platform;
using static MixonTweaks.Tweaks.PresetTags;

namespace MixonTweaks.Tweaks;

/// <summary>Network stack tweaks. Adapter, DNS and IP settings are on the Network page itself.</summary>
public sealed class NetworkTweaks : CatalogSection
{
    private const string Interfaces = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces";
    private const string NetBtInterfaces = @"SYSTEM\CurrentControlSet\Services\NetBT\Parameters\Interfaces";

    protected override TweakCategory Category => TweakCategory.Network;

    protected override void Define()
    {
        Group("IPv6");

        T("net.ipv6-prefer-ipv4", "Prefer IPv4 over IPv6",
                "Keeps IPv6 enabled but makes Windows prefer IPv4 when a host has both addresses (DisabledComponents = 0x20). Helps with networks that have broken IPv6 routing.")
            .Lm(Paths.Tcpip6, "DisabledComponents", 0x20)
            .Exclusive("ipv6-components").Reboot();

        T("net.ipv6-disable", "Disable IPv6",
                "Disables IPv6 on all interfaces except loopback (DisabledComponents = 0xFF, the method Microsoft documents). Microsoft does not recommend this: some Windows features and ISPs using IPv6-only connectivity (DS-Lite) stop working.")
            .Lm(Paths.Tcpip6, "DisabledComponents", 0xFF)
            .Exclusive("ipv6-components").High().Reboot();

        T("net.teredo-off", "Teredo tunneling",
                "Turns off the Teredo IPv6-over-IPv4 tunnel by policy and with netsh. Some Xbox party chat and peer-to-peer features use Teredo.")
            .LmSz(@"SOFTWARE\Policies\Microsoft\Windows\TCPIP\v6Transition", "Teredo_State", "Disabled")
            .Action(SpecialActions.Netsh("teredo", ["interface", "teredo", "set", "state", "disabled"], ["interface", "teredo", "set", "state", "default"]))
            .Medium();

        Group("Latency");

        T("net.nagle-off", "Nagle's algorithm on all adapters",
                "Sets TcpAckFrequency=1 and TCPNoDelay=1 on every network interface so small TCP packets are sent and acknowledged immediately. Can lower latency in older TCP-based games and remote tools; most modern games use UDP and see no change.")
            .EachSubkey(RegHive.LocalMachine, Interfaces, "TcpAckFrequency", RegValue.DWord(1))
            .EachSubkey(RegHive.LocalMachine, Interfaces, "TCPNoDelay", RegValue.DWord(1))
            .Effect(Effectiveness.Placebo, "Almost every online game uses UDP or turns Nagle off for its own sockets, so ping does not change. TCPNoDelay is not a documented setting on current Windows versions, and TcpAckFrequency=1 only adds ACK traffic.")
            .AlsoIn(TweakCategory.Latency).Medium().Reboot();

        T("net.throttling-off", "Network throttling during media playback",
                "Turns off the Multimedia Class Scheduler network throttling (NetworkThrottlingIndex = 0xFFFFFFFF). By default Windows limits non-multimedia network processing to 10 packets/ms while audio or video plays; this only matters on fast (1 Gbit+) connections.")
            .Lm(Paths.Multimedia, "NetworkThrottlingIndex", 0xFFFFFFFFL, 10)
            .Effect(Effectiveness.Placebo, "The limit (about 10,000 packets per second) is far above what a game sends, so ping and FPS do not change. Can help large downloads on 1 Gbit+ connections while music or video plays.")
            .AlsoIn(TweakCategory.Latency).Reboot();

        Group("Name resolution & time");

        T("net.netbios-off", "NetBIOS over TCP/IP on all adapters",
                "Disables NetBIOS over TCP/IP on every adapter. Reduces broadcast traffic and closes an old attack surface; very old NAS devices and printers that are found by NetBIOS name only are no longer reachable by name.")
            .EachSubkey(RegHive.LocalMachine, NetBtInterfaces, "NetbiosOptions", RegValue.DWord(2), "Tcpip_")
            .Medium().Reboot().AlsoIn(TweakCategory.Privacy);

        T("net.ntp-pool", "Use pool.ntp.org for time sync",
                "Sets the Windows time server to pool.ntp.org (instead of time.windows.com) and forces a resync. Fixes clocks drifting when time.windows.com is slow or blocked.")
            .LmSz(@"SYSTEM\CurrentControlSet\Services\W32Time\Parameters", "NtpServer", "pool.ntp.org,0x8", "time.windows.com,0x9")
            .Action(SpecialActions.TimeResync());
    }
}
