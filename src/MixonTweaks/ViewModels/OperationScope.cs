namespace MixonTweaks.ViewModels;

/// <summary>Handed to long-running work: cancellation, progress and live output.</summary>
public sealed class OperationScope
{
    private readonly Action<double?, string> _progress;
    private readonly Action<string> _output;

    public OperationScope(CancellationToken token, Action<double?, string> progress, Action<string> output)
    {
        Token = token;
        _progress = progress;
        _output = output;
    }

    public CancellationToken Token { get; }

    /// <summary>Reports progress in percent (null = indeterminate) with a status text.</summary>
    public void Report(double? percent, string text) => _progress(percent, text);

    /// <summary>Writes a live output line (shown in the log panel).</summary>
    public void Output(string line) => _output(line);
}

/// <summary>Services the main window offers to pages.</summary>
public interface IShellHost
{
    AppServices Services { get; }

    DialogService Dialogs { get; }

    bool IsBusy { get; }

    /// <summary>Runs work with the busy indicator, progress bar and Cancel button. Only one operation runs at a time.</summary>
    Task<bool> RunAsync(string title, Func<OperationScope, Task> work);

    /// <summary>Applies or reverts tweaks with confirmation, restore point and summary.</summary>
    Task ApplyTweaksAsync(IReadOnlyList<TweakItemViewModel> items, bool apply);

    void Navigate(PageViewModel page);

    void OpenPath(string path);
}
