using MixonTweaks.Core.Engine;

namespace MixonTweaks.Tweaks;

/// <summary>Windows optional features and capabilities (DISM). Output is shown live while DISM runs.</summary>
public sealed class FeatureTweaks : CatalogSection
{
    protected override TweakCategory Category => TweakCategory.Features;

    protected override void Define()
    {
        Group("Developer & virtualization");

        T("feat.wsl", "Windows Subsystem for Linux",
                "Enables WSL and the Virtual Machine Platform needed by WSL 2. Install a distribution afterwards with \"wsl --install\" or from the Store.")
            .Feature("Microsoft-Windows-Subsystem-Linux", true)
            .Feature("VirtualMachinePlatform", true)
            .Reboot();

        T("feat.hyperv", "Hyper-V",
                "Enables the Hyper-V hypervisor, management tools and Hyper-V Manager. Requires CPU virtualization enabled in the firmware. Some other hypervisors and anti-cheat software do not run alongside Hyper-V.")
            .Feature("Microsoft-Hyper-V-All", true)
            .NotHome().Medium().Reboot();

        T("feat.vm-platform", "Virtual Machine Platform",
                "Enables the Virtual Machine Platform used by WSL 2 and Android emulators.")
            .Feature("VirtualMachinePlatform", true)
            .Reboot();

        T("feat.hypervisor-platform", "Windows Hypervisor Platform",
                "Enables the API that lets third-party virtualization software (VirtualBox, QEMU, Android Emulator) run on top of Hyper-V.")
            .Feature("HypervisorPlatform", true)
            .Reboot();

        T("feat.sandbox", "Windows Sandbox",
                "Enables Windows Sandbox, a disposable desktop for running untrusted programs safely.")
            .Feature("Containers-DisposableClientVM", true)
            .NotHome().Reboot();

        T("feat.containers", "Containers",
                "Enables Windows containers support (needed by Docker Windows containers).")
            .Feature("Containers", true)
            .NotHome().Reboot();

        T("feat.openssh-server", "OpenSSH Server",
                "Installs the Microsoft OpenSSH Server capability so you can connect to this PC with ssh. The sshd service is installed with manual startup; start it in Services when needed.")
            .Capability("OpenSSH.Server~~~~0.0.1.0", true)
            .Medium();

        T("feat.nfs", "NFS client",
                "Enables the Services for NFS client to mount NFS shares from Linux/NAS servers.")
            .Feature("ServicesForNFS-ClientOnly", true)
            .Feature("ClientForNFS-Infrastructure", true)
            .Feature("NFS-Administration", true)
            .NotHome();

        T("feat.telnet", "Telnet client", "Enables the telnet.exe client.")
            .Feature("TelnetClient", true);

        T("feat.tftp", "TFTP client", "Enables the tftp.exe client.")
            .Feature("TFTP", true);

        T("feat.iis", "Internet Information Services",
                "Enables the IIS web server with its default components.")
            .Feature("IIS-WebServerRole", true)
            .Feature("IIS-WebServer", true)
            .Medium();

        Group("Compatibility");

        T("feat.netfx3", ".NET Framework 3.5 (includes 2.0 and 3.0)",
                "Enables .NET Framework 3.5 for older programs and games. DISM downloads the files from Windows Update.")
            .Feature("NetFx3", true);

        T("feat.legacy-media", "Legacy media components",
                "Enables Windows Media Player (legacy), media playback and DirectPlay for older games.")
            .Feature("WindowsMediaPlayer", true)
            .Feature("MediaPlayback", true)
            .Feature("DirectPlay", true)
            .Feature("LegacyComponents", true);

        Group("Remove unused components");

        T("feat.smb1-off", "SMB 1.0/CIFS",
                "Disables the obsolete SMB 1 file sharing protocol (exploited by WannaCry). Only very old NAS devices still need it.")
            .Feature("SMB1Protocol", false)
            .Medium().Reboot().AlsoIn(TweakCategory.Privacy);

        T("feat.powershell2-off", "Windows PowerShell 2.0 engine",
                "Disables the legacy PowerShell 2.0 engine, which bypasses modern PowerShell logging. Removed from Windows 11 24H2 and newer.")
            .Feature("MicrosoftWindowsPowerShellV2Root", false)
            .AlsoIn(TweakCategory.Privacy);

        T("feat.recall-remove", "Recall component",
                "Disables the Recall optional component on Copilot+ PCs.")
            .Feature("Recall", false)
            .Win11(26100).Reboot().AlsoIn(TweakCategory.Privacy);

        T("feat.xps-off", "XPS services",
                "Disables the XPS document writer and services.")
            .Feature("Printing-XPSServices-Features", false);

        T("feat.work-folders-off", "Work Folders client",
                "Disables the Work Folders client used with company file servers.")
            .Feature("WorkFolders-Client", false);

        T("feat.wmp-legacy-remove", "Windows Media Player Legacy (capability)",
                "Removes the Windows Media Player Legacy capability. The modern Media Player app is separate.")
            .Capability("Media.WindowsMediaPlayer~~~~0.0.12.0", false);

        T("feat.math-recognizer-remove", "Math Recognizer",
                "Removes the Math Input Panel handwriting recognizer.")
            .Capability("MathRecognizer~~~~0.0.1.0", false);

        T("feat.xps-viewer-remove", "XPS Viewer",
                "Removes the XPS Viewer app.")
            .Capability("XPS.Viewer~~~~0.0.1.0", false);
    }
}
