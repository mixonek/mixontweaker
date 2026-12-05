using MixonTweaks.Core.Engine;
using MixonTweaks.Core.Engine.Actions;
using static MixonTweaks.Tweaks.PresetTags;

namespace MixonTweaks.Tweaks;

/// <summary>Battery and laptop power settings. Only shown on laptops (chassis type or battery). Power settings change the active plan.</summary>
public sealed class LaptopTweaks : CatalogSection
{
    private static readonly Guid AdaptiveBrightness = new("fbd9aa66-9553-4097-ba44-ed6e9d65eab8");
    private static readonly Guid StandbyNetworkPolicy = new("f15576e8-98b7-4186-b944-eafa664402d9");

    protected override TweakCategory Category => TweakCategory.Laptop;

    protected override void Define()
    {
        Group("Battery life");

        T("laptop.energy-saver-30", "Turn on battery/energy saver at 30%",
                "Battery saver (Energy saver on Windows 11 24H2) starts automatically at 30% instead of 20%.")
            .Power("Energy saver threshold", PowerGuids.SubEnergySaver, PowerGuids.EnergySaverThreshold, null, 30, null, 20)
            .Laptop().Tags(Battery);

        T("laptop.cpu-max-80-battery", "Limit maximum CPU speed to 80% on battery",
                "Sets Maximum processor state on battery to 80%. Usually disables turbo boost on battery, which lowers heat and noise and extends battery life; heavy tasks run slower on battery.")
            .Power("Maximum processor state", PowerGuids.SubProcessor, PowerGuids.ProcessorMax, null, 80, null, 100)
            .Effect(Effectiveness.Effective, "Longer battery life and a cooler, quieter laptop on battery; games and heavy work are slower on battery. Plugged-in performance is unchanged.")
            .Laptop().Medium().Tags(Battery);

        T("laptop.boost-off-battery", "Turn off processor boost on battery",
                "Sets Processor performance boost mode to Disabled on battery. Plugged-in performance is unchanged. Not every CPU exposes this setting.")
            .Power("Processor boost mode", PowerGuids.SubProcessor, PowerGuids.PerfBoostMode, null, 0, null, 2)
            .Effect(Effectiveness.Effective, "Longer battery life and less heat on battery; single-threaded work is noticeably slower on battery. Plugged-in performance is unchanged.")
            .Laptop().Medium().Tags(Battery);

        T("laptop.display-off-3min-battery", "Turn off the display after 3 minutes on battery",
                "Display timeout on battery set to 3 minutes.")
            .Power("Display timeout", PowerGuids.SubVideo, PowerGuids.VideoIdle, null, 180, null, 300)
            .Laptop().Tags(Battery);

        T("laptop.sleep-10min-battery", "Sleep after 10 minutes on battery",
                "Sleep timeout on battery set to 10 minutes.")
            .Power("Sleep timeout", PowerGuids.SubSleep, PowerGuids.StandbyIdle, null, 600, null, 900)
            .Laptop().Tags(Battery);

        T("laptop.critical-battery-hibernate", "Hibernate at critical battery level",
                "Critical battery action set to Hibernate, so open work is saved to disk instead of lost when the battery runs out.")
            .Power("Critical battery action", PowerGuids.SubBattery, PowerGuids.CriticalBatteryAction, null, 2, null, 2)
            .Laptop().Tags(Battery, LaptopBalanced);

        T("laptop.standby-network-off", "No network during Modern Standby",
                "Policy that disconnects Wi-Fi/Ethernet while the device sleeps in Modern Standby (S0). Saves battery in the bag; mail and chat do not sync while asleep. Has no effect on PCs with classic S3 sleep.")
            .Lm($@"SOFTWARE\Policies\Microsoft\Power\PowerSettings\{StandbyNetworkPolicy}", "ACSettingIndex", 0)
            .Lm($@"SOFTWARE\Policies\Microsoft\Power\PowerSettings\{StandbyNetworkPolicy}", "DCSettingIndex", 0)
            .Laptop().Tags(Battery);

        T("laptop.adaptive-brightness-off", "Adaptive brightness",
                "Turns off automatic screen brightness from the light sensor (plugged in and on battery). Only on devices with a light sensor.")
            .Power("Adaptive brightness", PowerGuids.SubVideo, AdaptiveBrightness, 0, 0, 1, 1)
            .Laptop();

        Group("Performance when plugged in");

        T("laptop.usb-suspend-off-ac", "USB selective suspend when plugged in",
                "Turns off USB selective suspend when plugged in (on the active power plan). Fixes USB devices (audio interfaces, mice, controllers, docks) that disconnect or lag after being idle. Battery behavior is unchanged.")
            .Power("USB selective suspend", PowerGuids.SubUsb, PowerGuids.UsbSelectiveSuspend, 0, null, 1, null)
            .Effect(Effectiveness.Situational, "Removes the wake-up delay of USB devices that Windows suspends when idle. Devices that never go idle (a mouse in use) see no change.")
            .AlsoIn(TweakCategory.Latency).Tags(Competitive);

        T("laptop.wifi-performance-battery", "Wi-Fi maximum performance on battery",
                "Turns off Wi-Fi power saving on battery. Lowers latency and packet loss on battery (games, calls); uses more battery.")
            .Power("Wireless adapter power saving", PowerGuids.SubWireless, PowerGuids.WirelessPowerSaving, null, 0, null, 2)
            .Effect(Effectiveness.Situational, "Lowers ping spikes on battery with Wi-Fi adapters whose power saving delays packets. Plugged in, Windows already uses maximum performance.")
            .Laptop().Medium().AlsoIn(TweakCategory.Latency);

        Group("Lid & buttons");

        T("laptop.lid-nothing-ac", "Closing the lid when plugged in does nothing",
                "Lets you use the laptop closed with an external monitor. On battery, closing the lid still sleeps.")
            .Power("Lid close action", PowerGuids.SubButtons, PowerGuids.LidAction, 0, null, 1, null)
            .Laptop();

        T("laptop.lid-hibernate-battery", "Closing the lid on battery hibernates",
                "Closing the lid on battery hibernates instead of sleeping, so the battery does not drain in a bag. Waking up takes longer.")
            .Power("Lid close action", PowerGuids.SubButtons, PowerGuids.LidAction, null, 2, null, 1)
            .Laptop();

        T("laptop.power-button-shutdown", "Power button shuts down",
                "Pressing the power button shuts down (plugged in and on battery) instead of sleeping.")
            .Power("Power button action", PowerGuids.SubButtons, PowerGuids.PowerButtonAction, 3, 3, 1, 1)
            .Laptop();

        Group("Tray & sleep");

        T("laptop.battery-percentage", "Battery percentage in the system tray",
                "Shows the battery percentage next to the battery icon (Windows 11 24H2 and newer).")
            .Cu(Paths.Advanced, "IsBatteryPercentageEnabled", 1)
            .Win11(26100).Laptop().Explorer().Tags(Battery, LaptopBalanced);

        T("laptop.s3-sleep", "Use classic S3 sleep instead of Modern Standby",
                "Tells Windows to use S3 sleep when the firmware supports it. S3 does not wake up in the bag. If the firmware has no S3, sleep disappears from the power menu until you revert.")
            .Lm(@"SYSTEM\CurrentControlSet\Control\Power", "PlatformAoAcOverride", 0)
            .Laptop().ModernStandbyOnly().High().Reboot()
            .Warning("Most laptops sold since 2020 have no S3 in the firmware: sleep then disappears from the power menu and the lid only turns the screen off until you revert.");
    }
}
