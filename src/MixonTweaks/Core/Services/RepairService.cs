using System.Diagnostics;
using System.Text;
using MixonTweaks.Core.Logging;
using MixonTweaks.Core.Platform;

namespace MixonTweaks.Core.Services;

/// <summary>Built-in Windows repair tools (SFC, DISM, chkdsk, Windows Update reset...).</summary>
public sealed class RepairService
{
    private static readonly string[] UpdateServices = { "wuauserv", "bits", "cryptsvc", "msiserver" };

    private readonly ICommandRunner _commands;
    private readonly IServiceManager _services;
    private readonly ShellControl _shell;
    private readonly ILogger _log;

    public RepairService(ICommandRunner commands, IServiceManager services, ShellControl shell, ILogger log)
    {
        _commands = commands;
        _services = services;
        _shell = shell;
        _log = log;
    }

    public IReadOnlyList<MaintenanceOperation> Operations() => new[]
    {
        new MaintenanceOperation
        {
            Id = "repair.dism-check", Group = "System files", Name = "DISM CheckHealth",
            Description = "Quick check whether the Windows component store is flagged as corrupted. Changes nothing.",
            Duration = "under a minute", Glyph = "\uE9D9",
            Run = (output, token) => Dism("/CheckHealth", output, token),
        },
        new MaintenanceOperation
        {
            Id = "repair.dism-scan", Group = "System files", Name = "DISM ScanHealth",
            Description = "Full scan of the component store for corruption. Changes nothing.",
            Duration = "5–15 minutes", Glyph = "\uE721",
            Run = (output, token) => Dism("/ScanHealth", output, token),
        },
        new MaintenanceOperation
        {
            Id = "repair.dism-restore", Group = "System files", Name = "DISM RestoreHealth",
            Description = "Repairs the component store, downloading good copies of damaged files from Windows Update. Run this before SFC when SFC cannot fix files.",
            Duration = "10–30 minutes", Glyph = "\uE90F",
            Run = (output, token) => Dism("/RestoreHealth", output, token),
        },
        new MaintenanceOperation
        {
            Id = "repair.sfc", Group = "System files", Name = "System File Checker (sfc /scannow)",
            Description = "Checks all protected Windows files and replaces damaged ones from the component store. Details are written to %WINDIR%\\Logs\\CBS\\CBS.log.",
            Duration = "5–20 minutes", Glyph = "\uE9F5",
            Run = Sfc,
        },
        new MaintenanceOperation
        {
            Id = "repair.chkdsk", Group = "System files", Name = "Check system drive (chkdsk /scan)",
            Description = "Online scan of the system drive's file system while Windows runs. Problems that need an offline repair are reported; nothing is scheduled automatically.",
            Duration = "1–10 minutes", Glyph = "\uEDA2",
            Run = Chkdsk,
        },
        new MaintenanceOperation
        {
            Id = "repair.wmi-verify", Group = "System files", Name = "Verify WMI repository",
            Description = "Checks the WMI repository for consistency (winmgmt /verifyrepository). If it is inconsistent, it is salvaged (winmgmt /salvagerepository), which keeps existing data.",
            Duration = "under a minute", Glyph = "\uE9F9",
            Run = Wmi,
        },
        new MaintenanceOperation
        {
            Id = "repair.wu-reset", Group = "Windows Update & Store", Name = "Reset Windows Update components",
            Description = "Stops the update services, renames the SoftwareDistribution and catroot2 folders (kept as .bak), and starts the services again. Fixes updates that are stuck or fail repeatedly. Update history in Settings is cleared.",
            Duration = "under a minute", Glyph = "\uE895",
            Confirmation = "Windows Update services will be stopped and the update cache folders renamed. Downloaded updates will be downloaded again. Continue?",
            Run = ResetWindowsUpdate,
        },
        new MaintenanceOperation
        {
            Id = "repair.store-reset", Group = "Windows Update & Store", Name = "Reset Microsoft Store cache",
            Description = "Runs wsreset, which clears the Store cache. The Store window opens when it is done.",
            Duration = "under a minute", Glyph = "\uE719",
            Run = (output, token) => Simple(CommandSpec.System32("WSReset.exe") with { OnOutput = output, Timeout = TimeSpan.FromMinutes(5) }, "Store cache reset", token),
        },
        new MaintenanceOperation
        {
            Id = "repair.winget", Group = "Windows Update & Store", Name = "Repair winget",
            Description = "Re-registers App Installer (winget) for your account and resets the winget sources to the official defaults.",
            Duration = "under a minute", Glyph = "\uE7B8",
            Run = RepairWinget,
        },
        new MaintenanceOperation
        {
            Id = "repair.defender-update", Group = "Windows Update & Store", Name = "Update Microsoft Defender signatures",
            Description = "Downloads the newest Microsoft Defender security intelligence. Fails harmlessly when another antivirus replaces Defender.",
            Duration = "under a minute", Glyph = "\uE83D",
            Run = DefenderUpdate,
        },
        new MaintenanceOperation
        {
            Id = "repair.start-search", Group = "Shell", Name = "Re-register Start menu and Search",
            Description = "Re-registers the Start menu, shell experience and Windows Search packages for your account. Fixes a Start menu or search box that does not open.",
            Duration = "under a minute", Glyph = "\uE700",
            Run = ReRegisterShell,
        },
        new MaintenanceOperation
        {
            Id = "repair.icon-cache", Group = "Shell", Name = "Rebuild icon and thumbnail cache",
            Description = "Restarts Explorer and deletes the icon and thumbnail cache databases so wrong or blank icons are rebuilt. The desktop and taskbar disappear for a few seconds.",
            Duration = "under a minute", Glyph = "\uE8B9",
            Run = RebuildIconCache,
        },
        new MaintenanceOperation
        {
            Id = "repair.restart-explorer", Group = "Shell", Name = "Restart Explorer",
            Description = "Restarts the Windows shell (taskbar, desktop, File Explorer). Open Explorer windows are closed.",
            Duration = "a few seconds", Glyph = "\uE72C",
            Run = async (output, token) => await _shell.RestartExplorerAsync(token).ConfigureAwait(false)
                ? ToolResult.Ok("Explorer restarted.")
                : ToolResult.Fail("Explorer did not come back automatically; it was started manually."),
        },
        new MaintenanceOperation
        {
            Id = "repair.time-sync", Group = "Other", Name = "Resynchronize time",
            Description = "Starts the Windows Time service if needed and forces a time synchronization with the configured time server.",
            Duration = "a few seconds", Glyph = "\uE823",
            Run = TimeSync,
        },
        new MaintenanceOperation
        {
            Id = "repair.perf-counters", Group = "Other", Name = "Rebuild performance counters",
            Description = "Rebuilds the performance counter registry (lodctr /R) and resyncs WMI. Fixes Task Manager or monitoring tools that show no CPU/disk data.",
            Duration = "under a minute", Glyph = "\uE9D2",
            Run = PerfCounters,
        },
        new MaintenanceOperation
        {
            Id = "repair.gpupdate", Group = "Other", Name = "Refresh Group Policy",
            Description = "Runs gpupdate /force so policy changes take effect without signing out.",
            Duration = "under a minute", Glyph = "\uE8D7",
            Run = (output, token) => Simple(CommandSpec.System32("gpupdate.exe", "/force") with { OnOutput = output, Timeout = TimeSpan.FromMinutes(5) }, "Group Policy refreshed", token),
        },
        new MaintenanceOperation
        {
            Id = "repair.firewall-reset", Group = "Other", Name = "Reset Windows Firewall rules",
            Description = "Restores the default Windows Firewall rules and settings. Rules added by programs and by you are deleted; programs ask for access again.",
            Duration = "a few seconds", Glyph = "\uE785",
            Confirmation = "All custom firewall rules will be deleted and the default rules restored. Continue?",
            Run = (output, token) => Simple(CommandSpec.System32("netsh.exe", "advfirewall", "reset") with { OnOutput = output, Timeout = TimeSpan.FromMinutes(5) }, "Firewall reset to defaults", token),
        },
    };

    private async Task<ToolResult> Dism(string action, Action<string> output, CancellationToken token)
    {
        var result = await _commands.RunAsync(CommandSpec.System32("Dism.exe", "/Online", "/Cleanup-Image", action) with { OnOutput = output, Timeout = TimeSpan.FromHours(2) }, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        var text = result.Combined;
        if (result.ExitCode != 0)
        {
            return ToolResult.Fail($"DISM finished with exit code {result.ExitCode}. {LastMeaningfulLine(text)}");
        }

        if (text.Contains("repairable", StringComparison.OrdinalIgnoreCase) && !text.Contains("No component store corruption", StringComparison.OrdinalIgnoreCase))
        {
            return ToolResult.Ok("Corruption was found and is repairable. Run DISM RestoreHealth.");
        }

        return ToolResult.Ok(LastMeaningfulLine(text) ?? "DISM finished successfully.");
    }

    private async Task<ToolResult> Sfc(Action<string> output, CancellationToken token)
    {
        // sfc writes UTF-16 when its output is redirected.
        var spec = CommandSpec.System32("sfc.exe", "/scannow") with { OutputEncoding = Encoding.Unicode, OnOutput = output, Timeout = TimeSpan.FromHours(2) };
        var result = await _commands.RunAsync(spec, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        var summary = InterpretSfc(result.Combined);
        return result.ExitCode is 0 or 1 && summary is not null
            ? ToolResult.Ok(summary, summary.Contains("restart", StringComparison.OrdinalIgnoreCase))
            : ToolResult.Fail(summary ?? $"sfc finished with exit code {result.ExitCode}.");
    }

    /// <summary>Turns the sfc output into one sentence.</summary>
    public static string? InterpretSfc(string output)
    {
        var text = output.Replace("\0", string.Empty, StringComparison.Ordinal);
        if (text.Contains("did not find any integrity violations", StringComparison.OrdinalIgnoreCase))
        {
            return "No integrity violations were found.";
        }

        if (text.Contains("successfully repaired", StringComparison.OrdinalIgnoreCase))
        {
            return "Damaged files were found and successfully repaired. Restart the PC.";
        }

        if (text.Contains("unable to fix some of them", StringComparison.OrdinalIgnoreCase))
        {
            return "Damaged files were found but some could not be repaired. Run DISM RestoreHealth, restart and run SFC again.";
        }

        if (text.Contains("could not perform the requested operation", StringComparison.OrdinalIgnoreCase))
        {
            return "SFC could not run. Restart the PC and try again, or run it in Safe Mode.";
        }

        if (text.Contains("repair operation pending", StringComparison.OrdinalIgnoreCase) || text.Contains("system repair pending", StringComparison.OrdinalIgnoreCase))
        {
            return "A repair is pending. Restart the PC and run SFC again.";
        }

        return LastMeaningfulLine(text);
    }

    private async Task<ToolResult> Chkdsk(Action<string> output, CancellationToken token)
    {
        var drive = (Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\").TrimEnd('\\');
        var result = await _commands.RunAsync(CommandSpec.System32("chkdsk.exe", drive, "/scan") with { OnOutput = output, Timeout = TimeSpan.FromHours(2) }, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return result.ExitCode switch
        {
            0 => ToolResult.Ok($"No problems were found on {drive}."),
            1 => ToolResult.Ok($"Errors were found and fixed on {drive}."),
            2 => ToolResult.Ok($"Disk cleanup tasks were done on {drive}; no errors."),
            3 => ToolResult.Fail($"Problems were found on {drive} that need an offline repair. Run \"chkdsk {drive} /spotfix\" from an administrator command prompt and restart."),
            _ => ToolResult.Fail($"chkdsk finished with exit code {result.ExitCode}. {LastMeaningfulLine(result.Combined)}"),
        };
    }

    private async Task<ToolResult> Wmi(Action<string> output, CancellationToken token)
    {
        var verify = await _commands.RunAsync(CommandSpec.System32(Path.Combine("wbem", "winmgmt.exe"), "/verifyrepository") with { OnOutput = output }, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (verify.Combined.Contains("is consistent", StringComparison.OrdinalIgnoreCase) && !verify.Combined.Contains("not consistent", StringComparison.OrdinalIgnoreCase))
        {
            return ToolResult.Ok("The WMI repository is consistent. Nothing was changed.");
        }

        output("The repository is not consistent; salvaging it.");
        var salvage = await _commands.RunAsync(CommandSpec.System32(Path.Combine("wbem", "winmgmt.exe"), "/salvagerepository") with { OnOutput = output }, token).ConfigureAwait(false);
        return salvage.ExitCode == 0
            ? ToolResult.Ok("The WMI repository was salvaged.", true)
            : ToolResult.Fail($"Salvaging the WMI repository failed with exit code {salvage.ExitCode}.");
    }

    private async Task<ToolResult> ResetWindowsUpdate(Action<string> output, CancellationToken token)
    {
        var stopped = new List<string>();
        try
        {
            foreach (var service in UpdateServices.Where(_services.Exists))
            {
                if (_services.IsRunning(service))
                {
                    output($"Stopping {service}...");
                    await _services.StopAsync(service, token).ConfigureAwait(false);
                    stopped.Add(service);
                }
            }

            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var renamed = new List<string>();
            foreach (var folder in new[] { Path.Combine(windows, "SoftwareDistribution"), Path.Combine(Environment.SystemDirectory, "catroot2") })
            {
                if (!Directory.Exists(folder))
                {
                    continue;
                }

                var target = $"{folder}.bak-{stamp}";
                try
                {
                    Directory.Move(folder, target);
                    renamed.Add(Path.GetFileName(folder));
                    output($"Renamed {folder} to {target}");
                    _log.Info($"  Renamed {folder} -> {target}");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    output($"{folder} could not be renamed: {ex.Message}");
                    _log.Warn($"  {folder} could not be renamed: {ex.Message}");
                }
            }

            return renamed.Count > 0
                ? ToolResult.Ok($"Windows Update components were reset ({string.Join(", ", renamed)} renamed). Check for updates again.", true)
                : ToolResult.Fail("The update cache folders could not be renamed (files in use). Restart the PC and try again.");
        }
        finally
        {
            foreach (var service in stopped)
            {
                try
                {
                    output($"Starting {service}...");
                    await _services.StartAsync(service, CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or TimeoutException)
                {
                    _log.Warn($"  {service} could not be started again: {ex.Message}");
                }
            }
        }
    }

    private async Task<ToolResult> RepairWinget(Action<string> output, CancellationToken token)
    {
        var register = await _commands.RunAsync(CommandSpec.PowerShell(
            "Add-AppxPackage -RegisterByFamilyName -MainPackage 'Microsoft.DesktopAppInstaller_8wekyb3d8bbwe' -ErrorAction Stop; 'App Installer re-registered.'",
            "re-register App Installer") with { OnOutput = output }, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        var reset = await _commands.RunAsync(new CommandSpec(WingetService.WingetPath(), ["source", "reset", "--force", "--disable-interactivity"]) { OnOutput = output, OutputEncoding = new UTF8Encoding(false), Timeout = TimeSpan.FromMinutes(5) }, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (register.ExitCode != 0 && reset.ExitCode != 0)
        {
            return ToolResult.Fail("winget could not be repaired. Install or update \"App Installer\" from the Microsoft Store.");
        }

        return reset.ExitCode == 0
            ? ToolResult.Ok("winget sources were reset to the defaults.")
            : ToolResult.Fail($"App Installer was re-registered, but resetting the sources failed (exit code {reset.ExitCode}).");
    }

    private async Task<ToolResult> DefenderUpdate(Action<string> output, CancellationToken token)
    {
        var exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Windows Defender", "MpCmdRun.exe");
        if (!File.Exists(exe))
        {
            return ToolResult.Fail("Microsoft Defender is not installed.");
        }

        return await Simple(new CommandSpec(exe, ["-SignatureUpdate"]) { OnOutput = output, Timeout = TimeSpan.FromMinutes(15) }, "Defender signatures updated", token).ConfigureAwait(false);
    }

    private async Task<ToolResult> ReRegisterShell(Action<string> output, CancellationToken token)
    {
        const string script = """
            $names = 'Microsoft.Windows.StartMenuExperienceHost','Microsoft.Windows.ShellExperienceHost','MicrosoftWindows.Client.CBS','Microsoft.Windows.Search','MicrosoftWindows.Client.Core'
            $count = 0
            foreach ($p in Get-AppxPackage | Where-Object { $names -contains $_.Name }) {
              try { Add-AppxPackage -DisableDevelopmentMode -Register (Join-Path $p.InstallLocation 'AppxManifest.xml') -ErrorAction Stop; "Re-registered $($p.Name)"; $count++ }
              catch { "Failed $($p.Name): $($_.Exception.Message)" }
            }
            "COUNT=$count"
            """;
        var result = await _commands.RunAsync(CommandSpec.PowerShell(script, "re-register Start and Search") with { OnOutput = output }, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        var countLine = result.StdOut.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.StartsWith("COUNT=", StringComparison.Ordinal));
        var count = countLine is null ? 0 : int.TryParse(countLine[6..], out var c) ? c : 0;
        return count > 0
            ? ToolResult.Ok($"{count} shell package(s) re-registered. Sign out and back in if Start still misbehaves.")
            : ToolResult.Fail("No shell package could be re-registered. See the output for details.");
    }

    private async Task<ToolResult> RebuildIconCache(Action<string> output, CancellationToken token)
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var explorerCache = Path.Combine(local, "Microsoft", "Windows", "Explorer");
        var deleted = 0;
        var skipped = 0;
        var restarted = await _shell.RestartExplorerAsync(token, () =>
        {
            var files = new List<string> { Path.Combine(local, "IconCache.db") };
            if (Directory.Exists(explorerCache))
            {
                files.AddRange(Directory.EnumerateFiles(explorerCache, "iconcache_*.db"));
                files.AddRange(Directory.EnumerateFiles(explorerCache, "thumbcache_*.db"));
            }

            foreach (var file in files.Where(File.Exists))
            {
                try
                {
                    File.Delete(file);
                    deleted++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    skipped++;
                }
            }
        }).ConfigureAwait(false);
        output($"{deleted} cache file(s) deleted, {skipped} in use.");
        var summary = $"{deleted} cache file(s) deleted{(skipped > 0 ? $", {skipped} were in use (restart the PC to finish)" : string.Empty)}.";
        return restarted ? ToolResult.Ok(summary, skipped > 0) : ToolResult.Fail(summary + " Explorer had to be started manually.");
    }

    private async Task<ToolResult> TimeSync(Action<string> output, CancellationToken token)
    {
        if (_services.Exists("w32time") && !_services.IsRunning("w32time"))
        {
            output("Starting the Windows Time service...");
            if (_services.GetStartMode("w32time") == ServiceStartMode.Disabled)
            {
                return ToolResult.Fail("The Windows Time service is disabled. Set it to Manual in Services first.");
            }

            await _services.StartAsync("w32time", token).ConfigureAwait(false);
        }

        return await Simple(CommandSpec.System32("w32tm.exe", "/resync", "/force") with { OnOutput = output, Timeout = TimeSpan.FromMinutes(2) }, "Time synchronized", token).ConfigureAwait(false);
    }

    private async Task<ToolResult> PerfCounters(Action<string> output, CancellationToken token)
    {
        var first = await _commands.RunAsync(CommandSpec.System32("lodctr.exe", "/R") with { OnOutput = output }, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        var second = await _commands.RunAsync(CommandSpec.System32(Path.Combine("wbem", "winmgmt.exe"), "/resyncperf") with { OnOutput = output }, token).ConfigureAwait(false);
        return first.ExitCode == 0 && second.ExitCode == 0
            ? ToolResult.Ok("Performance counters were rebuilt.")
            : ToolResult.Fail($"lodctr exit code {first.ExitCode}, winmgmt exit code {second.ExitCode}.");
    }

    private async Task<ToolResult> Simple(CommandSpec spec, string success, CancellationToken token)
    {
        var result = await _commands.RunAsync(spec, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return result.ExitCode == 0
            ? ToolResult.Ok($"{success}.")
            : ToolResult.Fail($"Exit code {result.ExitCode}. {LastMeaningfulLine(result.Combined)}".Trim());
    }

    /// <summary>Last output line that contains letters (skips progress lines).</summary>
    public static string? LastMeaningfulLine(string text)
    {
        return text.Replace("\0", string.Empty, StringComparison.Ordinal)
            .Split('\n')
            .Select(l => l.Trim())
            .LastOrDefault(l => l.Length > 3 && l.Any(char.IsLetter) && !l.StartsWith('[') && !l.StartsWith("Progress", StringComparison.Ordinal));
    }
}

/// <summary>Explorer restart, sign out and reboot.</summary>
public sealed class ShellControl
{
    private readonly ICommandRunner _commands;
    private readonly ILogger _log;

    public ShellControl(ICommandRunner commands, ILogger log)
    {
        _commands = commands;
        _log = log;
    }

    /// <summary>
    /// Stops Explorer and lets Windows restart it (AutoRestartShell), so the shell is not started with
    /// administrator rights. Returns false when Explorer had to be started by this program.
    /// </summary>
    public async Task<bool> RestartExplorerAsync(CancellationToken token, Action? whileStopped = null)
    {
        _log.Info("Restarting Explorer.");
        await _commands.RunAsync(CommandSpec.System32("taskkill.exe", "/f", "/im", "explorer.exe"), token).ConfigureAwait(false);
        await WaitUntilAsync(() => !IsExplorerRunning(), TimeSpan.FromSeconds(5), token).ConfigureAwait(false);
        whileStopped?.Invoke();
        if (await WaitUntilAsync(IsExplorerRunning, TimeSpan.FromSeconds(10), token).ConfigureAwait(false))
        {
            return true;
        }

        _log.Warn("Explorer did not restart by itself; starting it.");
        try
        {
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            _log.Error("Explorer could not be started", ex);
        }

        return false;
    }

    public Task RebootAsync(CancellationToken token) =>
        _commands.RunAsync(CommandSpec.System32("shutdown.exe", "/r", "/t", "5", "/c", "MixonTweaks: restarting to finish applying changes."), token);

    public Task SignOutAsync(CancellationToken token) =>
        _commands.RunAsync(CommandSpec.System32("shutdown.exe", "/l"), token);

    private static bool IsExplorerRunning()
    {
        var processes = Process.GetProcessesByName("explorer");
        var running = processes.Length > 0;
        foreach (var p in processes)
        {
            p.Dispose();
        }

        return running;
    }

    private static async Task<bool> WaitUntilAsync(Func<bool> condition, TimeSpan timeout, CancellationToken token)
    {
        var until = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < until)
        {
            if (condition())
            {
                return true;
            }

            await Task.Delay(250, token).ConfigureAwait(false);
        }

        return condition();
    }
}
