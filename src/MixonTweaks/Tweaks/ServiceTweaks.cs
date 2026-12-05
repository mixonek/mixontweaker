using MixonTweaks.Core.Engine;
using MixonTweaks.Core.Platform;
using static MixonTweaks.Tweaks.PresetTags;

namespace MixonTweaks.Tweaks;

/// <summary>
/// Windows services. Each tweak changes the startup type of one service (or a group that only works
/// together). Presets: Safe (only services almost nobody needs), Gaming (Safe + services a gaming
/// PC rarely needs, Xbox services kept), Aggressive (Gaming + services with visible side effects).
/// None of them raises FPS: a stopped service frees a few MB of RAM and almost no CPU time, so they are
/// rated placebo for performance and are not part of the Competitive or Laptop presets.
/// </summary>
public sealed class ServiceTweaks : CatalogSection
{
    private const ServiceStartMode Off = ServiceStartMode.Disabled;
    private const ServiceStartMode Manual = ServiceStartMode.Manual;
    private const ServiceStartMode Auto = ServiceStartMode.Automatic;
    private const ServiceStartMode Delayed = ServiceStartMode.AutomaticDelayed;

    protected override TweakCategory Category => TweakCategory.Services;

    protected override void Define()
    {
        Group("Rarely needed (Safe)");

        S("svc.mapsbroker", "Downloaded Maps Manager", "MapsBroker", Manual, Delayed,
            "Manages offline maps for the Maps app. Set to start only when Maps needs it instead of at every boot.")
            .Tags(ServiceSafe, ServiceGaming, ServiceAggressive, Standard, Battery);

        S("svc.retaildemo", "Retail Demo Service", "RetailDemo", Off, Manual,
            "Only used by store display PCs in retail demo mode.")
            .Tags(ServiceSafe, ServiceGaming, ServiceAggressive, Standard, Battery);

        S("svc.fax", "Fax", "Fax", Off, Manual,
            "Sends and receives faxes through a fax modem. Not needed without a fax modem.")
            .Tags(ServiceSafe, ServiceGaming, ServiceAggressive);

        S("svc.trkwks", "Distributed Link Tracking Client", "TrkWks", Manual, Auto,
            "Keeps shortcuts working when NTFS files move between computers on a domain network. Set to manual start; it still starts when needed.")
            .Tags(ServiceSafe, ServiceGaming, ServiceAggressive);

        S("svc.remote-registry", "Remote Registry", "RemoteRegistry", Off, Off,
            "Lets other computers edit this PC's registry over the network. Windows already disables it on client editions; this makes sure it stays disabled.")
            .Tags(ServiceSafe, ServiceGaming, ServiceAggressive, Standard);

        S("svc.wmp-network", "Windows Media Player Network Sharing", "WMPNetworkSvc", Off, Manual,
            "Shares the Windows Media Player library on the network (legacy, Windows 10).")
            .Tags(ServiceSafe, ServiceGaming, ServiceAggressive);

        S("svc.wallet", "WalletService", "WalletService", Off, Manual,
            "Hosts objects for the discontinued Wallet clients.")
            .Tags(ServiceSafe, ServiceGaming, ServiceAggressive);

        S("svc.ajrouter", "AllJoyn Router Service", "AJRouter", Off, Manual,
            "Routes AllJoyn messages for old IoT devices. Removed from new Windows builds; not needed by current devices.")
            .Tags(ServiceSafe, ServiceGaming, ServiceAggressive);

        S("svc.storsvc", "Storage Service", "StorSvc", Manual, Manual,
            "Provides storage settings and Storage Sense. Set to manual start; it starts when Settings needs it.")
            .Tags(ServiceSafe, ServiceGaming, ServiceAggressive);

        Svc("svc.edge-update", "Microsoft Edge Update services – manual",
                "Edge Update services start only when the Edge update tasks or Edge itself need them. Edge keeps updating.")
            .Service("edgeupdate", Manual, Delayed)
            .Service("edgeupdatem", Manual, Manual)
            .Tags(ServiceSafe, ServiceGaming, ServiceAggressive);

        Svc("svc.google-update", "Google Update services – manual",
                "Google Update services start only when Chrome or the update tasks need them. Chrome keeps updating.")
            .Service("gupdate", Manual, Delayed)
            .Service("gupdatem", Manual, Manual)
            .Tags(ServiceSafe, ServiceGaming, ServiceAggressive);

        S("svc.wisvc", "Windows Insider Service", "wisvc", Off, Manual,
            "Only used by the Windows Insider Program.")
            .Warning("Do not disable if this PC is enrolled in the Windows Insider Program.")
            .Tags(ServiceSafe, ServiceGaming, ServiceAggressive);

        Group("Gaming PC");

        S("svc.csc", "Offline Files", "CscService", Off, Manual,
            "Keeps copies of network share files available offline. Home PCs normally do not use Offline Files.")
            .Tags(ServiceGaming, ServiceAggressive);

        S("svc.semgr", "Payments and NFC/SE Manager", "SEMgrSvc", Off, Manual,
            "Manages NFC payments and secure elements. Desktop PCs have no NFC.")
            .Desktop().Tags(ServiceGaming, ServiceAggressive);

        S("svc.phonesvc", "Phone Service", "PhoneSvc", Off, Manual,
            "Manages the telephony state of the device (cellular calls).")
            .Tags(ServiceGaming, ServiceAggressive);

        S("svc.shared-access", "Internet Connection Sharing", "SharedAccess", Off, Manual,
            "Shares this PC's internet connection with other devices (classic ICS).")
            .Medium().Warning("Mobile hotspot and some VM network modes use ICS.")
            .Tags(ServiceGaming, ServiceAggressive);

        S("svc.wpcmon", "Parental Controls", "WpcMonSvc", Off, Manual,
            "Enforces Microsoft Family Safety restrictions.")
            .Warning("Do not disable on a child account that uses Microsoft Family Safety.")
            .Tags(ServiceGaming, ServiceAggressive);

        S("svc.inventory", "Inventory and Compatibility Appraisal", "InventorySvc", Off, Manual,
            "Collects an inventory of installed programs for compatibility checks and telemetry (Windows 11 22H2 and newer).")
            .MinBuild(22621).Tags(ServiceGaming, ServiceAggressive, Privacy);

        Group("Aggressive (visible side effects)");

        S("svc.sysmain", "SysMain (Superfetch)", "SysMain", Off, Auto,
            "Preloads frequently used programs into RAM. On SSDs the benefit and the cost are both small; disabling it can make app starts slightly slower and reduces background disk activity on HDDs.")
            .Medium().Effect(Effectiveness.Situational, "On a hard disk it stops background preloading that competes with games for the disk; on an SSD it changes nothing measurable.").Tags(ServiceAggressive);

        S("svc.wsearch", "Windows Search indexing", "WSearch", Off, Delayed,
            "Stops the search indexer. Start, Explorer and Outlook search still work but become much slower because every search scans files directly.")
            .Medium().Tags(ServiceAggressive);

        Svc("svc.xbox", "Xbox services",
                "Disables Xbox Live auth, game save sync, Xbox networking and accessory management.")
            .Service("XblAuthManager", Off, Manual)
            .Service("XblGameSave", Off, Manual)
            .Service("XboxNetApiSvc", Off, Manual)
            .Service("XboxGipSvc", Off, Manual)
            .Task(@"\Microsoft\XblGameSave\XblGameSaveTask")
            .Medium().Warning("Xbox app, Game Pass PC games, cloud saves and Xbox controllers' firmware updates stop working.")
            .Tags(ServiceAggressive);

        Svc("svc.print", "Print Spooler",
                "Disables printing. Also closes the print spooler attack surface on PCs without printers.")
            .Service("Spooler", Off, Auto)
            .Service("PrintNotify", Off, Manual)
            .Medium().Warning("Printing and \"Print to PDF\" stop working until reverted.")
            .Tags(ServiceAggressive);

        Svc("svc.remote-desktop", "Remote Desktop services",
                "Disables incoming Remote Desktop connections. Remote Desktop to other PCs keeps working.")
            .Service("TermService", Off, Manual)
            .Service("SessionEnv", Off, Manual)
            .Service("UmRdpService", Off, Manual)
            .Medium().Tags(ServiceAggressive);

        S("svc.hotspot", "Windows Mobile Hotspot", "icssvc", Off, Manual,
            "Shares the internet connection through the Mobile hotspot feature.")
            .Medium().Tags(ServiceAggressive);

        Svc("svc.smartcard", "Smart card services",
                "Disables smart card readers and smart card removal policy.")
            .Service("SCardSvr", Off, Manual)
            .Service("ScDeviceEnum", Off, Manual)
            .Service("SCPolicySvc", Off, Manual)
            .Medium().Warning("Smart card and some security key sign-ins stop working.")
            .Tags(ServiceAggressive);

        Svc("svc.diagnostics", "Diagnostic Policy services",
                "Disables problem detection and the troubleshooting services.")
            .Service("DPS", Off, Auto)
            .Service("WdiServiceHost", Off, Manual)
            .Service("WdiSystemHost", Off, Manual)
            .Service("TroubleshootingSvc", Off, Manual)
            .Service("diagsvc", Off, Manual)
            .Medium().Warning("Windows troubleshooters, network diagnostics and the network usage view in Task Manager stop working.")
            .Tags(ServiceAggressive);

        S("svc.diagnostics-hub", "Diagnostics Hub Standard Collector", "diagnosticshub.standardcollector.service", Off, Manual,
            "Collects ETW traces for diagnostics tools.")
            .Medium().Warning("Visual Studio performance profiling needs this service.")
            .Tags(ServiceAggressive);

        S("svc.pca", "Program Compatibility Assistant", "PcaSvc", Off, Manual,
            "Detects old programs with known compatibility problems and offers fixes.")
            .Medium().Tags(ServiceAggressive);

        S("svc.wia", "Windows Image Acquisition", "stisvc", Off, Manual,
            "Image acquisition for scanners and cameras.")
            .Medium().Warning("Scanners stop working.")
            .Tags(ServiceAggressive);

        S("svc.cdp", "Connected Devices Platform", "CDPSvc", Off, Delayed,
            "Connects to Bluetooth, phones and other devices for cross-device experiences.")
            .Medium().Warning("Nearby sharing, Phone Link and some Bluetooth/cast scenarios stop working.")
            .Tags(ServiceAggressive);

        Svc("svc.network-discovery", "Network discovery services",
                "Disables SSDP, UPnP Device Host and Function Discovery Resource Publication.")
            .Service("SSDPSRV", Off, Manual)
            .Service("upnphost", Off, Manual)
            .Service("FDResPub", Off, Manual)
            .Medium().Warning("This PC no longer appears in Network, and media streaming to TVs/DLNA devices stops working.")
            .Tags(ServiceAggressive);

        Group("Hardware you may not have");

        Svc("svc.bluetooth", "Bluetooth support",
                "Disables Bluetooth on this PC.")
            .Service("bthserv", Off, Manual)
            .Service("BthAvctpSvc", Off, Manual)
            .Desktop().High().Warning("All Bluetooth devices (mouse, keyboard, headphones, controllers) disconnect.");

        S("svc.touch-keyboard", "Touch Keyboard and Handwriting Panel", "TabletInputService", Off, Manual,
            "Touch keyboard and pen input (Windows 10).")
            .Win10Only().Desktop().High().Warning("Touch keyboard, pen input and the emoji panel (Win+.) stop working.");
    }

    private const string ServiceEffect = "Turns off a feature you do not use. Performance: a stopped service frees a few MB of RAM and almost no CPU time, so FPS and latency do not change measurably.";

    private TweakBuilder Svc(string id, string name, string description) =>
        T(id, name, description).Effect(Effectiveness.Placebo, ServiceEffect);

    private TweakBuilder S(string id, string name, string service, ServiceStartMode target, ServiceStartMode windowsDefault, string description) =>
        Svc(id, name, description + $" ({service}: {Core.Engine.Actions.ServiceStartAction.ServiceText(target)}, Windows default {Core.Engine.Actions.ServiceStartAction.ServiceText(windowsDefault)})")
            .Service(service, target, windowsDefault);
}
