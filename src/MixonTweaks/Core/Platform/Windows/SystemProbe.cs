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
        var chassis = ChassisTypes(log);
        return new SystemProfile(build, ubr, display, edition, HasBattery(log))
        {
            PortableChassis = chassis.Count == 0 ? null : chassis.Any(IsPortableChassis),
            IsTwoInOne = chassis.Any(c => c is 30 or 31 or 32),
            IsModernStandby = IsModernStandby(log),
            Gpus = Gpus(log),
        };
    }

    /// <summary>SMBIOS chassis types that are portable: portable, laptop, notebook, hand held, sub notebook, tablet, convertible, detachable.</summary>
    public static bool IsPortableChassis(int type) => type is 8 or 9 or 10 or 11 or 14 or 30 or 31 or 32;

    private static List<int> ChassisTypes(ILogger log)
    {
        var list = new List<int>();
        try
        {
            using var searcher = new ManagementObjectSearcher("root\\CIMV2", "SELECT ChassisTypes FROM Win32_SystemEnclosure");
            using var results = searcher.Get();
            foreach (var item in results)
            {
                using (item)
                {
                    if (item["ChassisTypes"] is ushort[] types)
                    {
                        list.AddRange(types.Select(t => (int)t));
                    }
                }
            }
        }
        catch (ManagementException ex)
        {
            log.Warn($"Chassis detection through WMI failed: {ex.Message}");
        }

        return list;
    }

    private static List<string> Gpus(ILogger log)
    {
        var list = new List<string>();
        try
        {
            using var searcher = new ManagementObjectSearcher("root\\CIMV2", "SELECT Name FROM Win32_VideoController");
            using var results = searcher.Get();
            foreach (var item in results)
            {
                using (item)
                {
                    var name = (item["Name"] as string)?.Trim();
                    if (!string.IsNullOrEmpty(name) && SystemProfile.GpuVendor(name) is not null)
                    {
                        list.Add(name);
                    }
                }
            }
        }
        catch (ManagementException ex)
        {
            log.Warn($"Graphics adapter detection through WMI failed: {ex.Message}");
        }

        return list;
    }

    /// <summary>
    /// Asks the power manager for the system power capabilities (CallNtPowerInformation, SystemPowerCapabilities).
    /// AoAc ("always on, always connected") is set on Modern Standby devices.
    /// </summary>
    public static bool IsModernStandby(ILogger log)
    {
        const int systemPowerCapabilities = 4;
        const int size = 76;
        const int aoAcOffset = 20;
        var buffer = new byte[size];
        try
        {
            var status = NativeMethods.CallNtPowerInformation(systemPowerCapabilities, IntPtr.Zero, 0, buffer, size);
            if (status != 0)
            {
                log.Warn($"Power capabilities could not be read (status 0x{status:X8}).");
                return false;
            }

            return buffer[aoAcOffset] != 0;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            log.Warn($"Power capabilities could not be read: {ex.Message}");
            return false;
        }
    }

    private static class NativeMethods
    {
        [System.Runtime.InteropServices.DllImport("powrprof.dll", SetLastError = false)]
        [System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
        public static extern uint CallNtPowerInformation(int informationLevel, IntPtr inputBuffer, int inputBufferLength, [System.Runtime.InteropServices.Out] byte[] outputBuffer, int outputBufferLength);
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
