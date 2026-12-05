using System.Diagnostics;
using System.Runtime.InteropServices;
using MixonTweaks.Core.Logging;

namespace MixonTweaks.Core.Platform.Windows;

/// <summary>
/// Task Scheduler access through the Schedule.Service COM object, with schtasks.exe as fallback for
/// changes the COM call refuses.
/// </summary>
public sealed class WindowsTaskScheduler : ITaskSchedulerService
{
    private readonly ILogger _log;
    private readonly object _sync = new();
    private dynamic? _service;

    public WindowsTaskScheduler(ILogger log)
    {
        _log = log;
    }

    public ScheduledTaskState? GetState(string taskPath)
    {
        lock (_sync)
        {
            var task = OpenTask(taskPath);
            if (task is null)
            {
                return null;
            }

            try
            {
                bool enabled = task.Enabled;
                return enabled ? ScheduledTaskState.Enabled : ScheduledTaskState.Disabled;
            }
            finally
            {
                Release(task);
            }
        }
    }

    public void SetEnabled(string taskPath, bool enabled)
    {
        lock (_sync)
        {
            var task = OpenTask(taskPath) ?? throw new InvalidOperationException($"Scheduled task {taskPath} does not exist.");
            try
            {
                task.Enabled = enabled;
                return;
            }
            catch (COMException ex)
            {
                _log.Warn($"Task Scheduler refused to change {taskPath} ({ex.Message}); trying schtasks.exe.");
            }
            catch (UnauthorizedAccessException ex)
            {
                _log.Warn($"Task Scheduler refused to change {taskPath} ({ex.Message}); trying schtasks.exe.");
            }
            finally
            {
                Release(task);
            }
        }

        RunSchtasks(taskPath, enabled);
    }

    private void RunSchtasks(string taskPath, bool enabled)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add("/Change");
        start.ArgumentList.Add("/TN");
        start.ArgumentList.Add(taskPath);
        start.ArgumentList.Add(enabled ? "/ENABLE" : "/DISABLE");
        using var process = Process.Start(start) ?? throw new InvalidOperationException("schtasks.exe could not be started.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(30000))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"schtasks.exe did not finish changing {taskPath} within 30 seconds.");
        }

        process.WaitForExit();
        var output = stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult();
        _log.Info($"EXIT {process.ExitCode}: schtasks /Change /TN \"{taskPath}\" {(enabled ? "/ENABLE" : "/DISABLE")}");
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"schtasks.exe could not change {taskPath} (exit code {process.ExitCode}): {output.Trim()}");
        }
    }

    private dynamic? OpenTask(string taskPath)
    {
        var service = Service();
        var index = taskPath.LastIndexOf('\\');
        var folderPath = index <= 0 ? "\\" : taskPath[..index];
        var name = taskPath[(index + 1)..];
        dynamic? folder = null;
        try
        {
            folder = service.GetFolder(folderPath);
            return folder.GetTask(name);
        }
        catch (COMException)
        {
            return null;
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
        finally
        {
            if (folder is not null)
            {
                Release(folder);
            }
        }
    }

    private dynamic Service()
    {
        if (_service is not null)
        {
            return _service;
        }

        var type = Type.GetTypeFromProgID("Schedule.Service") ?? throw new InvalidOperationException("Task Scheduler COM service is not available.");
        dynamic service = Activator.CreateInstance(type) ?? throw new InvalidOperationException("Task Scheduler could not be started.");
        service.Connect();
        _service = service;
        return service;
    }

    private static void Release(object comObject)
    {
        if (Marshal.IsComObject(comObject))
        {
            Marshal.ReleaseComObject(comObject);
        }
    }
}
