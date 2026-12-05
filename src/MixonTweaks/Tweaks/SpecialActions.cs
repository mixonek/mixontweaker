using System.Text.Json.Nodes;
using MixonTweaks.Core.Engine;
using MixonTweaks.Core.Engine.Actions;
using MixonTweaks.Core.Platform;
using MixonTweaks.Core.Platform.Windows;
using MixonTweaks.Core.Services;

namespace MixonTweaks.Tweaks;

/// <summary>Actions that need a command or a computed value instead of a fixed registry value.</summary>
public static class SpecialActions
{
    private const string PowerKey = @"SYSTEM\CurrentControlSet\Control\Power";

    /// <summary>powercfg /hibernate off|on, detected through HibernateEnabled.</summary>
    public static TweakAction Hibernation() => new CustomAction
    {
        Key = "hibernation",
        Label = "Hibernation",
        Description = "Runs powercfg /hibernate off (deletes hiberfil.sys and turns off hibernation and Fast Startup)",
        RevertDescription = "Runs powercfg /hibernate on when hibernation was on before.",
        Detect = ctx =>
        {
            var value = ctx.Registry.GetValue(RegHive.LocalMachine, PowerKey, "HibernateEnabled");
            return Task.FromResult(value is null ? ActionState.Unavailable("Hibernation is not supported on this device") : ActionState.From(value.Number == 0));
        },
        Capture = ctx =>
        {
            var value = ctx.Registry.GetValue(RegHive.LocalMachine, PowerKey, "HibernateEnabled");
            var on = value is not null && value.Number != 0;
            return Task.FromResult(($"Hibernation: {(on ? "on" : "off")}", new JsonObject { ["on"] = on }));
        },
        Apply = async ctx => await ctx.RunCheckedAsync(CommandSpec.System32("powercfg.exe", "/hibernate", "off")).ConfigureAwait(false),
        Restore = async (ctx, data) =>
        {
            if (data["on"]?.GetValue<bool>() == true)
            {
                await ctx.RunCheckedAsync(CommandSpec.System32("powercfg.exe", "/hibernate", "on")).ConfigureAwait(false);
            }
        },
        Default = async ctx => await ctx.RunCheckedAsync(CommandSpec.System32("powercfg.exe", "/hibernate", "on")).ConfigureAwait(false),
    };

    /// <summary>
    /// One entry of the DirectX global settings list (Settings > System > Display > Graphics). The value holds
    /// several "key=value;" entries; only this entry is changed and the others are kept as they are.
    /// </summary>
    public static TweakAction DirectXGlobal(string entry, string value, string label) => new CustomAction
    {
        Key = $"dxglobal-{entry}",
        Label = label,
        Description = $@"Sets {entry}={value} in HKCU\{DirectXSettings.KeyPath}\{DirectXSettings.GlobalValue} (other entries are kept)",
        RevertDescription = $"Puts the previous {entry} entry back, or removes it when there was none. Other entries are kept.",
        Detect = ctx => Task.FromResult(ActionState.From(DirectXSettings.Get(ReadDirectXGlobal(ctx), entry) == value)),
        Capture = ctx =>
        {
            var current = DirectXSettings.Get(ReadDirectXGlobal(ctx), entry);
            return Task.FromResult(($"{entry}: {current ?? "(not set)"}", new JsonObject { ["value"] = current }));
        },
        Apply = ctx =>
        {
            DirectXSettings.Write(ctx.Registry, DirectXSettings.GlobalValue, entry, value);
            return Task.CompletedTask;
        },
        Restore = (ctx, data) =>
        {
            DirectXSettings.Write(ctx.Registry, DirectXSettings.GlobalValue, entry, data["value"]?.GetValue<string>());
            return Task.CompletedTask;
        },
        Default = ctx =>
        {
            DirectXSettings.Write(ctx.Registry, DirectXSettings.GlobalValue, entry, null);
            return Task.CompletedTask;
        },
    };

    private static string? ReadDirectXGlobal(TweakContext ctx) =>
        ctx.Registry.GetValue(RegHive.CurrentUser, DirectXSettings.KeyPath, DirectXSettings.GlobalValue)?.Text;

    /// <summary>Reserved storage through the DISM PowerShell module (state is an enum, independent of the display language).</summary>
    public static TweakAction ReservedStorage() => new CustomAction
    {
        Key = "reserved-storage",
        Label = "Reserved storage",
        Description = "Runs Set-WindowsReservedStorageState -State Disabled (frees the ~7 GB kept for updates)",
        RevertDescription = "Runs Set-WindowsReservedStorageState -State Enabled when it was enabled before.",
        Detect = async ctx =>
        {
            var state = await ReadReservedStorageAsync(ctx).ConfigureAwait(false);
            return state is null ? ActionState.Unavailable("Reserved storage state could not be read") : ActionState.From(state == "Disabled");
        },
        Capture = async ctx =>
        {
            var state = await ReadReservedStorageAsync(ctx).ConfigureAwait(false) ?? "Unknown";
            return ($"Reserved storage: {state}", new JsonObject { ["state"] = state });
        },
        Apply = ctx => SetReservedStorageAsync(ctx, "Disabled"),
        Restore = (ctx, data) => data["state"]?.GetValue<string>() == "Enabled" ? SetReservedStorageAsync(ctx, "Enabled") : Task.CompletedTask,
        Default = ctx => SetReservedStorageAsync(ctx, "Enabled"),
    };

    private static async Task<string?> ReadReservedStorageAsync(TweakContext ctx)
    {
        var result = await ctx.Platform.Commands.RunAsync(
            CommandSpec.PowerShell("(Get-WindowsReservedStorageState).ReservedStorageState.ToString()", "read reserved storage state") with { LogOutput = false },
            ctx.Token).ConfigureAwait(false);
        var text = result.StdOut.Trim();
        return result.ExitCode == 0 && text is "Enabled" or "Disabled" ? text : null;
    }

    private static async Task SetReservedStorageAsync(TweakContext ctx, string state) =>
        await ctx.RunCheckedAsync(CommandSpec.PowerShell($"Set-WindowsReservedStorageState -State {state} -ErrorAction Stop", $"reserved storage {state}")).ConfigureAwait(false);

    /// <summary>svchost splitting threshold set to the installed memory (in KB) so services are grouped again.</summary>
    public static TweakAction SvcHostSplit()
    {
        const string key = @"SYSTEM\CurrentControlSet\Control";
        const string name = "SvcHostSplitThresholdInKB";
        static long MemoryKb() => Math.Min(uint.MaxValue, Math.Max(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1024 + 1024, 4L * 1024 * 1024));
        return new CustomAction
        {
            Key = "svchost-split",
            Label = "svchost split threshold",
            Description = @"HKLM\SYSTEM\CurrentControlSet\Control  SvcHostSplitThresholdInKB = installed memory in KB",
            RevertDescription = "Restores the previous threshold (Windows default 3670016 KB = 3.5 GB).",
            Detect = ctx =>
            {
                var value = ctx.Registry.GetValue(RegHive.LocalMachine, key, name);
                return Task.FromResult(ActionState.From(value is not null && value.Kind == RegKind.DWord && value.Number >= MemoryKb() - 2048));
            },
            Capture = ctx =>
            {
                var value = ctx.Registry.GetValue(RegHive.LocalMachine, key, name);
                return Task.FromResult(($"{name} = {value?.Display() ?? "(not set)"}", new JsonObject { ["value"] = value?.ToJson() }));
            },
            Apply = ctx =>
            {
                ctx.Registry.SetValue(RegHive.LocalMachine, key, name, RegValue.DWord(MemoryKb()));
                return Task.CompletedTask;
            },
            Restore = (ctx, data) =>
            {
                if (data["value"] is JsonNode node)
                {
                    ctx.Registry.SetValue(RegHive.LocalMachine, key, name, RegValue.FromJson(node));
                }
                else
                {
                    ctx.Registry.DeleteValue(RegHive.LocalMachine, key, name);
                }

                return Task.CompletedTask;
            },
            Default = ctx =>
            {
                ctx.Registry.SetValue(RegHive.LocalMachine, key, name, RegValue.DWord(3670016));
                return Task.CompletedTask;
            },
        };
    }

    /// <summary>Denies write access to the Store's local search database so it cannot show app results in Start search.</summary>
    public static TweakAction StoreSearchResults() => new CustomAction
    {
        Key = "store-search-db",
        Label = "Store search database",
        Description = @"icacls %LOCALAPPDATA%\Packages\Microsoft.WindowsStore_8wekyb3d8bbwe\LocalState\store.db /deny Everyone:F",
        RevertDescription = "Removes the deny entry again with icacls /remove:d.",
        Detect = ctx =>
        {
            var file = StoreDb();
            if (!File.Exists(file))
            {
                return Task.FromResult(ActionState.Unavailable("Microsoft Store search database not found"));
            }

            return Task.FromResult(HasEveryoneDeny(file) is { } denied
                ? ActionState.From(denied)
                : ActionState.Unavailable("The permissions of the Store search database could not be read"));
        },
        Capture = ctx => Task.FromResult(("store.db access: original ACL", new JsonObject())),
        Apply = async ctx => await ctx.RunCheckedAsync(CommandSpec.System32("icacls.exe", StoreDb(), "/deny", "*S-1-1-0:F")).ConfigureAwait(false),
        Restore = async (ctx, _) => await RemoveStoreDenyAsync(ctx).ConfigureAwait(false),
        Default = RemoveStoreDenyAsync,
    };

    /// <summary>Reads the file's ACL through .NET (no text parsing): true when Everyone has a deny entry.</summary>
    private static bool? HasEveryoneDeny(string file)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            var everyone = new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.WorldSid, null);
            var rules = new FileInfo(file).GetAccessControl().GetAccessRules(true, false, typeof(System.Security.Principal.SecurityIdentifier));
            return rules.OfType<System.Security.AccessControl.FileSystemAccessRule>()
                .Any(r => r.AccessControlType == System.Security.AccessControl.AccessControlType.Deny && r.IdentityReference.Equals(everyone));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.AccessControl.PrivilegeNotHeldException)
        {
            return null;
        }
    }

    private static string StoreDb() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Packages",
        "Microsoft.WindowsStore_8wekyb3d8bbwe",
        "LocalState",
        "store.db");

    private static async Task RemoveStoreDenyAsync(TweakContext ctx)
    {
        if (File.Exists(StoreDb()))
        {
            await ctx.RunCheckedAsync(CommandSpec.System32("icacls.exe", StoreDb(), "/remove:d", "*S-1-1-0")).ConfigureAwait(false);
        }
    }

    /// <summary>Uninstalls OneDrive with its own uninstaller; revert reinstalls it with winget (official package).</summary>
    public static TweakAction OneDrive()
    {
        const string uninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\OneDriveSetup.exe";
        return new CustomAction
        {
            Key = "onedrive",
            Label = "OneDrive",
            Description = "Stops OneDrive and runs its own uninstaller (files in your OneDrive folder are NOT deleted)",
            RevertDescription = "Reinstalls OneDrive with winget (package Microsoft.OneDrive from the official source).",
            Detect = ctx =>
            {
                var installed = ctx.Registry.GetValue(RegHive.CurrentUser, uninstallKey, "UninstallString") is not null
                    || ctx.Registry.GetValue(RegHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\OneDriveSetup.exe", "UninstallString") is not null;
                return Task.FromResult(installed ? ActionState.NotApplied : ActionState.Absent("OneDrive is not installed"));
            },
            Capture = ctx => Task.FromResult(("OneDrive: installed", new JsonObject { ["installed"] = true })),
            Apply = async ctx =>
            {
                var uninstall = ctx.Registry.GetValue(RegHive.CurrentUser, uninstallKey, "UninstallString")?.Text
                    ?? ctx.Registry.GetValue(RegHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\OneDriveSetup.exe", "UninstallString")?.Text
                    ?? throw new InvalidOperationException("The OneDrive uninstaller was not found.");
                await ctx.Platform.Commands.RunAsync(CommandSpec.System32("taskkill.exe", "/f", "/im", "OneDrive.exe"), ctx.Token).ConfigureAwait(false);
                var (exe, args) = SplitCommandLine(Environment.ExpandEnvironmentVariables(uninstall));
                var arguments = SplitArguments(args);
                if (!arguments.Contains("/uninstall", StringComparer.OrdinalIgnoreCase))
                {
                    arguments.Add("/uninstall");
                }

                await ctx.RunCheckedAsync(new CommandSpec(exe, arguments) { Timeout = TimeSpan.FromMinutes(10) }).ConfigureAwait(false);
            },
            Restore = (ctx, _) => ReinstallOneDriveAsync(ctx),
            Default = ReinstallOneDriveAsync,
        };
    }

    private static async Task ReinstallOneDriveAsync(TweakContext ctx)
    {
        var winget = WingetLocator.Find() ?? throw new InvalidOperationException("winget is not available, so OneDrive cannot be reinstalled automatically.");
        await ctx.RunCheckedAsync(CommandSpec.Create(winget, "install", "--id", "Microsoft.OneDrive", "--exact", "--source", "winget", "--accept-package-agreements", "--accept-source-agreements", "--silent", "--disable-interactivity") with
        {
            OutputEncoding = new System.Text.UTF8Encoding(false),
            Timeout = TimeSpan.FromMinutes(15),
        }).ConfigureAwait(false);
    }

    /// <summary>Splits "C:\path\app.exe" /args or C:\path\app.exe /args into program and arguments.</summary>
    public static (string Exe, string Args) SplitCommandLine(string commandLine)
    {
        var text = commandLine.Trim();
        if (text.StartsWith('"'))
        {
            var end = text.IndexOf('"', 1);
            return end < 0 ? (text.Trim('"'), string.Empty) : (text[1..end], text[(end + 1)..].Trim());
        }

        var exeEnd = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exeEnd >= 0)
        {
            exeEnd += 4;
            return (text[..exeEnd], text[exeEnd..].Trim());
        }

        var space = text.IndexOf(' ');
        return space < 0 ? (text, string.Empty) : (text[..space], text[(space + 1)..].Trim());
    }

    /// <summary>Splits an argument string at spaces outside double quotes; quotes are removed.</summary>
    public static List<string> SplitArguments(string arguments)
    {
        var result = new List<string>();
        var current = new System.Text.StringBuilder();
        var quoted = false;
        var started = false;
        foreach (var c in arguments)
        {
            if (c == '"')
            {
                quoted = !quoted;
                started = true;
            }
            else if (char.IsWhiteSpace(c) && !quoted)
            {
                if (started)
                {
                    result.Add(current.ToString());
                    current.Clear();
                    started = false;
                }
            }
            else
            {
                current.Append(c);
                started = true;
            }
        }

        if (started)
        {
            result.Add(current.ToString());
        }

        return result;
    }

    private const string BcdObjects = @"BCD00000000\Objects";
    private const string BootManager = "{9dea862c-5cdd-4e70-acc1-f32b344d4795}";

    /// <summary>
    /// Boot menu policy of the default boot entry. It is read from the BCD store in the registry (element
    /// 250000C2: 0 = Legacy, 1 = Standard) and written with bcdedit; no localized text is parsed.
    /// </summary>
    public static TweakAction LegacyBootMenu() => new CustomAction
    {
        Key = "bootmenupolicy",
        Label = "Boot menu policy",
        Description = "Runs bcdedit /set {default} bootmenupolicy legacy (F8 opens Advanced Boot Options again)",
        RevertDescription = "Runs bcdedit /set {default} bootmenupolicy with the previous value (Standard by default).",
        Detect = ctx =>
        {
            var policy = ReadBootMenuPolicy(ctx.Registry);
            return Task.FromResult(policy is null ? ActionState.Unavailable("The boot configuration could not be read") : ActionState.From(policy == "Legacy"));
        },
        Capture = ctx =>
        {
            var policy = ReadBootMenuPolicy(ctx.Registry) ?? "Standard";
            return Task.FromResult(($"bootmenupolicy = {policy}", new JsonObject { ["policy"] = policy }));
        },
        Apply = async ctx => await ctx.RunCheckedAsync(CommandSpec.System32("bcdedit.exe", "/set", "{default}", "bootmenupolicy", "legacy")).ConfigureAwait(false),
        Restore = async (ctx, data) =>
        {
            var policy = data["policy"]?.GetValue<string>();
            var value = string.Equals(policy, "Legacy", StringComparison.OrdinalIgnoreCase) ? "legacy" : "standard";
            await ctx.RunCheckedAsync(CommandSpec.System32("bcdedit.exe", "/set", "{default}", "bootmenupolicy", value)).ConfigureAwait(false);
        },
        Default = async ctx => await ctx.RunCheckedAsync(CommandSpec.System32("bcdedit.exe", "/set", "{default}", "bootmenupolicy", "standard")).ConfigureAwait(false),
    };

    /// <summary>"Legacy" or "Standard", or null when the BCD store cannot be read.</summary>
    public static string? ReadBootMenuPolicy(IRegistry registry)
    {
        try
        {
            var defaultEntry = registry.GetValue(RegHive.LocalMachine, $@"{BcdObjects}\{BootManager}\Elements\23000003", "Element")?.Text;
            if (string.IsNullOrWhiteSpace(defaultEntry) || !Guid.TryParse(defaultEntry, out _))
            {
                return null;
            }

            var element = registry.GetValue(RegHive.LocalMachine, $@"{BcdObjects}\{defaultEntry}\Elements\250000C2", "Element");
            if (element is null)
            {
                return "Standard";
            }

            var bytes = element.Bytes ?? Array.Empty<byte>();
            var number = element.Kind == RegKind.Binary ? (bytes.Length > 0 ? bytes[0] : 1) : element.Number;
            return number == 0 ? "Legacy" : "Standard";
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return null;
        }
    }

    /// <summary>Restarts a service after its configuration changed (follow-up step).</summary>
    public static TweakAction RestartService(string service) => new CommandAction(
        $"restart-{service}",
        CommandSpec.PowerShell($"Restart-Service -Name {CommandSpec.PsQuote(service)} -Force -ErrorAction SilentlyContinue", $"restart service {service}"),
        CommandSpec.PowerShell($"Restart-Service -Name {CommandSpec.PsQuote(service)} -Force -ErrorAction SilentlyContinue", $"restart service {service}"))
    {
        BestEffort = true,
    };

    /// <summary>netsh follow-up step (e.g. Teredo state) with its counterpart for revert.</summary>
    public static TweakAction Netsh(string key, string[] apply, string[] revert) => new CommandAction(
        key,
        CommandSpec.System32("netsh.exe", apply),
        CommandSpec.System32("netsh.exe", revert))
    {
        BestEffort = true,
    };

    /// <summary>Re-applies the time server configuration and forces a sync.</summary>
    public static TweakAction TimeResync() => new CommandAction(
        "w32tm-resync",
        CommandSpec.PowerShell("w32tm /config /update | Out-Null; Restart-Service w32time -Force -ErrorAction SilentlyContinue; w32tm /resync /nowait | Out-Null", "refresh time service"),
        CommandSpec.PowerShell("w32tm /config /update | Out-Null; Restart-Service w32time -Force -ErrorAction SilentlyContinue", "refresh time service"))
    {
        BestEffort = true,
    };
}
