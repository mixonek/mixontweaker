using System.Globalization;
using System.Management;
using MixonTweaks.Core.Logging;
using MixonTweaks.Core.Services;

namespace MixonTweaks.Core.Platform.Windows;

/// <summary>Reads system information from WMI and the registry. Everything here is read-only.</summary>
public sealed class WmiSystemInfo : ISystemInfoSource
{
    private const string WindowsAppId = "55c92734-d682-4d71-983e-d6ec3f16059f";

    private readonly IRegistry _registry;
    private readonly SystemProfile _profile;
    private readonly ILogger _log;

    public WmiSystemInfo(IRegistry registry, SystemProfile profile, ILogger log)
    {
        _registry = registry;
        _profile = profile;
        _log = log;
    }

    public Task<IReadOnlyList<InfoItem>> CollectAsync(CancellationToken token) => Task.Run<IReadOnlyList<InfoItem>>(() => Collect(token), token);

    private List<InfoItem> Collect(CancellationToken token)
    {
        var items = new List<InfoItem>();
        void Add(string section, string name, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                items.Add(new InfoItem(section, name, value.Trim()));
            }
        }

        // Windows
        Add("Windows", "Edition", First("SELECT Caption FROM Win32_OperatingSystem", "Caption"));
        Add("Windows", "Version", $"{_profile.DisplayVersion} (build {_profile.Build}.{_profile.Ubr})");
        Add("Windows", "Edition ID", _profile.EditionId);
        Add("Windows", "Architecture", First("SELECT OSArchitecture FROM Win32_OperatingSystem", "OSArchitecture"));
        Add("Windows", "Installed", Date(First("SELECT InstallDate FROM Win32_OperatingSystem", "InstallDate")));
        var boot = First("SELECT LastBootUpTime FROM Win32_OperatingSystem", "LastBootUpTime");
        Add("Windows", "Last boot", Date(boot));
        if (boot is not null)
        {
            try
            {
                var up = DateTime.Now - ManagementDateTimeConverter.ToDateTime(boot);
                Add("Windows", "Uptime", $"{(int)up.TotalDays} d {up.Hours} h {up.Minutes} min");
            }
            catch (ArgumentOutOfRangeException)
            {
                // Invalid WMI date; uptime is not shown.
            }
        }

        Add("Windows", "Computer name", Environment.MachineName);
        Add("Windows", "User", Environment.UserName);
        Add("Windows", "Activation", Activation());
        token.ThrowIfCancellationRequested();

        // Device
        Add("Device", "Manufacturer", First("SELECT Manufacturer FROM Win32_ComputerSystem", "Manufacturer"));
        Add("Device", "Model", First("SELECT Model FROM Win32_ComputerSystem", "Model"));
        foreach (var board in Query("SELECT Manufacturer, Product FROM Win32_BaseBoard"))
        {
            Add("Device", "Motherboard", $"{board["Manufacturer"]} {board["Product"]}");
        }

        foreach (var bios in Query("SELECT Manufacturer, SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS"))
        {
            Add("Device", "BIOS/UEFI", $"{bios["Manufacturer"]} {bios["SMBIOSBIOSVersion"]} ({Date(bios["ReleaseDate"]?.ToString())})");
        }

        Add("Device", "Firmware type", _registry.GetValue(RegHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control", "PEFirmwareType")?.Number switch
        {
            2 => "UEFI",
            1 => "Legacy BIOS",
            _ => null,
        });
        var secureBoot = _registry.GetValue(RegHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled");
        Add("Device", "Secure Boot", secureBoot is null ? "Not supported or legacy BIOS" : secureBoot.Number == 1 ? "On" : "Off");
        Add("Device", "TPM", Tpm());
        token.ThrowIfCancellationRequested();

        // Processor
        foreach (var cpu in Query("SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed FROM Win32_Processor"))
        {
            Add("Processor", "Name", cpu["Name"]?.ToString());
            Add("Processor", "Cores / threads", $"{cpu["NumberOfCores"]} / {cpu["NumberOfLogicalProcessors"]}");
            Add("Processor", "Base clock", $"{cpu["MaxClockSpeed"]} MHz");
        }

        Add("Processor", "Virtualization", First("SELECT VirtualizationFirmwareEnabled FROM Win32_Processor", "VirtualizationFirmwareEnabled") switch
        {
            "True" => "Enabled in firmware",
            "False" => First("SELECT HypervisorPresent FROM Win32_ComputerSystem", "HypervisorPresent") == "True" ? "In use by the Windows hypervisor" : "Disabled in firmware",
            _ => null,
        });

        // Memory
        long total = 0;
        var modules = 0;
        foreach (var module in Query("SELECT Capacity, Speed, ConfiguredClockSpeed, Manufacturer, PartNumber FROM Win32_PhysicalMemory"))
        {
            var capacity = Convert.ToInt64(module["Capacity"] ?? 0L, CultureInfo.InvariantCulture);
            total += capacity;
            modules++;
            var speed = module["ConfiguredClockSpeed"] ?? module["Speed"];
            Add("Memory", $"Module {modules}", $"{CleanupService.Format(capacity)} {speed} MT/s {module["Manufacturer"]} {module["PartNumber"]}".Trim());
        }

        if (total > 0)
        {
            items.Insert(items.FindIndex(i => i.Section == "Memory"), new InfoItem("Memory", "Installed", $"{CleanupService.Format(total)} in {modules} module(s)"));
        }

        token.ThrowIfCancellationRequested();

        // Graphics
        foreach (var gpu in Query("SELECT Name, DriverVersion, DriverDate, CurrentHorizontalResolution, CurrentVerticalResolution, CurrentRefreshRate FROM Win32_VideoController"))
        {
            var name = gpu["Name"]?.ToString() ?? "Display adapter";
            Add("Graphics", name, $"driver {gpu["DriverVersion"]} ({Date(gpu["DriverDate"]?.ToString())})");
            if (gpu["CurrentHorizontalResolution"] is not null)
            {
                Add("Graphics", $"{name} mode", $"{gpu["CurrentHorizontalResolution"]} x {gpu["CurrentVerticalResolution"]} @ {gpu["CurrentRefreshRate"]} Hz");
            }
        }

        // Storage
        foreach (var disk in Query("SELECT FriendlyName, MediaType, BusType, Size FROM MSFT_PhysicalDisk", @"root\Microsoft\Windows\Storage"))
        {
            var media = Convert.ToInt32(disk["MediaType"] ?? 0, CultureInfo.InvariantCulture) switch
            {
                3 => "HDD",
                4 => "SSD",
                5 => "SCM",
                _ => "disk",
            };
            var bus = Convert.ToInt32(disk["BusType"] ?? 0, CultureInfo.InvariantCulture) switch
            {
                17 => "NVMe",
                11 => "SATA",
                7 => "USB",
                8 => "RAID",
                10 => "SAS",
                _ => null,
            };
            var size = Convert.ToInt64(disk["Size"] ?? 0L, CultureInfo.InvariantCulture);
            Add("Storage", disk["FriendlyName"]?.ToString() ?? "Disk", $"{CleanupService.Format(size)} {bus} {media}".Replace("  ", " ", StringComparison.Ordinal));
        }

        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
        {
            Add("Storage", $"Volume {drive.Name.TrimEnd('\\')}", $"{CleanupService.Format(drive.AvailableFreeSpace)} free of {CleanupService.Format(drive.TotalSize)} ({drive.DriveFormat})");
        }

        token.ThrowIfCancellationRequested();

        // Battery
        foreach (var battery in Query("SELECT Name, EstimatedChargeRemaining FROM Win32_Battery"))
        {
            Add("Battery", "Charge", $"{battery["EstimatedChargeRemaining"]}%");
        }

        var design = First("SELECT DesignedCapacity FROM BatteryStaticData", "DesignedCapacity", @"root\WMI");
        var full = First("SELECT FullChargedCapacity FROM BatteryFullChargedCapacity", "FullChargedCapacity", @"root\WMI");
        if (long.TryParse(design, out var d) && long.TryParse(full, out var f) && d > 0)
        {
            Add("Battery", "Design capacity", $"{d:N0} mWh");
            Add("Battery", "Full charge capacity", $"{f:N0} mWh");
            Add("Battery", "Health", $"{Math.Round(100.0 * f / d)}% of design capacity");
        }

        return items;
    }

    private string Activation()
    {
        foreach (var product in Query($"SELECT LicenseStatus, Name FROM SoftwareLicensingProduct WHERE ApplicationID = '{WindowsAppId}' AND PartialProductKey IS NOT NULL"))
        {
            return Convert.ToInt32(product["LicenseStatus"] ?? 0, CultureInfo.InvariantCulture) switch
            {
                1 => "Activated",
                2 or 3 or 4 or 6 => "Grace period (not yet activated)",
                5 => "Not activated (notification mode)",
                _ => "Not activated",
            };
        }

        return "Unknown";
    }

    private string? Tpm()
    {
        foreach (var tpm in Query("SELECT IsEnabled_InitialValue, SpecVersion FROM Win32_Tpm", @"root\CIMV2\Security\MicrosoftTpm"))
        {
            var version = tpm["SpecVersion"]?.ToString()?.Split(',').FirstOrDefault()?.Trim();
            var enabled = tpm["IsEnabled_InitialValue"] is bool b && b;
            return $"{(enabled ? "Enabled" : "Present, disabled")}{(version is null ? string.Empty : $", version {version}")}";
        }

        return "Not found";
    }

    private string? First(string query, string property, string scope = @"root\CIMV2")
    {
        foreach (var item in Query(query, scope))
        {
            return item[property]?.ToString();
        }

        return null;
    }

    private List<Dictionary<string, object?>> Query(string query, string scope = @"root\CIMV2")
    {
        var list = new List<Dictionary<string, object?>>();
        try
        {
            using var searcher = new ManagementObjectSearcher(scope, query);
            using var results = searcher.Get();
            foreach (var obj in results)
            {
                using (obj)
                {
                    var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                    foreach (var p in obj.Properties)
                    {
                        row[p.Name] = p.Value;
                    }

                    list.Add(row);
                }
            }
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            _log.Warn($"WMI query failed ({scope}: {query}): {ex.Message}");
        }

        return list;
    }

    private static string? Date(string? wmiDate)
    {
        if (string.IsNullOrWhiteSpace(wmiDate))
        {
            return null;
        }

        try
        {
            return ManagementDateTimeConverter.ToDateTime(wmiDate).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }
        catch (ArgumentOutOfRangeException)
        {
            return wmiDate;
        }
    }
}
