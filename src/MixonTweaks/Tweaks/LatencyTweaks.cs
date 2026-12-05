using MixonTweaks.Core.Engine;
using MixonTweaks.Core.Platform;
using static MixonTweaks.Tweaks.PresetTags;

namespace MixonTweaks.Tweaks;

/// <summary>
/// Latency &amp; Timing: settings that affect input lag, frame pacing and timer behavior. Every entry says
/// honestly whether it helps; settings from gaming guides that do nothing are listed as placebo so they can
/// be seen and reverted, and they are never part of a preset. Game Mode, Game DVR, power plans, USB and PCIe
/// power saving, mouse acceleration and network settings are listed here too (from their own pages).
/// </summary>
public sealed class LatencyTweaks : CatalogSection
{
    private const string Kernel = @"SYSTEM\CurrentControlSet\Control\Session Manager\kernel";
    private const string GamesTask = Paths.Multimedia + @"\Tasks\Games";
    private const string Hvci = @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity";

    protected override TweakCategory Category => TweakCategory.Latency;

    protected override void Define()
    {
        Group("Display & presentation");

        T("lat.windowed-optimizations", "Optimizations for windowed games",
                "Turns on Settings > System > Display > Graphics > \"Optimizations for windowed games\". DirectX 10 and 11 games in borderless or windowed mode use the flip presentation model.")
            .Action(SpecialActions.DirectXGlobal("SwapEffectUpgradeEnable", "1", "Windowed game optimizations"))
            .Effect(Effectiveness.Effective, "Borderless and windowed games get input latency close to exclusive full screen, and G-SYNC/FreeSync and Auto HDR work in windows. Games that misbehave can be excluded per app in the same Settings page.")
            .Win11(22621).Tags(Competitive, LaptopBalanced);

        T("lat.vrr-optimize", "Variable refresh rate for older games",
                "Turns on Settings > System > Display > Graphics > \"Variable refresh rate\": DirectX 11 games that do not support VRR themselves can still use G-SYNC/FreeSync.")
            .Action(SpecialActions.DirectXGlobal("VRROptimizeEnable", "1", "Variable refresh rate"))
            .Effect(Effectiveness.Situational, "Only does something with a G-SYNC or FreeSync display and a game without its own VRR support; then frame pacing is smoother below the refresh rate. No effect otherwise.")
            .MinBuild(19041);

        T("lat.fso-off", "Fullscreen optimizations (turn off for all games)",
                "Sets the GameConfigStore values many guides use to turn fullscreen optimizations off for every game, so games that request exclusive full screen get the old exclusive mode.")
            .Cu(Paths.GameConfigStore, "GameDVR_FSEBehaviorMode", 2, 2)
            .Cu(Paths.GameConfigStore, "GameDVR_HonorUserFSEBehaviorMode", 1, 0)
            .Cu(Paths.GameConfigStore, "GameDVR_FSEBehavior", 2)
            .Cu(Paths.GameConfigStore, "GameDVR_DXGIHonorFSEWindowsCompatible", 1, 0)
            .Effect(Effectiveness.Placebo, "Since Windows 10 2004, fullscreen-optimized games already present like exclusive full screen, so latency and FPS do not improve. Turning it off makes Alt+Tab slower and stops overlays and Auto HDR in some games. If one old game needs it, use that game's exe Properties > Compatibility instead.")
            .Medium();

        Group("CPU scheduling & timers");

        T("lat.mmcss-responsiveness", "Multimedia scheduler responsiveness 10%",
                "Sets SystemResponsiveness to 10 (Windows default 20): the Multimedia Class Scheduler reserves 10% instead of 20% of CPU time for background work while audio or other multimedia threads run. Values below 10 are treated as 10 by Windows.")
            .Lm(Paths.Multimedia, "SystemResponsiveness", 10, 20)
            .Effect(Effectiveness.Situational, "Gives audio threads and the few games that register with the scheduler a little more CPU time under full load. Helps crackling audio in CPU-bound games; no FPS change otherwise.")
            .Reboot();

        T("lat.mmcss-games", "Multimedia scheduler \"Games\" task priority",
                "Raises Priority, Scheduling Category and SFIO Priority of the Multimedia Class Scheduler \"Games\" task, as many gaming guides suggest.")
            .Lm(GamesTask, "Priority", 6, 2)
            .LmSz(GamesTask, "Scheduling Category", "High", "Medium")
            .LmSz(GamesTask, "SFIO Priority", "High", "Normal")
            .Effect(Effectiveness.Placebo, "Only threads that register with the scheduler under the \"Games\" task use these values, and almost no current game does. No measurable change.")
            .Reboot();

        T("lat.global-timer-resolution", "System-wide timer resolution requests",
                "Sets GlobalTimerResolutionRequests=1, so a timer resolution requested by one program (timeBeginPeriod) applies to the whole system again, as before Windows 10 2004.")
            .Lm(Kernel, "GlobalTimerResolutionRequests", 1)
            .Effect(Effectiveness.Situational, "Helps the few older games and frame limiters that rely on another program raising the timer resolution: frame pacing becomes steadier. Modern games set the resolution they need themselves.")
            .OnLaptops(RiskLevel.High, "While any program asks for a fine timer, the whole system wakes up to 2000 times per second, which costs battery life even at idle.")
            .Win11().Medium().Reboot();

        Group("Security vs. speed");

        T("lat.hvci-off", "Memory integrity (core isolation)",
                "Turns off Memory integrity (hypervisor-protected code integrity) in Windows Security > Device security > Core isolation.")
            .Lm(Hvci, "Enabled", 0, 1)
            .Effect(Effectiveness.Situational, "Can raise FPS by up to about 5% in CPU-bound games on older CPUs (Intel before 11th gen, AMD before Zen 2), where the hypervisor check is expensive. On newer CPUs the difference is within measurement noise.")
            .Win11().High().Reboot()
            .Warning("Lowers protection against kernel malware and vulnerable drivers. Some anti-cheats (for example Valorant/Vanguard and FACEIT) require memory integrity on Windows 11 and refuse to start without it. If your PC or organization locked memory integrity, this setting is ignored.");
    }
}
