using System.Windows;
using System.Windows.Input;

namespace MixonTweaks.Views;

/// <summary>Borderless monochrome dialog. The content comes from <see cref="ViewModels.DialogViewModel"/>.</summary>
public partial class DialogWindow : Window
{
    public DialogWindow()
    {
        InitializeComponent();
        MouseLeftButtonDown += OnDrag;
    }

    private void OnDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }
}
