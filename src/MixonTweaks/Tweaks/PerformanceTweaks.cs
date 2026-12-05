using MixonTweaks.Core.Engine;
using MixonTweaks.Core.Engine.Actions;
using MixonTweaks.Core.Platform;
using static MixonTweaks.Tweaks.PresetTags;

namespace MixonTweaks.Tweaks;

/// <summary>Power plans, visual effects, gaming and file system settings.</summary>
public sealed class PerformanceTweaks : CatalogSection
{
    private const string Mouse = @"Control Panel\Mouse";
    private const string VisualEffects = @"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects";
    private const string Dwm = @"Software\Microsoft\Windows\DWM";
    private const string WindowMetrics = @"Control Panel\Desktop\WindowMetrics";
    private const string GameBar = @"Software\Microsoft\GameBar";

    public static readonly Guid SubPciExpress = new("501a4d13-42af-4429-9fd1-a8218c268e20");
    public static readonly Guid PciExpressLinkState = new("ee12f906-d277-404b-b6da-e5fa1a576df5");

    protected override TweakCategory Category => TweakCategory.Performance;

    protected override void Define()
    {
        Group("Power plans");

        T("perf.plan-high", "High Performance power plan",
                "Creates a copy of the Windows High Performance plan named \"MixonTweaks High Performance\" and activates it. The CPU stays at higher clock speeds; idle power use goes up.")
            .Plan("MixonTweaks High Performance", PowerGuids.HighPerformance, PowerGuids.MixonHigh)
            .Effect(Effectiveness.Situational, "Keeps the CPU at higher clocks, which can smooth frame times in CPU-bound games on desktops. Modern CPUs (Ryzen 3000+, Intel 12th gen+) boost just as fast on Balanced, so the gain is often within measurement noise. Not offered on laptops: there the CPU takes power and heat headroom from the GPU, and games can lose FPS.")
            .Exclusive("power-plan").Desktop().NotOnModernStandby().Medium().AlsoIn(TweakCategory.Latency).Tags(Competitive);

        T("perf.plan-ultimate", "Ultimate Performance power plan",
                "Creates a copy of the hidden Ultimate Performance plan named \"MixonTweaks Ultimate Performance\" and activates it. Removes almost all power saving; meant for desktops. Revert activates the previous plan and deletes the copy.")
            .Plan("MixonTweaks Ultimate Performance", PowerGuids.UltimatePerformance, PowerGuids.MixonUltimate)
            .Effect(Effectiveness.Situational, "Also keeps idle states and device power saving off. Gains over High Performance are usually 0-2% and only in CPU-bound games; idle power and heat go up.")
            .Exclusive("power-plan").Desktop().NotOnModernStandby().Medium().AlsoIn(TweakCategory.Latency);

        T("perf.power-throttling-off", "Power throttling",
                "Turns off power throttling, so Windows does not lower the CPU efficiency class of background apps. Background work finishes faster at the cost of power use.")
            .Lm(@"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", 1)
            .Effect(Effectiveness.Placebo, "Power throttling only slows background processes; the game in the foreground is never throttled, so games gain nothing.")
            .OnLaptops(RiskLevel.High, "On laptops background apps then run on the fast cores at full speed, which drains the battery and adds heat that the GPU needs.")
            .Medium().Reboot();

        T("perf.pcie-aspm-off", "PCI Express link power management (plugged in)",
                "Sets PCI Express Link State Power Management to Off when plugged in on the active plan. Can remove small latency spikes on some GPUs and NVMe drives; uses slightly more power.")
            .Power("PCI Express link state", SubPciExpress, PciExpressLinkState, 0, null, 1, null)
            .Effect(Effectiveness.Situational, "Removes the wake-up delay of the PCIe link on some GPUs and NVMe drives, which can show up as rare latency spikes. No FPS change on most PCs. Only the plugged-in setting changes; on battery Windows keeps saving power.")
            .OnLaptops(RiskLevel.Medium, "Uses a few watts more while plugged in.")
            .AlsoIn(TweakCategory.Latency).Tags(Competitive);

        Group("Startup & shutdown");

        T("perf.fast-startup-off", "Fast Startup",
                "Turns off Fast Startup (hybrid shutdown). Shutdown becomes a full shutdown, which fixes dual-boot disk access, wake-on-LAN and \"uptime\" issues; cold boot becomes a few seconds slower.")
            .Lm(Paths.SessionPower, "HiberbootEnabled", 0, 1)
            .Reboot();

        T("perf.hibernation-off", "Hibernation",
                "Turns off hibernation and deletes hiberfil.sys (frees disk space equal to ~40% of RAM). Also removes Fast Startup.")
            .Action(SpecialActions.Hibernation())
            .Cu(@"Software\Microsoft\Windows\CurrentVersion\Explorer\FlyoutMenuSettings", "ShowHibernateOption", 0)
            .Medium().Desktop().Warning("Hybrid sleep and Fast Startup stop working too.");

        T("perf.startup-delay-off", "Startup app delay",
                "Removes the built-in ~10 second delay before startup apps start after sign-in.")
            .Cu(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize", "Startupdelayinmsec", 0)
            .Cu(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize", "WaitForIdleState", 0)
            .Tags(Standard);

        Group("Visual effects");

        T("perf.visual-effects-performance", "Visual effects – best performance",
                "Sets visual effects to a custom \"best performance\" set: no window animations, no fade or slide effects, no shadows, no Aero Peek, no taskbar animations. Font smoothing and thumbnails stay on.")
            .Cu(VisualEffects, "VisualFXSetting", 3, 0)
            .Reg(RegHive.CurrentUser, Paths.Desktop, "UserPreferencesMask", RegValue.Binary("9012038010000000"), RegValue.Binary("9e1e078012000000"))
            .CuSz(Paths.Desktop, "DragFullWindows", "0", "1")
            .CuSz(WindowMetrics, "MinAnimate", "0", "1")
            .Cu(Paths.Advanced, "ListviewAlphaSelect", 0, 1)
            .Cu(Paths.Advanced, "ListviewShadow", 0, 1)
            .Cu(Paths.Advanced, "TaskbarAnimations", 0, 1)
            .Cu(Dwm, "EnableAeroPeek", 0, 1)
            .Effect(Effectiveness.Situational, "Makes the desktop feel snappier and frees a little GPU time on weak or integrated GPUs. No FPS change in full-screen games.")
            .Exclusive("visual-effects").SignOut();

        T("perf.vfx-animations-off", "Animations",
                "Turns off window and control animations (same as Settings > Accessibility > Visual effects > Animation effects off).")
            .Reg(RegHive.CurrentUser, Paths.Desktop, "UserPreferencesMask", RegValue.Binary("9012078010000000"), RegValue.Binary("9e1e078012000000"))
            .CuSz(WindowMetrics, "MinAnimate", "0", "1")
            .Cu(Paths.Advanced, "TaskbarAnimations", 0, 1)
            .Exclusive("visual-effects").SignOut();

        T("perf.vfx-aero-peek-off", "Aero Peek",
                "Turns off \"Peek at desktop\" when you hover the far right end of the taskbar.")
            .Cu(Dwm, "EnableAeroPeek", 0, 1)
            .Explorer();

        T("perf.vfx-window-drag-outline", "Show only an outline while dragging windows",
                "Windows show only an outline while dragging, which helps on slow GPUs and remote sessions.")
            .CuSz(Paths.Desktop, "DragFullWindows", "0", "1")
            .SignOut();

        T("perf.menu-delay", "Faster menu display",
                "Lowers the hover delay before submenus open from 400 ms to 200 ms.")
            .CuSz(Paths.Desktop, "MenuShowDelay", "200", "400")
            .SignOut().Tags(Standard);

        Group("Gaming");

        T("perf.game-mode-on", "Game Mode",
                "Makes sure Game Mode is on, so Windows Update does not install drivers or show restart prompts during games and gives the game priority.")
            .Cu(GameBar, "AutoGameModeEnabled", 1, 1)
            .Cu(GameBar, "AllowAutoGameMode", 1, 1)
            .Effect(Effectiveness.Effective, "On by default. Stops Windows Update from installing drivers or showing restart prompts during games and gives the game priority over background work. Turning it off (as some guides suggest) only removes that protection.")
            .AlsoIn(TweakCategory.Latency).Tags(Standard, Competitive, LaptopBalanced);

        T("perf.game-dvr-off", "Game DVR background recording",
                "Turns off background game recording and captures (Game DVR). Game Bar itself keeps working for its other widgets.")
            .Cu(Paths.GameConfigStore, "GameDVR_Enabled", 0, 1)
            .Cu(@"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0, 1)
            .Lm(@"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR", 0)
            .Effect(Effectiveness.Effective, "When background recording is on it keeps the GPU video encoder and the disk busy and costs a few percent FPS; this turns it off for good and stops capture hooks from loading into games. Win+G and the performance overlay keep working.")
            .AlsoIn(TweakCategory.Latency).Recommended().Tags(Standard, Competitive, LaptopBalanced, Battery);

        T("perf.gamebar-protocol-fix", "Game Bar integration (no pop-ups after removing it)",
                "Stops controller Guide button and games from opening Game Bar, and points the ms-gamebar links to a harmless system program so no \"get an app to open this link\" pop-up appears after Game Bar is removed.")
            .Cu(GameBar, "UseNexusForGameBarEnabled", 0)
            .CuSz(@"Software\Classes\ms-gamebar", "", "URL:ms-gamebar")
            .CuSz(@"Software\Classes\ms-gamebar", "URL Protocol", "")
            .CuSz(@"Software\Classes\ms-gamebar", "NoOpenWith", "")
            .Reg(RegHive.CurrentUser, @"Software\Classes\ms-gamebar\shell\open\command", "", RegValue.ExpandSz(@"%SystemRoot%\System32\systray.exe"))
            .CuSz(@"Software\Classes\ms-gamebarservices", "", "URL:ms-gamebarservices")
            .CuSz(@"Software\Classes\ms-gamebarservices", "URL Protocol", "")
            .CuSz(@"Software\Classes\ms-gamebarservices", "NoOpenWith", "")
            .Reg(RegHive.CurrentUser, @"Software\Classes\ms-gamebarservices\shell\open\command", "", RegValue.ExpandSz(@"%SystemRoot%\System32\systray.exe"))
            .Medium().Tags(AppGaming);

        T("perf.hags-on", "Hardware-accelerated GPU scheduling",
                "Turns on hardware-accelerated GPU scheduling. Only takes effect with a supported GPU and driver (NVIDIA 10-series / AMD RX 5000 / Intel Arc or newer with a WDDM 2.7+ driver). Can lower latency; on some systems it causes stutter, so test your games.")
            .Lm(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2, 1)
            .Effect(Effectiveness.Situational, "Lets the GPU manage its own memory queue. Required for DLSS Frame Generation; can lower latency slightly. On some driver and game combinations it causes stutter, so compare with it on and off. Windows 11 turns it on by default for supported GPUs.")
            .AlsoIn(TweakCategory.Latency).Medium().Reboot();

        T("perf.mouse-acceleration-off", "Enhance pointer precision (mouse acceleration)",
                "Turns off mouse acceleration, so the pointer moves the same distance for the same physical mouse movement. Preferred for games.")
            .CuSz(Mouse, "MouseSpeed", "0", "1")
            .CuSz(Mouse, "MouseThreshold1", "0", "6")
            .CuSz(Mouse, "MouseThreshold2", "0", "10")
            .Effect(Effectiveness.Effective, "No FPS change, but aim becomes consistent: the same hand movement always turns the same distance. Games with raw input ignore this setting anyway.")
            .OnLaptops(RiskLevel.Low, "Precision touchpads are not affected (they have their own settings). On older non-Precision touchpads the touchpad uses this setting too and may feel slower.")
            .AlsoIn(TweakCategory.Latency).SignOut().Tags(Competitive);

        T("perf.foreground-priority", "Foreground app priority (Win32PrioritySeparation 0x26)",
                "Sets Win32PrioritySeparation to 0x26: short, variable time slices with a 3:1 boost for the active window. Often recommended in gaming guides.")
            .Lm(@"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 0x26, 2)
            .Effect(Effectiveness.Placebo, "On Windows 10 and 11 client editions the default value 2 already means short, variable slices with a 3:1 foreground boost, so 0x26 changes nothing. Kept only so a value set by another tool can be seen and reverted.")
            .AlsoIn(TweakCategory.Latency);

        Group("Background activity");

        T("perf.background-apps-off", "Background apps (Windows 10)",
                "Turns off the global \"Let apps run in the background\" switch for Store apps. On Windows 11 use the policy option below.")
            .Cu(@"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 1, 0)
            .Effect(Effectiveness.Situational, "Saves a little RAM and battery when many Store apps are installed. No FPS change.")
            .Win10Only().Tags(Battery);

        T("perf.background-apps-policy", "Background apps (policy)",
                "Policy that stops Store apps from running in the background. Mail, calendar and other Store apps only update while open, and their notifications may be delayed.")
            .Lm(@"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsRunInBackground", 2)
            .Medium().Tags(Battery);

        T("perf.storage-sense-off", "Storage Sense",
                "Turns off Storage Sense automatic cleanup (it deletes temporary files and old Downloads/Recycle Bin items on a schedule).")
            .Cu(@"Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy", "01", 0, 1);

        Group("System & file system");

        T("perf.svchost-split-off", "svchost.exe service splitting",
                "Groups services into fewer svchost.exe processes by raising the split threshold to the installed memory. Saves some RAM and processes; one failing service can take down others in the same group.")
            .Action(SpecialActions.SvcHostSplit())
            .Medium().Reboot();

        T("perf.reserved-storage-off", "Reserved storage",
                "Turns off reserved storage, freeing about 7 GB that Windows keeps for updates. Updates can fail on a nearly full disk.")
            .Action(SpecialActions.ReservedStorage())
            .Medium();

        T("perf.ntfs-last-access-off", "NTFS last access time updates",
                "Stops NTFS from writing the last access time on every file read (user-managed, disabled). Reduces small disk writes; backup tools that rely on access times are affected.")
            .Lm(Paths.FileSystem, "NtfsDisableLastAccessUpdate", 0x80000001L, 0x80000002L)
            .Reboot();

        T("perf.8dot3-off", "8.3 short file names",
                "Stops creating legacy 8.3 short names (PROGRA~1) for new files on all volumes. Existing names stay. Very old 16-bit programs need them.")
            .Lm(Paths.FileSystem, "NtfsDisable8dot3NameCreation", 1, 2)
            .Reboot();

        T("perf.long-paths", "Long file paths",
                "Allows apps that support it to use file paths longer than 260 characters.")
            .Lm(Paths.FileSystem, "LongPathsEnabled", 1, 0)
            .Tags(Standard);

        T("perf.registry-backup", "Automatic registry backup",
                "Turns the daily registry hive backup to C:\\Windows\\System32\\config\\RegBack back on (the RegIdleBackup task, off since Windows 10 1803).")
            .Lm(@"SYSTEM\CurrentControlSet\Control\Session Manager\Configuration Manager", "EnablePeriodicBackup", 1)
            .AlsoIn(TweakCategory.Features).Reboot();
    }
}
