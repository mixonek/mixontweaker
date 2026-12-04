namespace MixonTweaks.Core.Services;

/// <summary>Outcome of a maintenance operation (repair, network command, report...).</summary>
public sealed record ToolResult(bool Success, string Summary, bool NeedsReboot = false, string? OutputPath = null)
{
    public static ToolResult Ok(string summary, bool reboot = false, string? path = null) => new(true, summary, reboot, path);

    public static ToolResult Fail(string summary) => new(false, summary);
}

/// <summary>A one-shot action shown as a button with live output (it is not a toggle, so it has no revert).</summary>
public sealed class MaintenanceOperation
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public required string Description { get; init; }

    public required string Group { get; init; }

    /// <summary>Segoe Fluent Icons / MDL2 glyph.</summary>
    public string Glyph { get; init; } = "\uE90F";

    /// <summary>Typical duration shown to the user, e.g. "5–20 minutes".</summary>
    public string? Duration { get; init; }

    /// <summary>Text shown in a confirmation dialog before running (null = no confirmation).</summary>
    public string? Confirmation { get; init; }

    public required Func<Action<string>, CancellationToken, Task<ToolResult>> Run { get; init; }
}
