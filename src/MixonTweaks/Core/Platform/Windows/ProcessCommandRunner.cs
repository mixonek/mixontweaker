using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using MixonTweaks.Core.Logging;

namespace MixonTweaks.Core.Platform.Windows;

/// <summary>
/// Runs processes without a window, captures stdout/stderr, streams lines to a live output callback,
/// supports cancellation (kills the whole process tree) and logs every command with its exit code.
/// </summary>
public sealed partial class ProcessCommandRunner : ICommandRunner
{
    private const int MaxLoggedLines = 80;
    private readonly ILogger _log;

    static ProcessCommandRunner()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public ProcessCommandRunner(ILogger log)
    {
        _log = log;
    }

    public async Task<CommandResult> RunAsync(CommandSpec spec, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var encoding = spec.OutputEncoding ?? OemEncoding();
        var start = new ProcessStartInfo(spec.FileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = encoding,
            StandardErrorEncoding = encoding,
            WorkingDirectory = Environment.SystemDirectory,
        };

        foreach (var argument in spec.Arguments)
        {
            start.ArgumentList.Add(argument);
        }

        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        var filter = new OutputFilter();
        using var process = new Process { StartInfo = start };
        process.OutputDataReceived += (_, e) => OnLine(e.Data, stdout);
        process.ErrorDataReceived += (_, e) => OnLine(e.Data, stderr);

        _log.Info($"RUN: {spec.Describe()}");
        var watch = Stopwatch.StartNew();
        try
        {
            process.Start();
        }
        catch (Win32Exception ex)
        {
            _log.Error($"EXIT: could not start {spec.FileName}: {ex.Message}");
            return new CommandResult(-1, string.Empty, ex.Message, false, false, watch.Elapsed);
        }

        process.StandardInput.Close();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var timeout = new CancellationTokenSource(spec.EffectiveTimeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, timeout.Token);
        var cancelled = false;
        var timedOut = false;
        try
        {
            await process.WaitForExitAsync(linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            cancelled = token.IsCancellationRequested;
            timedOut = !cancelled;
            try
            {
                process.Kill(true);
            }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
            {
                // The process already exited.
            }

            using var grace = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try
            {
                await process.WaitForExitAsync(grace.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                _log.Warn($"Process {spec.FileName} did not exit after being stopped.");
            }
        }

        watch.Stop();
        var exitCode = cancelled || timedOut || !process.HasExited ? -1 : process.ExitCode;
        string outText;
        string errText;
        lock (stdout)
        {
            outText = stdout.ToString();
        }

        lock (stderr)
        {
            errText = stderr.ToString();
        }

        if (spec.LogOutput)
        {
            LogTail("output", outText);
            LogTail("errors", errText);
        }

        var state = cancelled ? " (cancelled)" : timedOut ? " (timed out)" : string.Empty;
        var message = $"EXIT {exitCode}{state} after {watch.Elapsed.TotalSeconds:0.0}s: {spec.Describe()}";
        if (exitCode == 0)
        {
            _log.Info(message);
        }
        else
        {
            _log.Warn(message);
        }

        return new CommandResult(exitCode, outText, errText, cancelled, timedOut, watch.Elapsed);

        void OnLine(string? data, StringBuilder target)
        {
            if (data is null)
            {
                return;
            }

            var line = data.Replace("\0", string.Empty, StringComparison.Ordinal).TrimEnd();
            lock (target)
            {
                target.AppendLine(line);
            }

            string? visible;
            lock (filter)
            {
                visible = filter.Clean(line);
            }

            if (visible is not null)
            {
                spec.OnOutput?.Invoke(visible);
            }
        }
    }

    private void LogTail(string label, string text)
    {
        var filter = new OutputFilter();
        var lines = text.Split('\n').Select(l => filter.Clean(l.TrimEnd('\r'))).OfType<string>().ToList();
        if (lines.Count == 0)
        {
            return;
        }

        var shown = lines.Count > MaxLoggedLines ? lines.Skip(lines.Count - MaxLoggedLines).ToList() : lines;
        var prefix = lines.Count > MaxLoggedLines ? $"(last {MaxLoggedLines} of {lines.Count} lines) " : string.Empty;
        _log.Info($"  {label} {prefix}:{Environment.NewLine}    {string.Join(Environment.NewLine + "    ", shown)}");
    }

    private static Encoding OemEncoding()
    {
        try
        {
            return Encoding.GetEncoding((int)NativeMethods.GetOEMCP());
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or DllNotFoundException or EntryPointNotFoundException)
        {
            return Encoding.UTF8;
        }
    }

    /// <summary>Removes progress bar / spinner noise from command output.</summary>
    public sealed partial class OutputFilter
    {
        private int _lastPercent = -1;

        public string? Clean(string line)
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0)
            {
                return null;
            }

            if (trimmed.Length <= 2 && trimmed.All(c => c is '-' or '\\' or '|' or '/'))
            {
                return null;
            }

            if (trimmed.Contains('█') || trimmed.Contains('▒'))
            {
                return null;
            }

            var match = PercentRegex().Match(trimmed);
            if (trimmed.StartsWith('[') && match.Success)
            {
                var percent = (int)double.Parse(match.Groups[1].Value.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture);
                var bucket = percent / 10 * 10;
                if (bucket == _lastPercent)
                {
                    return null;
                }

                _lastPercent = bucket;
                return $"Progress: {bucket}%";
            }

            return trimmed;
        }

        [GeneratedRegex(@"(\d{1,3}(?:[.,]\d)?)%")]
        private static partial Regex PercentRegex();
    }

    private static class NativeMethods
    {
        [DllImport("kernel32.dll")]
        public static extern uint GetOEMCP();
    }
}
