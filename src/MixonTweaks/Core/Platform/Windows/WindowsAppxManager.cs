using System.Diagnostics;
using System.Text.Json.Nodes;
using MixonTweaks.Core.Logging;

namespace MixonTweaks.Core.Platform.Windows;

/// <summary>Appx management through Windows PowerShell (Appx and DISM modules) and winget.</summary>
public sealed class WindowsAppxManager : IAppxManager
{
    private readonly ICommandRunner _commands;
    private readonly ILogger _log;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private AppxInventory? _cache;

    public WindowsAppxManager(ICommandRunner commands, ILogger log)
    {
        _commands = commands;
        _log = log;
    }

    public async Task<AppxInventory> GetInventoryAsync(bool refresh, CancellationToken token)
    {
        await _lock.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (_cache is not null && !refresh)
            {
                return _cache;
            }

            const string script =
                "$u=@(Get-AppxPackage | Select-Object Name,PackageFullName,PackageFamilyName,InstallLocation,NonRemovable);" +
                "$p=@(Get-AppxProvisionedPackage -Online | Select-Object DisplayName,PackageName);" +
                "[pscustomobject]@{Installed=$u;Provisioned=$p} | ConvertTo-Json -Depth 4 -Compress";
            var result = await _commands.RunAsync(CommandSpec.PowerShell(script, "list installed and provisioned apps") with { LogOutput = false }, token).ConfigureAwait(false);
            if (result.ExitCode != 0)
            {
                throw new InvalidOperationException($"The list of installed apps could not be read: {result.StdErr.Trim()}");
            }

            _cache = Parse(result.StdOut);
            _log.Info($"App inventory: {_cache.Installed.Count} installed for this user, {_cache.Provisioned.Count} provisioned.");
            return _cache;
        }
        finally
        {
            _lock.Release();
        }
    }

    public static AppxInventory Parse(string json)
    {
        var start = json.IndexOf('{');
        if (start < 0)
        {
            return AppxInventory.Empty;
        }

        var root = JsonNode.Parse(json[start..]);
        var installed = new List<AppxPackageInfo>();
        foreach (var node in AsArray(root?["Installed"]))
        {
            var name = node?["Name"]?.GetValue<string>();
            var full = node?["PackageFullName"]?.GetValue<string>();
            var family = node?["PackageFamilyName"]?.GetValue<string>();
            if (name is null || full is null || family is null)
            {
                continue;
            }

            var nonRemovable = node?["NonRemovable"] is JsonValue v && v.TryGetValue<bool>(out var b) && b;
            installed.Add(new AppxPackageInfo(name, full, family, node?["InstallLocation"]?.GetValue<string>(), nonRemovable));
        }

        var provisioned = new List<ProvisionedPackageInfo>();
        foreach (var node in AsArray(root?["Provisioned"]))
        {
            var display = node?["DisplayName"]?.GetValue<string>();
            var package = node?["PackageName"]?.GetValue<string>();
            if (display is not null && package is not null)
            {
                provisioned.Add(new ProvisionedPackageInfo(display, package));
            }
        }

        return new AppxInventory(installed, provisioned);
    }

    public async Task RemoveAsync(IReadOnlyList<string> packageFullNames, IReadOnlyList<string> provisionedNames, AppxRemovalScope scope, CancellationToken token)
    {
        var allUsers = scope == AppxRemovalScope.AllUsers ? " -AllUsers" : string.Empty;
        var lines = new List<string> { "$ErrorActionPreference='Stop'" };
        foreach (var full in packageFullNames)
        {
            lines.Add($"Remove-AppxPackage -Package {CommandSpec.PsQuote(full)}{allUsers}");
        }

        foreach (var name in provisionedNames)
        {
            lines.Add($"Remove-AppxProvisionedPackage -Online -PackageName {CommandSpec.PsQuote(name)} | Out-Null");
        }

        lines.Add("'REMOVED'");
        var label = string.Join(", ", packageFullNames.Concat(provisionedNames).Distinct());
        var result = await _commands.RunAsync(CommandSpec.PowerShell(string.Join(";", lines), $"remove {label}"), token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (result.ExitCode != 0 || !result.StdOut.Contains("REMOVED", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Removal failed: {FirstError(result)}");
        }
    }

    public async Task<bool> TryRegisterAsync(string packageFamilyName, CancellationToken token)
    {
        var script = $"try {{ Add-AppxPackage -RegisterByFamilyName -MainPackage {CommandSpec.PsQuote(packageFamilyName)} -ErrorAction Stop; 'OK' }} catch {{ 'FAIL: ' + $_.Exception.Message }}";
        var result = await _commands.RunAsync(CommandSpec.PowerShell(script, $"re-register {packageFamilyName}"), token).ConfigureAwait(false);
        return result.ExitCode == 0 && result.StdOut.Trim().EndsWith("OK", StringComparison.Ordinal);
    }

    public async Task<bool> TryInstallFromStoreAsync(string storeProductId, CancellationToken token)
    {
        if (string.IsNullOrEmpty(storeProductId) || !storeProductId.All(char.IsAsciiLetterOrDigit))
        {
            _log.Warn($"Invalid Microsoft Store product id: {storeProductId}");
            return false;
        }

        var winget = WingetLocator.Find();
        if (winget is null)
        {
            _log.Warn("winget is not available, so the app cannot be reinstalled automatically.");
            return false;
        }

        var spec = CommandSpec.Create(winget, "install", "--id", storeProductId, "--source", "msstore", "--exact", "--accept-package-agreements", "--accept-source-agreements", "--silent", "--disable-interactivity") with
        {
            OutputEncoding = new System.Text.UTF8Encoding(false),
            Timeout = TimeSpan.FromMinutes(15),
        };
        var result = await _commands.RunAsync(spec, token).ConfigureAwait(false);
        return result.ExitCode == 0;
    }

    public void OpenStorePage(string packageFamilyName)
    {
        try
        {
            Process.Start(new ProcessStartInfo($"ms-windows-store://pdp/?PFN={Uri.EscapeDataString(packageFamilyName)}") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            _log.Warn($"The Microsoft Store could not be opened: {ex.Message}");
        }
    }

    private static IEnumerable<JsonNode?> AsArray(JsonNode? node) => node switch
    {
        JsonArray array => array,
        JsonObject obj => new JsonNode?[] { obj },
        _ => Array.Empty<JsonNode?>(),
    };

    private static string FirstError(CommandResult result)
    {
        var text = string.IsNullOrWhiteSpace(result.StdErr) ? result.StdOut : result.StdErr;
        var line = text.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? $"exit code {result.ExitCode}";
        return line.Length > 400 ? line[..400] : line;
    }
}

/// <summary>Locates winget.exe (App Installer).</summary>
public static class WingetLocator
{
    public static string? Find()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var alias = Path.Combine(local, "Microsoft", "WindowsApps", "winget.exe");
        if (File.Exists(alias))
        {
            return alias;
        }

        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(dir.Trim(), "winget.exe");
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
            catch (ArgumentException)
            {
                // Invalid PATH entry.
            }
        }

        return null;
    }
}
