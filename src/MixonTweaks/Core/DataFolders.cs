namespace MixonTweaks.Core;

/// <summary>
/// The MixonTweaksFiles folder and its sub folders. Everything the program writes goes here.
/// </summary>
public sealed class DataFolders
{
    public const string FolderName = "MixonTweaksFiles";

    private DataFolders(string root, bool isFallback, string? fallbackReason)
    {
        Root = root;
        IsFallback = isFallback;
        FallbackReason = fallbackReason;
        Logs = Path.Combine(root, "Logs");
        Backups = Path.Combine(root, "Backups");
        Config = Path.Combine(root, "Config");
        Exports = Path.Combine(root, "Exports");
    }

    public string Root { get; }

    public string Logs { get; }

    public string Backups { get; }

    public string Config { get; }

    public string Exports { get; }

    /// <summary>True when the folder next to the exe was not writable and the LocalAppData copy is used.</summary>
    public bool IsFallback { get; }

    /// <summary>Why the folder next to the exe could not be used (only set when <see cref="IsFallback"/>).</summary>
    public string? FallbackReason { get; }

    /// <summary>
    /// Creates MixonTweaksFiles next to the exe. When that location is not writable the folder is
    /// created under %LOCALAPPDATA%\MixonTweaks instead.
    /// </summary>
    public static DataFolders Initialize(string exeDirectory, string localAppData)
    {
        var primary = Path.Combine(exeDirectory, FolderName);
        var reason = TryPrepare(primary);
        if (reason is null)
        {
            return new DataFolders(primary, false, null);
        }

        var fallback = Path.Combine(localAppData, "MixonTweaks", FolderName);
        var fallbackProblem = TryPrepare(fallback);
        if (fallbackProblem is not null)
        {
            throw new IOException(
                $"MixonTweaks could not create its data folder.{Environment.NewLine}" +
                $"Next to the program: {reason}{Environment.NewLine}In LocalAppData: {fallbackProblem}");
        }

        return new DataFolders(fallback, true, reason);
    }

    /// <summary>Creates the folder tree and checks that it is writable. Returns an error text or null.</summary>
    private static string? TryPrepare(string root)
    {
        try
        {
            Directory.CreateDirectory(root);
            foreach (var sub in new[] { "Logs", "Backups", "Config", "Exports" })
            {
                Directory.CreateDirectory(Path.Combine(root, sub));
            }

            var probe = Path.Combine(root, $".write-test-{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return ex.Message;
        }
    }
}
