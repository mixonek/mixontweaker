using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MixonTweaks.Core.Engine;

namespace MixonTweaks.ViewModels;

/// <summary>A shortcut tile on the Home page.</summary>
public sealed record HomeTile(string Title, string Subtitle, string Glyph, PageViewModel Page);

public sealed partial class HomeViewModel : PageViewModel
{
    [ObservableProperty]
    private int _backupCount;

    public HomeViewModel(MainViewModel main)
        : base(main, "home", "Home", "", "Overview of this PC and quick actions.", string.Empty)
    {
        Main = main;
    }

    public MainViewModel Main { get; }

    public PageViewModel? PresetsPage => Main.Pages.OfType<PresetsViewModel>().FirstOrDefault();

    public string WindowsText => $"{Main.Services.Profile.WindowsName} {Main.Services.Profile.DisplayVersion}".Trim();

    public string BuildText => $"Build {Main.Services.Profile.Build}.{Main.Services.Profile.Ubr} · {Main.Services.Profile.EditionId}";

    public string DeviceText => Main.Services.Profile.HasBattery ? "Laptop / tablet (battery detected)" : "Desktop (no battery detected)";

    public int TotalTweaks => Main.AllItems.Count;

    public int AvailableTweaks => Main.AllItems.Count(i => i.IsAvailable);

    public string DataFolder => Main.Services.Folders.Root;

    public bool IsFallbackFolder => Main.Services.Folders.IsFallback;

    public string FallbackText => $"The folder next to MixonTweaks.exe is not writable ({Main.Services.Folders.FallbackReason}), so logs, backups and settings are kept in {Main.Services.Folders.Root}.";

    public IReadOnlyList<HomeTile> Tiles => Main.NavItems
        .Where(p => p is not HomeViewModel and not AboutViewModel)
        .Select(p => new HomeTile(p.Title, p.Subtitle, p.Glyph, p))
        .ToList();

    protected override Task LoadAsync()
    {
        RefreshBackups();
        return Task.CompletedTask;
    }

    public void RefreshBackups() => BackupCount = Main.Services.Backups.All.Count;

    [RelayCommand]
    private void Open(PageViewModel? page)
    {
        if (page is not null)
        {
            Main.Navigate(page);
        }
    }

    [RelayCommand]
    private Task CreateRestorePointAsync() => Main.RunAsync("Creating a restore point", async scope =>
    {
        scope.Report(null, "Creating a restore point (this can take a minute)");
        var (outcome, message) = await Main.Services.RestorePoints.CreateAsync("MixonTweaks: manual restore point", false, scope.Token).ConfigureAwait(true);
        if (outcome == RestorePointOutcome.ProtectionDisabled)
        {
            if (!Main.Dialogs.Confirm("Restore point", "System Protection is turned off. Turn it on for the system drive and create the restore point?", "Turn on and create"))
            {
                return;
            }

            (outcome, message) = await Main.Services.RestorePoints.CreateAsync("MixonTweaks: manual restore point", true, scope.Token).ConfigureAwait(true);
        }

        Main.Dialogs.Info("Restore point", outcome == RestorePointOutcome.Created ? "The restore point was created." : $"The restore point could not be created:\n{message}");
    });
}

public sealed partial class AboutViewModel : PageViewModel
{
    [ObservableProperty]
    private bool _createRestorePoint;

    [ObservableProperty]
    private bool _confirmHighRisk;

    [ObservableProperty]
    private bool _removeForAllUsers;

    [ObservableProperty]
    private bool _autoRestartExplorer;

    [ObservableProperty]
    private string _protectedAppsText = string.Empty;

    [ObservableProperty]
    private string? _savedText;

    public AboutViewModel(IShellHost host)
        : base(host, "about", "Settings & About", "", "Program settings, safety rules and license.", "Program")
    {
        LoadFromSettings();
    }

    public string DataFolder => Host.Services.Folders.Root;

    public string BuiltInProtected => string.Join(", ", ProtectedApps.Core);

    public string LicenseText => """
        MIT License

        Copyright (c) 2026 Mixon

        Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

        The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

        THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
        """;

    [RelayCommand]
    private void Save()
    {
        var settings = Host.Services.Settings;
        settings.CreateRestorePoint = CreateRestorePoint;
        settings.ConfirmHighRisk = ConfirmHighRisk;
        settings.AppxScope = RemoveForAllUsers ? Core.Platform.AppxRemovalScope.AllUsers : Core.Platform.AppxRemovalScope.CurrentUser;
        settings.AutoRestartExplorer = AutoRestartExplorer;
        settings.ExtraProtectedApps = ProtectedAppsText
            .Split(new[] { '\r', '\n', ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        try
        {
            settings.Save(Host.Services.Folders.Config);
            Host.Services.ApplySettingsToEngine();
            Host.Services.Log.Info($"Settings saved: restore point {settings.CreateRestorePoint}, confirm high risk {settings.ConfirmHighRisk}, app removal {settings.AppxScope}, auto restart Explorer {settings.AutoRestartExplorer}, {settings.ExtraProtectedApps.Count} extra protected app pattern(s).");
            SavedText = "Settings saved.";
            LoadFromSettings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Host.Services.Log.Error("Settings could not be saved", ex);
            SavedText = $"Settings could not be saved: {ex.Message}";
        }
    }

    [RelayCommand]
    private void Reload()
    {
        LoadFromSettings();
        SavedText = null;
    }

    private void LoadFromSettings()
    {
        var settings = Host.Services.Settings;
        CreateRestorePoint = settings.CreateRestorePoint;
        ConfirmHighRisk = settings.ConfirmHighRisk;
        RemoveForAllUsers = settings.AppxScope == Core.Platform.AppxRemovalScope.AllUsers;
        AutoRestartExplorer = settings.AutoRestartExplorer;
        ProtectedAppsText = string.Join(Environment.NewLine, settings.ExtraProtectedApps);
    }
}
