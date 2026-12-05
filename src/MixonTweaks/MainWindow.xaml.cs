using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MixonTweaks.ViewModels;

namespace MixonTweaks;

/// <summary>The main window. Layout is in XAML; this file only handles window chrome, shortcuts and the log panel animation.</summary>
public partial class MainWindow : Window
{
    private readonly MainViewModel _model;
    private bool _closeConfirmed;

    public MainWindow(MainViewModel model)
    {
        InitializeComponent();
        _model = model;
        DataContext = model;
        Loaded += OnLoaded;
        StateChanged += (_, _) => UpdateMaximizedState();
        Closing += OnClosing;
        Closed += (_, _) => _model.Shutdown();
        PreviewKeyDown += OnPreviewKeyDown;
        _model.PropertyChanged += OnModelPropertyChanged;
        _model.LogAppended += OnLogAppended;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        UpdateMaximizedState();
        try
        {
            await _model.InitializeAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _model.Services.Log.Error("Initial status check failed", ex);
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_closeConfirmed || !_model.IsBusy)
        {
            return;
        }

        e.Cancel = true;
        if (_model.Dialogs.Confirm("Close MixonTweaks", $"\"{_model.BusyTitle}\" is still running. Cancel it and close? Steps already done are rolled back where possible.", "Cancel and close"))
        {
            _model.CancelCommand.Execute(null);
            _closeConfirmed = true;
            WaitAndClose();
        }
    }

    /// <summary>Closes the window once the cancelled operation has finished its roll back (at most 30 seconds).</summary>
    private void WaitAndClose()
    {
        var until = DateTime.UtcNow.AddSeconds(30);
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        timer.Tick += (_, _) =>
        {
            if (!_model.IsBusy || DateTime.UtcNow >= until)
            {
                timer.Stop();
                Close();
            }
        };
        timer.Start();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && _model.IsSearching && !e.Handled)
        {
            _model.SearchText = string.Empty;
            e.Handled = true;
        }
    }

    private void OnModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsLogOpen))
        {
            AnimateLog(_model.IsLogOpen);
        }
    }

    private void AnimateLog(bool open)
    {
        var width = LogPanel.Width;
        var animation = new DoubleAnimation
        {
            To = open ? 0 : width,
            Duration = TimeSpan.FromMilliseconds(200),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        if (open)
        {
            LogPanel.Visibility = Visibility.Visible;
            ScrollLogToEnd();
        }
        else
        {
            animation.Completed += (_, _) =>
            {
                if (!_model.IsLogOpen)
                {
                    LogPanel.Visibility = Visibility.Collapsed;
                }
            };
        }

        LogShift.BeginAnimation(TranslateTransform.XProperty, animation);
    }

    private void OnLogAppended()
    {
        if (_model.IsLogOpen)
        {
            ScrollLogToEnd();
        }
    }

    private void ScrollLogToEnd()
    {
        if (LogList.Items.Count > 0)
        {
            LogList.ScrollIntoView(LogList.Items[^1]);
        }
    }

    private void UpdateMaximizedState()
    {
        if (WindowState == WindowState.Maximized)
        {
            // A maximized borderless window extends past the screen edges by the resize border.
            var frame = SystemParameters.WindowResizeBorderThickness;
            Root.Margin = new Thickness(frame.Left + 1, frame.Top + 1, frame.Right + 1, frame.Bottom + 1);
            Root.BorderThickness = new Thickness(0);
            MaximizeButton.Content = "";
            MaximizeButton.ToolTip = "Restore";
        }
        else
        {
            Root.Margin = new Thickness(0);
            Root.BorderThickness = new Thickness(1);
            MaximizeButton.Content = "";
            MaximizeButton.ToolTip = "Maximize";
        }
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
