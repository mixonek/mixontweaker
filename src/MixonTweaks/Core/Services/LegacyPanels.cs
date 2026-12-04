namespace MixonTweaks.Core.Services;

/// <summary>A classic Windows tool or Control Panel applet.</summary>
public sealed record LegacyPanel(string Name, string Description, string Group, string FileName, string Arguments = "", bool NotOnHome = false, string Glyph = "")
{
    public static IReadOnlyList<LegacyPanel> All { get; } = new[]
    {
        new LegacyPanel("Control Panel", "The classic Control Panel.", "Control Panel", "control.exe", Glyph: ""),
        new LegacyPanel("Programs and Features", "Uninstall or change desktop programs.", "Control Panel", "control.exe", "appwiz.cpl", Glyph: ""),
        new LegacyPanel("Network Connections", "Adapters, their properties and IPv4/IPv6 settings.", "Control Panel", "control.exe", "ncpa.cpl", Glyph: ""),
        new LegacyPanel("Sound", "Playback and recording devices, sound scheme.", "Control Panel", "control.exe", "mmsys.cpl", Glyph: ""),
        new LegacyPanel("Power Options", "Power plans and advanced power settings.", "Control Panel", "control.exe", "powercfg.cpl", Glyph: ""),
        new LegacyPanel("Mouse", "Pointer speed, buttons and pointer scheme.", "Control Panel", "control.exe", "main.cpl", Glyph: ""),
        new LegacyPanel("Keyboard", "Repeat delay and rate.", "Control Panel", "control.exe", "keyboard", Glyph: ""),
        new LegacyPanel("Region", "Formats, location and system locale.", "Control Panel", "control.exe", "intl.cpl", Glyph: ""),
        new LegacyPanel("Date and Time", "Time zone and Internet time server.", "Control Panel", "control.exe", "timedate.cpl", Glyph: ""),
        new LegacyPanel("Fonts", "Installed fonts.", "Control Panel", "control.exe", "fonts", Glyph: ""),
        new LegacyPanel("Internet Options", "Proxy, certificates and security zones used by many programs.", "Control Panel", "control.exe", "inetcpl.cpl", Glyph: ""),
        new LegacyPanel("Devices and Printers", "Classic devices and printers view.", "Control Panel", "control.exe", "printers", Glyph: ""),
        new LegacyPanel("Credential Manager", "Saved Windows and web credentials.", "Control Panel", "control.exe", "/name Microsoft.CredentialManager", Glyph: ""),
        new LegacyPanel("User Accounts (netplwiz)", "Users, groups and automatic sign-in.", "Control Panel", "netplwiz.exe", Glyph: ""),
        new LegacyPanel("File Explorer Options", "Folder view and search options.", "Control Panel", "control.exe", "folders", Glyph: ""),
        new LegacyPanel("Indexing Options", "Search index locations and rebuild.", "Control Panel", "control.exe", "/name Microsoft.IndexingOptions", Glyph: ""),
        new LegacyPanel("Game Controllers", "Test and calibrate game controllers.", "Control Panel", "control.exe", "joy.cpl", Glyph: ""),
        new LegacyPanel("Recovery", "Restore points and advanced recovery tools.", "Control Panel", "control.exe", "/name Microsoft.Recovery", Glyph: ""),
        new LegacyPanel("Windows Tools", "Folder with all administrative tools.", "Control Panel", "control.exe", "admintools", Glyph: ""),

        new LegacyPanel("System Properties", "Computer name, domain and workgroup.", "System", "SystemPropertiesComputerName.exe", Glyph: ""),
        new LegacyPanel("Advanced System Settings", "Performance, user profiles, startup and recovery.", "System", "SystemPropertiesAdvanced.exe", Glyph: ""),
        new LegacyPanel("Performance Options", "Visual effects and virtual memory (page file).", "System", "SystemPropertiesPerformance.exe", Glyph: ""),
        new LegacyPanel("System Protection", "Restore points and System Protection per drive.", "System", "SystemPropertiesProtection.exe", Glyph: ""),
        new LegacyPanel("Remote Desktop settings", "Allow or block remote connections.", "System", "SystemPropertiesRemote.exe", Glyph: ""),
        new LegacyPanel("Environment Variables", "User and system environment variables.", "System", "rundll32.exe", "sysdm.cpl,EditEnvironmentVariables", Glyph: ""),
        new LegacyPanel("System Configuration", "Boot options and selective startup (msconfig).", "System", "msconfig.exe", Glyph: ""),
        new LegacyPanel("System Restore", "Restore the PC to an earlier restore point.", "System", "rstrui.exe", Glyph: ""),
        new LegacyPanel("Windows Features", "Turn optional Windows features on or off.", "System", "optionalfeatures.exe", Glyph: ""),
        new LegacyPanel("Disk Cleanup", "Classic disk cleanup tool.", "System", "cleanmgr.exe", Glyph: ""),
        new LegacyPanel("Registry Editor", "Edit the registry directly. Be careful.", "System", "regedit.exe", Glyph: ""),

        new LegacyPanel("Device Manager", "Hardware and drivers.", "Management", "mmc.exe", "devmgmt.msc", Glyph: ""),
        new LegacyPanel("Disk Management", "Partitions, volumes and drive letters.", "Management", "mmc.exe", "diskmgmt.msc", Glyph: ""),
        new LegacyPanel("Computer Management", "Combined management console.", "Management", "mmc.exe", "compmgmt.msc", Glyph: ""),
        new LegacyPanel("Services", "All Windows services.", "Management", "mmc.exe", "services.msc", Glyph: ""),
        new LegacyPanel("Event Viewer", "System and application logs.", "Management", "mmc.exe", "eventvwr.msc", Glyph: ""),
        new LegacyPanel("Task Scheduler", "Scheduled tasks.", "Management", "mmc.exe", "taskschd.msc", Glyph: ""),
        new LegacyPanel("Group Policy Editor", "Local group policy (Pro, Enterprise and Education).", "Management", "mmc.exe", "gpedit.msc", true, ""),
        new LegacyPanel("Local Security Policy", "Security settings (Pro, Enterprise and Education).", "Management", "mmc.exe", "secpol.msc", true, ""),
        new LegacyPanel("Local Users and Groups", "Accounts and groups (Pro, Enterprise and Education).", "Management", "mmc.exe", "lusrmgr.msc", true, ""),
        new LegacyPanel("Windows Defender Firewall with Advanced Security", "Inbound and outbound firewall rules.", "Management", "mmc.exe", "wf.msc", Glyph: ""),
        new LegacyPanel("Certificates (current user)", "Personal certificate store.", "Management", "mmc.exe", "certmgr.msc", Glyph: ""),
        new LegacyPanel("Shared Folders", "Shares, sessions and open files.", "Management", "mmc.exe", "fsmgmt.msc", Glyph: ""),
        new LegacyPanel("Performance Monitor", "Performance counters and data collector sets.", "Management", "mmc.exe", "perfmon.msc", Glyph: ""),

        new LegacyPanel("Resource Monitor", "Live CPU, memory, disk and network usage per process.", "Diagnostics", "resmon.exe", Glyph: ""),
        new LegacyPanel("Reliability Monitor", "History of crashes, updates and installs.", "Diagnostics", "perfmon.exe", "/rel", Glyph: ""),
        new LegacyPanel("System Information", "Detailed hardware and software summary (msinfo32).", "Diagnostics", "msinfo32.exe", Glyph: ""),
        new LegacyPanel("DirectX Diagnostic Tool", "Graphics, sound and DirectX information.", "Diagnostics", "dxdiag.exe", Glyph: ""),
        new LegacyPanel("Windows Memory Diagnostic", "Schedules a RAM test at the next restart.", "Diagnostics", "MdSched.exe", Glyph: ""),
        new LegacyPanel("Display Color Calibration", "Calibrate gamma, brightness and color.", "Diagnostics", "dccw.exe", Glyph: ""),
        new LegacyPanel("ClearType Text Tuner", "Adjust text rendering.", "Diagnostics", "cttune.exe", Glyph: ""),
        new LegacyPanel("Color Management", "Color profiles of displays and printers.", "Diagnostics", "colorcpl.exe", Glyph: ""),
        new LegacyPanel("Character Map", "Copy special characters.", "Diagnostics", "charmap.exe", Glyph: ""),
    };

    /// <summary>Full path of the program (System32), or the bare name when it is not found there.</summary>
    public string ResolvePath()
    {
        var system = Path.Combine(Environment.SystemDirectory, FileName);
        if (File.Exists(system))
        {
            return system;
        }

        var windows = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), FileName);
        return File.Exists(windows) ? windows : FileName;
    }
}
