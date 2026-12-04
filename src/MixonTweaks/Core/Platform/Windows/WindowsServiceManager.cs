using System.ComponentModel;
using System.Runtime.InteropServices;
using System.ServiceProcess;

namespace MixonTweaks.Core.Platform.Windows;

/// <summary>
/// Reads service startup types from the registry (works for per-user service templates too) and changes
/// them through the Service Control Manager, falling back to the registry when the SCM refuses.
/// </summary>
public sealed class WindowsServiceManager : IServiceManager
{
    private const string ServicesKey = @"SYSTEM\CurrentControlSet\Services";
    private const uint ScManagerConnect = 0x0001;
    private const uint ServiceQueryConfig = 0x0001;
    private const uint ServiceChangeConfig = 0x0002;
    private const uint ServiceNoChange = 0xFFFFFFFF;
    private const uint ServiceConfigDelayedAutoStartInfo = 3;

    private readonly IRegistry _registry;

    public WindowsServiceManager(IRegistry registry)
    {
        _registry = registry;
    }

    public bool Exists(string name) => _registry.GetValue(RegHive.LocalMachine, $"{ServicesKey}\\{name}", "Start") is not null;

    public ServiceStartMode? GetStartMode(string name)
    {
        var start = _registry.GetValue(RegHive.LocalMachine, $"{ServicesKey}\\{name}", "Start");
        if (start is null || start.Kind != RegKind.DWord)
        {
            return null;
        }

        var delayed = _registry.GetValue(RegHive.LocalMachine, $"{ServicesKey}\\{name}", "DelayedAutostart");
        return start.Number switch
        {
            0 => ServiceStartMode.Boot,
            1 => ServiceStartMode.System,
            2 => delayed is { Kind: RegKind.DWord, Number: 1 } ? ServiceStartMode.AutomaticDelayed : ServiceStartMode.Automatic,
            3 => ServiceStartMode.Manual,
            4 => ServiceStartMode.Disabled,
            _ => null,
        };
    }

    public void SetStartMode(string name, ServiceStartMode mode)
    {
        if (!Exists(name))
        {
            throw new InvalidOperationException($"Service {name} is not installed.");
        }

        if (TrySetThroughScm(name, mode, out var error))
        {
            return;
        }

        // Per-user service templates and some services reject ChangeServiceConfig; the registry value is
        // what the SCM reads at boot, so it is the documented fallback.
        try
        {
            var path = $"{ServicesKey}\\{name}";
            var start = mode switch
            {
                ServiceStartMode.Boot => 0,
                ServiceStartMode.System => 1,
                ServiceStartMode.Automatic or ServiceStartMode.AutomaticDelayed => 2,
                ServiceStartMode.Manual => 3,
                _ => 4,
            };
            _registry.SetValue(RegHive.LocalMachine, path, "Start", RegValue.DWord(start));
            if (mode == ServiceStartMode.AutomaticDelayed)
            {
                _registry.SetValue(RegHive.LocalMachine, path, "DelayedAutostart", RegValue.DWord(1));
            }
            else if (mode == ServiceStartMode.Automatic)
            {
                _registry.DeleteValue(RegHive.LocalMachine, path, "DelayedAutostart");
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            throw new InvalidOperationException($"Windows does not allow changing service {name} ({error}; registry: {ex.Message}).", ex);
        }
    }

    public bool IsRunning(string name)
    {
        try
        {
            using var controller = new ServiceController(name);
            return controller.Status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending or ServiceControllerStatus.ContinuePending;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    public Task StopAsync(string name, CancellationToken token) => Task.Run(
        () =>
        {
            using var controller = new ServiceController(name);
            if (controller.Status == ServiceControllerStatus.Stopped)
            {
                return;
            }

            if (!controller.CanStop)
            {
                throw new InvalidOperationException($"Service {name} cannot be stopped while Windows is running.");
            }

            controller.Stop();
            controller.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(20));
        },
        token);

    public Task StartAsync(string name, CancellationToken token) => Task.Run(
        () =>
        {
            using var controller = new ServiceController(name);
            if (controller.Status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending)
            {
                return;
            }

            controller.Start();
            controller.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(20));
        },
        token);

    private static bool TrySetThroughScm(string name, ServiceStartMode mode, out string error)
    {
        error = string.Empty;
        var startType = mode switch
        {
            ServiceStartMode.Boot => 0u,
            ServiceStartMode.System => 1u,
            ServiceStartMode.Automatic or ServiceStartMode.AutomaticDelayed => 2u,
            ServiceStartMode.Manual => 3u,
            _ => 4u,
        };

        var scm = NativeMethods.OpenSCManagerW(null, null, ScManagerConnect);
        if (scm == IntPtr.Zero)
        {
            error = new Win32Exception(Marshal.GetLastWin32Error()).Message;
            return false;
        }

        try
        {
            var service = NativeMethods.OpenServiceW(scm, name, ServiceChangeConfig | ServiceQueryConfig);
            if (service == IntPtr.Zero)
            {
                error = new Win32Exception(Marshal.GetLastWin32Error()).Message;
                return false;
            }

            try
            {
                if (!NativeMethods.ChangeServiceConfigW(service, ServiceNoChange, startType, ServiceNoChange, null, null, IntPtr.Zero, null, null, null, null))
                {
                    error = new Win32Exception(Marshal.GetLastWin32Error()).Message;
                    return false;
                }

                if (startType == 2)
                {
                    var info = new NativeMethods.ServiceDelayedAutoStartInfo { DelayedAutostart = mode == ServiceStartMode.AutomaticDelayed };
                    if (!NativeMethods.ChangeServiceConfig2W(service, ServiceConfigDelayedAutoStartInfo, ref info))
                    {
                        error = new Win32Exception(Marshal.GetLastWin32Error()).Message;
                        return false;
                    }
                }

                return true;
            }
            finally
            {
                NativeMethods.CloseServiceHandle(service);
            }
        }
        finally
        {
            NativeMethods.CloseServiceHandle(scm);
        }
    }

    private static class NativeMethods
    {
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr OpenSCManagerW(string? machineName, string? databaseName, uint desiredAccess);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr OpenServiceW(IntPtr scManager, string serviceName, uint desiredAccess);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ChangeServiceConfigW(
            IntPtr service,
            uint serviceType,
            uint startType,
            uint errorControl,
            string? binaryPathName,
            string? loadOrderGroup,
            IntPtr tagId,
            string? dependencies,
            string? serviceStartName,
            string? password,
            string? displayName);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ChangeServiceConfig2W(IntPtr service, uint infoLevel, ref ServiceDelayedAutoStartInfo info);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool CloseServiceHandle(IntPtr handle);

        [StructLayout(LayoutKind.Sequential)]
        public struct ServiceDelayedAutoStartInfo
        {
            [MarshalAs(UnmanagedType.Bool)]
            public bool DelayedAutostart;
        }
    }
}
