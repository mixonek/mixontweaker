using MixonTweaks.Core.Engine;
using static MixonTweaks.Tweaks.PresetTags;

namespace MixonTweaks.Tweaks;

/// <summary>Windows Update behavior through official policies only (no service hacks, no file permission tricks).</summary>
public sealed class UpdateTweaks : CatalogSection
{
    protected override TweakCategory Category => TweakCategory.Updates;

    protected override void Define()
    {
        Group("Update mode");

        T("upd.mode-security", "Security updates only (defer feature updates 365 days)",
                "Policy: defers new Windows feature updates by 365 days and monthly quality updates by 4 days. Security fixes still install. Supported by Pro, Enterprise and Education.")
            .Lm(Paths.WindowsUpdate, "DeferFeatureUpdates", 1)
            .Lm(Paths.WindowsUpdate, "DeferFeatureUpdatesPeriodInDays", 365)
            .Lm(Paths.WindowsUpdate, "DeferQualityUpdates", 1)
            .Lm(Paths.WindowsUpdate, "DeferQualityUpdatesPeriodInDays", 4)
            .Exclusive("update-mode").NotHome().Medium();

        T("upd.mode-notify", "Notify before downloading updates",
                "Policy: Windows Update checks for updates but asks before downloading and installing them (AUOptions = 2). You must install updates yourself from Settings.")
            .Lm(Paths.AutoUpdate, "NoAutoUpdate", 0)
            .Lm(Paths.AutoUpdate, "AUOptions", 2)
            .Exclusive("update-mode").NotHome().High()
            .Warning("Security updates are no longer installed automatically. Check Windows Update regularly.");

        T("upd.mode-disabled", "Turn off automatic updates",
                "Policy: turns off automatic updates (NoAutoUpdate = 1). Windows does not download or install anything until you check manually in Settings.")
            .Lm(Paths.AutoUpdate, "NoAutoUpdate", 1)
            .Exclusive("update-mode").NotHome().High()
            .Warning("Your PC stops receiving security fixes automatically. Only use this temporarily.");

        T("upd.stay-on-windows-10", "Stay on Windows 10 22H2",
                "Policy: pins the feature version to Windows 10 22H2, so Windows Update does not offer the upgrade to Windows 11. Windows 10 security updates keep installing.")
            .Lm(Paths.WindowsUpdate, "TargetReleaseVersion", 1)
            .LmSz(Paths.WindowsUpdate, "ProductVersion", "Windows 10")
            .LmSz(Paths.WindowsUpdate, "TargetReleaseVersionInfo", "22H2")
            .Win10Only().NotHome();

        Group("Behavior");

        T("upd.no-auto-reboot", "No automatic restart while signed in",
                "Policy: Windows does not restart automatically to finish updates while a user is signed in.")
            .Lm(Paths.AutoUpdate, "NoAutoRebootWithLoggedOnUsers", 1)
            .NotHome().Recommended().Tags(Standard, Gaming);

        T("upd.asap-off", "Get the latest updates as soon as they are available",
                "Turns off the Settings toggle that installs optional non-security feature updates early.")
            .Lm(Paths.UpdateUx, "IsContinuousInnovationOptedIn", 0, 0)
            .Win11(22621).Tags(Standard);

        T("upd.drivers-off", "Driver updates through Windows Update",
                "Policy: Windows Update no longer installs drivers, and Windows does not search Windows Update for drivers of new devices. Install drivers from the PC or GPU vendor instead.")
            .Lm(Paths.WindowsUpdate, "ExcludeWUDriversInQualityUpdate", 1)
            .Lm(@"SOFTWARE\Microsoft\Windows\CurrentVersion\DriverSearching", "SearchOrderConfig", 0, 1)
            .Medium();

        T("upd.delivery-optimization-off", "Delivery Optimization peer-to-peer",
                "Policy: updates and Store apps are downloaded only from Microsoft (HTTP), never from or to other PCs (DODownloadMode = 0).")
            .Lm(@"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 0)
            .AlsoIn(TweakCategory.Network)
            .Recommended().Tags(Standard, Gaming, Battery, Privacy);

        T("upd.device-metadata-off", "Device companion apps and icons from the internet",
                "Policy: Windows no longer downloads device metadata (manufacturer apps and icons) when a device is connected.")
            .Lm(@"SOFTWARE\Policies\Microsoft\Windows\Device Metadata", "PreventDeviceMetadataFromNetwork", 1)
            .Tags(Standard, Debloat);

        T("upd.coinstallers-off", "Vendor co-installers (Razer, etc.)",
                "Stops driver packages from running vendor co-installers, which some peripherals use to install their software automatically when plugged in.")
            .Lm(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Device Installer", "DisableCoInstallers", 1, 0)
            .Medium().Tags(Debloat);

        T("upd.msrt-notify-off", "Malicious Software Removal Tool reports",
                "Policy: the monthly Malicious Software Removal Tool no longer sends infection reports to Microsoft. The tool itself still runs.")
            .Lm(@"SOFTWARE\Policies\Microsoft\MRT", "DontReportInfectionInformation", 1)
            .AlsoIn(TweakCategory.Privacy).Tags(Privacy);
    }
}
