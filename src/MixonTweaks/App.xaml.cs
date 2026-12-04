using System.Windows;
using System.Windows.Threading;
using MixonTweaks.Core;
using MixonTweaks.Core.Logging;
using MixonTweaks.Core.Platform.Windows;
using MixonTweaks.ViewModels;

namespace MixonTweaks;

/// <summary>Startup: administrator check, single instance, data folder, logging and global error handling.</summary>
public partial class App : Application
{
    private const string MutexName = @"Global\MixonTweaks.SingleInstance";

    private Mutex? _mutex;
    private FileLogger? _log;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        if (!Elevation.IsAdministrator())
        {
            if (!Elevation.TryRelaunchElevated(e.Args))
            {
                MessageBox.Show(
                    "MixonTweaks needs administrator rights to change system settings.\n\nStart it again and choose \"Yes\" in the User Account Control prompt.",
                    "MixonTweaks",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }

            Shutdown(0);
            return;
        }

        _mutex = new Mutex(true, MutexName, out var createdNew);
        if (!createdNew)
        {
            MessageBox.Show("MixonTweaks is already running.", "MixonTweaks", MessageBoxButton.OK, MessageBoxImage.Information);
            _mutex.Dispose();
            _mutex = null;
            Shutdown(0);
            return;
        }

        DataFolders folders;
        try
        {
            folders = DataFolders.Initialize(AppContext.BaseDirectory, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        }
        catch (IOException ex)
        {
            MessageBox.Show(ex.Message, "MixonTweaks", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        _log = new FileLogger(folders.Logs);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        _log.Info("MixonTweaks started.");
        _log.Info($"Executable: {Environment.ProcessPath}");
        _log.Info($"Data folder: {folders.Root}{(folders.IsFallback ? $" (fallback: {folders.FallbackReason})" : string.Empty)}");

        AppServices services;
        try
        {
            services = new AppServices(folders, _log);
        }
        catch (Exception ex)
        {
            _log.Error("Startup failed", ex);
            MessageBox.Show($"MixonTweaks could not start:\n{ex.Message}\n\nDetails are in {_log.FilePath}", "MixonTweaks", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        _log.Info($"System: {services.Profile.Describe()}");
        _log.Info($"Running as administrator: yes. Process: {(Environment.Is64BitProcess ? "64-bit" : "32-bit")}, .NET {Environment.Version}.");

        var model = new MainViewModel(services);
        var window = new MainWindow(model);
        MainWindow = window;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        window.Show();

        if (folders.IsFallback)
        {
            model.Dialogs.Info(
                "Data folder",
                $"The folder next to MixonTweaks.exe cannot be written to:\n{folders.FallbackReason}\n\nLogs, backups and settings are stored here instead:\n{folders.Root}");
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _log?.Info($"MixonTweaks closed (exit code {e.ApplicationExitCode}).");
        _log?.Dispose();
        if (_mutex is not null)
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // Not owned by this thread any more.
            }

            _mutex.Dispose();
        }

        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _log?.Error("Unhandled error in the user interface", e.Exception);
        e.Handled = true;
        try
        {
            MessageBox.Show(
                $"An unexpected error occurred:\n{e.Exception.Message}\n\nThe program keeps running. Details are in the log:\n{_log?.FilePath}",
                "MixonTweaks",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        catch (InvalidOperationException)
        {
            // The dispatcher is shutting down; the error is logged.
        }
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        _log?.Error($"Fatal error (terminating: {e.IsTerminating})", e.ExceptionObject as Exception);
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        _log?.Error("Unobserved background task error", e.Exception);
        e.SetObserved();
    }
}
