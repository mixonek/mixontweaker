using System.Globalization;
using System.Text.RegularExpressions;

namespace MixonTweaks.Core.Platform.Windows;

/// <summary>Power plan access through powercfg.exe (output parsed by GUID / hex value, independent of the display language).</summary>
public sealed partial class PowercfgPowerManager : IPowerManager
{
    private readonly ICommandRunner _commands;

    public PowercfgPowerManager(ICommandRunner commands)
    {
        _commands = commands;
    }

    public async Task<IReadOnlyList<PowerScheme>> ListSchemesAsync(CancellationToken token)
    {
        var result = await RunAsync(token, "/list").ConfigureAwait(false);
        return ParseSchemes(result.StdOut);
    }

    public static IReadOnlyList<PowerScheme> ParseSchemes(string output)
    {
        var list = new List<PowerScheme>();
        foreach (var line in output.Split('\n'))
        {
            var match = SchemeRegex().Match(line);
            if (match.Success && Guid.TryParse(match.Groups[1].Value, out var id))
            {
                list.Add(new PowerScheme(id, match.Groups[2].Value.Trim(), line.TrimEnd().EndsWith('*')));
            }
        }

        return list;
    }

    public async Task<Guid?> GetActiveSchemeAsync(CancellationToken token)
    {
        var result = await RunAsync(token, "/getactivescheme").ConfigureAwait(false);
        var match = GuidRegex().Match(result.StdOut);
        return match.Success && Guid.TryParse(match.Value, out var id) ? id : null;
    }

    public async Task SetActiveSchemeAsync(Guid scheme, CancellationToken token) =>
        await RunCheckedAsync(token, "/setactive", G(scheme)).ConfigureAwait(false);

    public async Task DuplicateSchemeAsync(Guid source, Guid newId, string name, CancellationToken token)
    {
        await RunCheckedAsync(token, "-duplicatescheme", G(source), G(newId)).ConfigureAwait(false);
        await RunCheckedAsync(token, "/changename", G(newId), name.Replace("\"", string.Empty, StringComparison.Ordinal)).ConfigureAwait(false);
    }

    public async Task DeleteSchemeAsync(Guid scheme, CancellationToken token) =>
        await RunCheckedAsync(token, "/delete", G(scheme)).ConfigureAwait(false);

    public async Task<PowerValues> GetValueAsync(Guid scheme, Guid subgroup, Guid setting, CancellationToken token)
    {
        var result = await RunAsync(token, "/query", G(scheme), G(subgroup), G(setting)).ConfigureAwait(false);
        return result.ExitCode != 0 ? new PowerValues(null, null) : ParseQuery(result.StdOut);
    }

    /// <summary>The last two hex values of "powercfg /query" are the current AC and DC indexes.</summary>
    public static PowerValues ParseQuery(string output)
    {
        var values = HexRegex().Matches(output)
            .Select(m => uint.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture))
            .ToList();
        return values.Count < 2 ? new PowerValues(null, null) : new PowerValues(values[^2], values[^1]);
    }

    public async Task SetValueAsync(Guid scheme, Guid subgroup, Guid setting, bool ac, uint value, CancellationToken token) =>
        await RunCheckedAsync(token, ac ? "/setacvalueindex" : "/setdcvalueindex", G(scheme), G(subgroup), G(setting), value.ToString(CultureInfo.InvariantCulture)).ConfigureAwait(false);

    private static string G(Guid id) => id.ToString("D", CultureInfo.InvariantCulture);

    private Task<CommandResult> RunAsync(CancellationToken token, params string[] args) =>
        _commands.RunAsync(CommandSpec.System32("powercfg.exe", args) with { LogOutput = false, Timeout = TimeSpan.FromMinutes(1) }, token);

    private async Task RunCheckedAsync(CancellationToken token, params string[] args)
    {
        var result = await RunAsync(token, args).ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"powercfg {CommandSpec.JoinForDisplay(args)} failed with exit code {result.ExitCode}: {result.Combined.Trim()}");
        }
    }

    [GeneratedRegex(@"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\s+\((.*)\)")]
    private static partial Regex SchemeRegex();

    [GeneratedRegex(@"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex GuidRegex();

    [GeneratedRegex(@"0x([0-9a-fA-F]{8})")]
    private static partial Regex HexRegex();
}

/// <summary>The system hosts file.</summary>
public sealed class SystemHostsFile : IHostsFile
{
    public string Path { get; } = System.IO.Path.Combine(Environment.SystemDirectory, "drivers", "etc", "hosts");

    public string Read() => File.Exists(Path) ? File.ReadAllText(Path) : string.Empty;

    public void Write(string content)
    {
        var attributes = File.Exists(Path) ? File.GetAttributes(Path) : FileAttributes.Normal;
        var readOnly = attributes.HasFlag(FileAttributes.ReadOnly);
        if (readOnly)
        {
            File.SetAttributes(Path, attributes & ~FileAttributes.ReadOnly);
        }

        try
        {
            File.WriteAllText(Path, content, new System.Text.UTF8Encoding(false));
        }
        finally
        {
            if (readOnly)
            {
                File.SetAttributes(Path, attributes);
            }
        }
    }
}
