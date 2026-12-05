using System.Globalization;
using System.Text;
using MixonTweaks.Core.Logging;
using MixonTweaks.Core.Platform;

namespace MixonTweaks.Core.Services;

/// <summary>One line of system information.</summary>
public sealed record InfoItem(string Section, string Name, string Value);

/// <summary>Collects hardware and Windows information (read-only).</summary>
public interface ISystemInfoSource
{
    Task<IReadOnlyList<InfoItem>> CollectAsync(CancellationToken token);
}

/// <summary>System information export and power reports.</summary>
public sealed class SystemReports
{
    private readonly ICommandRunner _commands;
    private readonly ILogger _log;
    private readonly string _exports;

    public SystemReports(ICommandRunner commands, ILogger log, string exportsDirectory)
    {
        _commands = commands;
        _log = log;
        _exports = exportsDirectory;
    }

    /// <summary>Formats items as an aligned text report.</summary>
    public static string Format(IReadOnlyList<InfoItem> items, DateTime created)
    {
        var builder = new StringBuilder();
        builder.AppendLine("MixonTweaks system information");
        builder.AppendLine(CultureInfo.InvariantCulture, $"Created: {created:yyyy-MM-dd HH:mm:ss}");
        var width = items.Count == 0 ? 10 : items.Max(i => i.Name.Length) + 2;
        foreach (var section in items.GroupBy(i => i.Section))
        {
            builder.AppendLine();
            builder.AppendLine(CultureInfo.InvariantCulture, $"[{section.Key}]");
            foreach (var item in section)
            {
                builder.AppendLine(CultureInfo.InvariantCulture, $"{item.Name.PadRight(width)}{item.Value}");
            }
        }

        return builder.ToString();
    }

    public string Export(IReadOnlyList<InfoItem> items)
    {
        Directory.CreateDirectory(_exports);
        var now = DateTime.Now;
        var file = Path.Combine(_exports, $"system-info_{now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture)}.txt");
        File.WriteAllText(file, Format(items, now), new UTF8Encoding(true));
        _log.Info($"System information exported to {file}");
        return file;
    }

    public IReadOnlyList<MaintenanceOperation> PowerReports(bool hasBattery)
    {
        var list = new List<MaintenanceOperation>();
        if (hasBattery)
        {
            list.Add(Report("report.battery", "Battery report", "Battery capacity history, wear (design vs. full charge capacity), usage and estimated battery life.", ["/batteryreport", "/output"], "battery-report", TimeSpan.FromMinutes(2), ""));
            list.Add(Report("report.sleepstudy", "Sleep study", "Power drain during Modern Standby sessions over the last 3 days, with the components that used the most energy. Only works on Modern Standby devices.", ["/sleepstudy", "/output"], "sleep-study", TimeSpan.FromMinutes(2), ""));
        }

        list.Add(Report("report.energy", "Energy efficiency report", "Observes the system for 60 seconds and lists power problems (devices that prevent sleep, timer resolution, USB suspend...). Keep the PC idle while it runs.", ["/energy", "/duration", "60", "/output"], "energy-report", TimeSpan.FromMinutes(5), ""));
        return list;
    }

    private MaintenanceOperation Report(string id, string name, string description, string[] args, string prefix, TimeSpan timeout, string glyph) => new()
    {
        Id = id,
        Group = "Reports",
        Name = name,
        Description = description,
        Glyph = glyph,
        Duration = id == "report.energy" ? "about 1 minute" : "a few seconds",
        Run = async (output, token) =>
        {
            Directory.CreateDirectory(_exports);
            var file = Path.Combine(_exports, $"{prefix}_{DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture)}.html");
            var result = await _commands.RunAsync(CommandSpec.System32("powercfg.exe", [.. args, file]) with { OnOutput = output, Timeout = timeout }, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();

            // powercfg /energy returns a non-zero code when it finds problems but still writes the report.
            if (File.Exists(file))
            {
                return ToolResult.Ok($"{name} saved to {file}", false, file);
            }

            return ToolResult.Fail($"{name} could not be created (exit code {result.ExitCode}). {RepairService.LastMeaningfulLine(result.Combined)}".Trim());
        },
    };
}
