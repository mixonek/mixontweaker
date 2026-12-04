using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MixonTweaks.Views;

namespace MixonTweaks.ViewModels;

/// <summary>A button in a dialog.</summary>
public sealed record DialogButton(string Text, string Result, bool IsPrimary = false, bool IsCancel = false);

/// <summary>A titled group of lines shown in a dialog (e.g. one tweak and its changes).</summary>
public sealed record DialogSection(string Header, string? Note, IReadOnlyList<string> Lines);

public sealed partial class DialogViewModel : ObservableObject
{
    public DialogViewModel(string title, string message, IReadOnlyList<DialogSection> sections, IReadOnlyList<DialogButton> buttons)
    {
        Title = title;
        Message = message;
        Sections = sections;
        Buttons = buttons;
    }

    public string Title { get; }

    public string Message { get; }

    public IReadOnlyList<DialogSection> Sections { get; }

    public bool HasSections => Sections.Count > 0;

    public IReadOnlyList<DialogButton> Buttons { get; }

    public string? Result { get; private set; }

    public event Action? CloseRequested;

    [RelayCommand]
    private void Choose(DialogButton? button)
    {
        Result = button?.Result;
        CloseRequested?.Invoke();
    }
}

/// <summary>Shows the monochrome dialogs (confirmation, information, summary).</summary>
public sealed class DialogService
{
    public const string Ok = "ok";
    public const string Cancel = "cancel";

    /// <summary>Shows a dialog and returns the result id of the chosen button (or "cancel" when closed).</summary>
    public string Show(string title, string message, IReadOnlyList<DialogSection>? sections, params DialogButton[] buttons)
    {
        var model = new DialogViewModel(title, message, sections ?? Array.Empty<DialogSection>(), buttons.Length == 0 ? new[] { new DialogButton("OK", Ok, true) } : buttons);
        var owner = Application.Current?.MainWindow;
        var window = new DialogWindow { DataContext = model };
        if (owner is not null && owner.IsLoaded && !ReferenceEquals(owner, window))
        {
            window.Owner = owner;
            window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        model.CloseRequested += window.Close;
        window.ShowDialog();
        return model.Result ?? buttons.FirstOrDefault(b => b.IsCancel)?.Result ?? Cancel;
    }

    public void Info(string title, string message, IReadOnlyList<DialogSection>? sections = null) =>
        Show(title, message, sections, new DialogButton("OK", Ok, true, true));

    public bool Confirm(string title, string message, string confirmText, IReadOnlyList<DialogSection>? sections = null) =>
        Show(title, message, sections, new DialogButton(confirmText, Ok, true), new DialogButton("Cancel", Cancel, false, true)) == Ok;
}
