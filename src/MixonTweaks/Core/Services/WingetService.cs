using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MixonTweaks.Core.Logging;
using MixonTweaks.Core.Platform;

namespace MixonTweaks.Core.Services;

public enum WingetOperation
{
    Install,
    Upgrade,
    Uninstall,
}

/// <summary>Installs, upgrades and removes apps through winget, always from the official "winget" source.</summary>
public sealed class WingetService
{
    // winget (App Installer) HRESULT exit codes.
    public const int UpdateNotApplicable = unchecked((int)0x8A15002B);
    public const int PackageAlreadyInstalled = unchecked((int)0x8A150061);
    public const int NoApplicationsFound = unchecked((int)0x8A150014);
    public const int HashMismatch = unchecked((int)0x8A150011);
    public const int PackageInUse = unchecked((int)0x8A150101);
    public const int InstallInProgress = unchecked((int)0x8A150102);
    public const int RebootRequiredToFinish = unchecked((int)0x8A150109);
    public const int InstallerAlreadyInstalled = unchecked((int)0x8A15010D);
    public const int BlockedByPolicy = unchecked((int)0x8A15010F);

    private static readonly string[] Common = ["--source", "winget", "--accept-source-agreements", "--disable-interactivity"];

    private readonly ICommandRunner _commands;
    private readonly ILogger _log;

    public WingetService(ICommandRunner commands, ILogger log)
    {
        _commands = commands;
        _log = log;
    }

    /// <summary>Location of winget.exe for the current user (App Installer execution alias).</summary>
    public static string WingetPath()
    {
        var alias = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "winget.exe");
        return File.Exists(alias) ? alias : "winget.exe";
    }

    public async Task<bool> IsAvailableAsync(CancellationToken token)
    {
        var result = await _commands.RunAsync(Spec(["--version"], null), token).ConfigureAwait(false);
        return result.ExitCode == 0 && result.StdOut.TrimStart().StartsWith('v');
    }

    /// <summary>Ids of installed packages known to the winget source (from "winget export").</summary>
    public async Task<IReadOnlySet<string>> GetInstalledIdsAsync(CancellationToken token)
    {
        var file = Path.Combine(Path.GetTempPath(), $"mixontweaks-winget-{Guid.NewGuid():N}.json");
        try
        {
            var result = await _commands.RunAsync(Spec(["export", "-o", file, .. Common], null) with { LogOutput = false, Timeout = TimeSpan.FromMinutes(5) }, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (!File.Exists(file))
            {
                _log.Warn($"winget export produced no file (exit code {result.ExitCode}).");
                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }

            return ParseExport(await File.ReadAllTextAsync(file, token).ConfigureAwait(false));
        }
        finally
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _log.Warn($"Temporary file {file} could not be deleted: {ex.Message}");
            }
        }
    }

    /// <summary>Reads package ids from a winget export file.</summary>
    public static IReadOnlySet<string> ParseExport(string json)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(json);
        }
        catch (JsonException)
        {
            return ids;
        }

        if (root?["Sources"] is not JsonArray sources)
        {
            return ids;
        }

        foreach (var source in sources)
        {
            if (source?["Packages"] is not JsonArray packages)
            {
                continue;
            }

            foreach (var package in packages)
            {
                if (package?["PackageIdentifier"] is JsonValue v && v.TryGetValue<string>(out var id) && !string.IsNullOrWhiteSpace(id))
                {
                    ids.Add(id);
                }
            }
        }

        return ids;
    }

    public async Task<ToolResult> RunAsync(WingetOperation operation, string id, Action<string>? output, CancellationToken token)
    {
        var args = operation switch
        {
            WingetOperation.Install => (string[])["install", "--id", Quote(id), "--exact", "--silent", "--accept-package-agreements", .. Common],
            WingetOperation.Upgrade => ["upgrade", "--id", Quote(id), "--exact", "--silent", "--accept-package-agreements", .. Common],
            _ => ["uninstall", "--id", Quote(id), "--exact", "--silent", .. Common],
        };
        var result = await _commands.RunAsync(Spec(args, output) with { Timeout = TimeSpan.FromMinutes(30) }, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return Interpret(operation, id, result.ExitCode);
    }

    public async Task<ToolResult> UpgradeAllAsync(Action<string>? output, CancellationToken token)
    {
        var result = await _commands.RunAsync(Spec(["upgrade", "--all", "--silent", "--accept-package-agreements", .. Common], output) with { Timeout = TimeSpan.FromHours(2) }, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return result.ExitCode switch
        {
            0 => ToolResult.Ok("All available upgrades were installed."),
            UpdateNotApplicable or NoApplicationsFound => ToolResult.Ok("Everything is up to date."),
            RebootRequiredToFinish => ToolResult.Ok("Upgrades were installed. Restart the PC to finish.", true),
            _ => ToolResult.Fail($"Some upgrades failed ({Describe(result.ExitCode)}). See the output for details."),
        };
    }

    /// <summary>Maps a winget exit code to a result.</summary>
    public static ToolResult Interpret(WingetOperation operation, string id, int exitCode)
    {
        var verb = operation switch
        {
            WingetOperation.Install => "installed",
            WingetOperation.Upgrade => "upgraded",
            _ => "uninstalled",
        };
        return exitCode switch
        {
            0 => ToolResult.Ok($"{id} {verb}."),
            PackageAlreadyInstalled or InstallerAlreadyInstalled when operation == WingetOperation.Install => ToolResult.Ok($"{id} is already installed."),
            UpdateNotApplicable when operation is WingetOperation.Upgrade or WingetOperation.Install => ToolResult.Ok($"{id} is already up to date."),
            NoApplicationsFound when operation == WingetOperation.Uninstall => ToolResult.Ok($"{id} is not installed."),
            RebootRequiredToFinish => ToolResult.Ok($"{id} {verb}. Restart the PC to finish.", true),
            _ => ToolResult.Fail($"{id} could not be {verb}: {Describe(exitCode)}."),
        };
    }

    public static string Describe(int exitCode) => exitCode switch
    {
        -1 => "winget was stopped or could not be started",
        NoApplicationsFound => "the package was not found in the winget source",
        HashMismatch => "the downloaded installer failed the hash check",
        PackageInUse => "the program is running; close it and try again",
        InstallInProgress => "another installation is in progress",
        BlockedByPolicy => "blocked by an organization policy",
        UpdateNotApplicable => "no applicable upgrade",
        _ => $"exit code 0x{exitCode:X8}",
    };

    private static string Quote(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || id.StartsWith('-') || !id.All(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' or '+'))
        {
            throw new ArgumentException($"Invalid winget id: {id}", nameof(id));
        }

        return id;
    }

    private static CommandSpec Spec(string[] args, Action<string>? output) =>
        new(WingetPath(), args) { OnOutput = output, OutputEncoding = new UTF8Encoding(false), DisplayName = $"winget {CommandSpec.JoinForDisplay(args)}" };
}
