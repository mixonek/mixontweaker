using System.Diagnostics;
using System.Globalization;
using System.Management;
using System.Security.Principal;
using MixonTweaks.Core.Logging;

namespace MixonTweaks.Core.Platform.Windows;

/// <summary>Reads the Windows version, edition and whether a battery is present.</summary>
public static class SystemProbe
{
    private const string CurrentVersionKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";

    public static SystemProfile Detect(IRegistry registry, ILogger log)
    {
        var buildText = registry.GetValue(RegHive.LocalMachine, CurrentVersionKey, "CurrentBuildNumber")?.Text ?? "0";
        var build = int.TryParse(buildText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var b) ? b : Environment.OSVersion.Version.Build;
        var ubr = (int)(registry.GetValue(RegHive.LocalMachine, CurrentVersionKey, "UBR")?.Number ?? 0);
        var display = registry.GetValue(RegHive.LocalMachine, CurrentVersionKey, "DisplayVersion")?.Text
            ?? registry.GetValue(RegHive.LocalMachine, CurrentVersionKey, "ReleaseId")?.Text
            ?? string.Empty;
        var edition = registry.GetValue(RegHive.LocalMachine, CurrentVersionKey, "EditionID")?.Text ?? "Unknown";
        return new SystemProfile(build, ubr, display, edition, HasBattery(log));
    }

    public static bool HasBattery(ILogger log)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher("root\\CIMV2", "SELECT DeviceID FROM Win32_Battery");
            using var results = searcher.Get();
            return results.Count > 0;
        }
        catch (ManagementException ex)
        {
            log.Warn($"Battery detection through WMI failed: {ex.Message}");
            return false;
        }
    }
}

/// <summary>Administrator checks and elevated relaunch.</summary>
public static class Elevation
{
    public static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    /// <summary>Starts the current executable again with the "runas" verb. Returns false when the user declined UAC.</summary>
    public static bool TryRelaunchElevated(IEnumerable<string> arguments)
    {
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("The program path is unknown.");
        var start = new ProcessStartInfo(exe)
        {
            UseShellExecute = true,
            Verb = "runas",
            WorkingDirectory = Path.GetDirectoryName(exe) ?? Environment.CurrentDirectory,
        };
        foreach (var arg in arguments)
        {
            start.ArgumentList.Add(arg);
        }

        try
        {
            Process.Start(start);
            return true;
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            // ERROR_CANCELLED: the user chose "No" in the UAC prompt.
            return false;
        }
    }
}
