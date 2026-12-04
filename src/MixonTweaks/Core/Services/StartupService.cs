using MixonTweaks.Core.Logging;
using MixonTweaks.Core.Platform;

namespace MixonTweaks.Core.Services;

public enum StartupSource
{
    UserRun,
    MachineRun,
    MachineRun32,
    UserFolder,
    CommonFolder,
}

/// <summary>A program that starts with Windows.</summary>
public sealed record StartupEntry(string Name, string Command, StartupSource Source, bool Enabled)
{
    public string Location => Source switch
    {
        StartupSource.UserRun => @"HKCU\...\Run",
        StartupSource.MachineRun => @"HKLM\...\Run",
        StartupSource.MachineRun32 => @"HKLM\...\WOW6432Node\...\Run",
        StartupSource.UserFolder => "Startup folder (you)",
        _ => "Startup folder (all users)",
    };

    public string Scope => Source is StartupSource.UserRun or StartupSource.UserFolder ? "Current user" : "All users";
}

/// <summary>
/// Enables and disables startup programs exactly like Task Manager does: through the StartupApproved
/// values, so nothing is deleted and every entry can be turned back on.
/// </summary>
public sealed class StartupService
{
    private const string RunKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string Run32Key = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved";

    private readonly IRegistry _registry;
    private readonly ILogger _log;
    private readonly string _userStartup;
    private readonly string _commonStartup;

    public StartupService(IRegistry registry, ILogger log, string? userStartupFolder = null, string? commonStartupFolder = null)
    {
        _registry = registry;
        _log = log;
        _userStartup = userStartupFolder ?? Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        _commonStartup = commonStartupFolder ?? Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup);
    }

    public IReadOnlyList<StartupEntry> List()
    {
        var list = new List<StartupEntry>();
        AddRun(list, RegHive.CurrentUser, RunKey, StartupSource.UserRun);
        AddRun(list, RegHive.LocalMachine, RunKey, StartupSource.MachineRun);
        AddRun(list, RegHive.LocalMachine, Run32Key, StartupSource.MachineRun32);
        AddFolder(list, _userStartup, StartupSource.UserFolder);
        AddFolder(list, _commonStartup, StartupSource.CommonFolder);
        return list.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public void SetEnabled(StartupEntry entry, bool enabled)
    {
        var (hive, sub) = Approval(entry.Source);
        var path = $@"{ApprovedKey}\{sub}";
        var before = _registry.GetValue(hive, path, entry.Name);
        var value = enabled ? EnabledBytes() : DisabledBytes(DateTime.UtcNow);
        _registry.SetValue(hive, path, entry.Name, RegValue.Binary(value));
        _log.Info($"STARTUP {(enabled ? "enable" : "disable")} \"{entry.Name}\" ({entry.Location}). BEFORE: {before?.Display() ?? "(not set)"} AFTER: {Convert.ToHexString(value)}");
    }

    /// <summary>12-byte StartupApproved value meaning "enabled".</summary>
    public static byte[] EnabledBytes() => new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };

    /// <summary>12-byte StartupApproved value meaning "disabled", with the time it was disabled.</summary>
    public static byte[] DisabledBytes(DateTime utc)
    {
        var bytes = new byte[12];
        bytes[0] = 3;
        BitConverter.GetBytes(utc.ToFileTimeUtc()).CopyTo(bytes, 4);
        return bytes;
    }

    /// <summary>An entry is disabled when the first byte of its StartupApproved value has bit 0 set (03, 07...).</summary>
    public static bool IsEnabled(RegValue? approved) =>
        approved?.Bytes is not { Length: > 0 } bytes || (bytes[0] & 1) == 0;

    private void AddRun(List<StartupEntry> list, RegHive hive, string key, StartupSource source)
    {
        var (approvedHive, sub) = Approval(source);
        foreach (var name in _registry.GetValueNames(hive, key).Where(n => n.Length > 0))
        {
            var command = _registry.GetValue(hive, key, name)?.Text;
            if (command is null)
            {
                continue;
            }

            list.Add(new StartupEntry(name, command, source, IsEnabled(_registry.GetValue(approvedHive, $@"{ApprovedKey}\{sub}", name))));
        }
    }

    private void AddFolder(List<StartupEntry> list, string folder, StartupSource source)
    {
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
        {
            return;
        }

        var (approvedHive, sub) = Approval(source);
        IEnumerable<string> files;
        try
        {
            files = Directory.EnumerateFiles(folder).Where(f => !string.Equals(Path.GetFileName(f), "desktop.ini", StringComparison.OrdinalIgnoreCase)).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Warn($"Startup folder {folder} could not be read: {ex.Message}");
            return;
        }

        foreach (var file in files)
        {
            var name = Path.GetFileName(file);
            list.Add(new StartupEntry(name, file, source, IsEnabled(_registry.GetValue(approvedHive, $@"{ApprovedKey}\{sub}", name))));
        }
    }

    private static (RegHive Hive, string Sub) Approval(StartupSource source) => source switch
    {
        StartupSource.UserRun => (RegHive.CurrentUser, "Run"),
        StartupSource.MachineRun => (RegHive.LocalMachine, "Run"),
        StartupSource.MachineRun32 => (RegHive.LocalMachine, "Run32"),
        StartupSource.UserFolder => (RegHive.CurrentUser, "StartupFolder"),
        _ => (RegHive.LocalMachine, "StartupFolder"),
    };
}
