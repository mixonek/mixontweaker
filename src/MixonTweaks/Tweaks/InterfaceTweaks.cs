using MixonTweaks.Core.Engine;
using MixonTweaks.Core.Platform;
using static MixonTweaks.Tweaks.PresetTags;

namespace MixonTweaks.Tweaks;

/// <summary>Taskbar, Start, File Explorer, context menu, desktop and input settings.</summary>
public sealed class InterfaceTweaks : CatalogSection
{
    private const string Blocked = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked";
    private const string NewStartPanel = @"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel";
    private const string Features = @"SYSTEM\CurrentControlSet\Control\FeatureManagement\Overrides\8";
    private const string Accessibility = @"Control Panel\Accessibility";
    private const string Start = @"Software\Microsoft\Windows\CurrentVersion\Start";

    protected override TweakCategory Category => TweakCategory.Interface;

    protected override void Define()
    {
        Taskbar();
        StartMenu();
        Explorer();
        ContextMenu();
        Desktop();
        Input();
        Boot();
    }

    private void Taskbar()
    {
        Group("Taskbar");

        T("ui.taskbar-left", "Align taskbar icons to the left",
                "Moves the Windows 11 taskbar icons and Start button to the left like Windows 10.")
            .Cu(Paths.Advanced, "TaskbarAl", 0, 1)
            .Win11().Explorer();

        T("ui.taskbar-search-hide", "Taskbar search: hidden", "Hides the search box/icon from the taskbar. Search still opens with the Windows key and typing.")
            .Cu(Paths.Search, "SearchboxTaskbarMode", 0).Exclusive("taskbar-search").Explorer();
        T("ui.taskbar-search-icon", "Taskbar search: icon only", "Shows only a search icon on the taskbar.")
            .Cu(Paths.Search, "SearchboxTaskbarMode", 1).Exclusive("taskbar-search").Explorer();
        T("ui.taskbar-search-box", "Taskbar search: search box", "Shows the full search box on the taskbar.")
            .Cu(Paths.Search, "SearchboxTaskbarMode", 2).Exclusive("taskbar-search").Explorer();
        T("ui.taskbar-search-icon-label", "Taskbar search: icon and label", "Shows a search icon with a \"Search\" label (Windows 11 23H2 and newer).")
            .Cu(Paths.Search, "SearchboxTaskbarMode", 3).Exclusive("taskbar-search").Win11(22631).Explorer();

        T("ui.taskbar-taskview-hide", "Hide the Task View button",
                "Removes the Task View button. Win+Tab still opens Task View.")
            .Cu(Paths.Advanced, "ShowTaskViewButton", 0, 1)
            .Explorer().Tags(Standard);

        T("ui.taskbar-chat-hide", "Hide Chat / Meet Now",
                "Removes the Chat (Teams) button on Windows 11 and the Meet Now icon on Windows 10.")
            .Cu(Paths.Advanced, "TaskbarMn", 0, 1, min: 22000)
            .Cu(Paths.ExplorerPolicyCv, "HideSCAMeetNow", 1)
            .Explorer().Tags(Standard, Debloat);

        T("ui.taskbar-end-task", "\"End task\" in the taskbar right-click menu",
                "Adds End task to the right-click menu of taskbar buttons, which force-closes a frozen app.")
            .Cu(Paths.Advanced + @"\TaskbarDeveloperSettings", "TaskbarEndTask", 1)
            .Win11(22631).Explorer().Recommended().Tags(Standard, Gaming);

        T("ui.taskbar-last-active-click", "Clicking a grouped app opens its last window",
                "Clicking a taskbar button with several windows opens the last active window instead of showing thumbnails.")
            .Cu(Paths.Advanced, "LastActiveClick", 1)
            .Explorer();

        T("ui.taskbar-combine-always", "Combine taskbar buttons: always", "Always combines windows of the same app and hides labels (Windows default).")
            .Cu(Paths.Advanced, "TaskbarGlomLevel", 0).Exclusive("taskbar-combine").Explorer();
        T("ui.taskbar-combine-when-full", "Combine taskbar buttons: when the taskbar is full", "Shows each window with a label until the taskbar is full.")
            .Cu(Paths.Advanced, "TaskbarGlomLevel", 1).Exclusive("taskbar-combine").Explorer();
        T("ui.taskbar-combine-never", "Combine taskbar buttons: never", "Shows every window as its own button with a label.")
            .Cu(Paths.Advanced, "TaskbarGlomLevel", 2).Exclusive("taskbar-combine").Explorer();

        T("ui.taskbar-mm-combine-always", "Other displays – combine buttons: always", "Combining on taskbars of additional monitors: always.")
            .Cu(Paths.Advanced, "MMTaskbarGlomLevel", 0).Exclusive("taskbar-mm-combine").Explorer();
        T("ui.taskbar-mm-combine-when-full", "Other displays – combine buttons: when full", "Combining on taskbars of additional monitors: when the taskbar is full.")
            .Cu(Paths.Advanced, "MMTaskbarGlomLevel", 1).Exclusive("taskbar-mm-combine").Explorer();
        T("ui.taskbar-mm-combine-never", "Other displays – combine buttons: never", "Combining on taskbars of additional monitors: never.")
            .Cu(Paths.Advanced, "MMTaskbarGlomLevel", 2).Exclusive("taskbar-mm-combine").Explorer();

        T("ui.taskbar-mm-all", "Multiple displays: show apps on all taskbars", "Every taskbar shows all open apps.")
            .Cu(Paths.Advanced, "MMTaskbarMode", 0).Exclusive("taskbar-mm-mode").Explorer();
        T("ui.taskbar-mm-main-active", "Multiple displays: main taskbar + where the window is open", "The main taskbar shows all apps; other taskbars only show their own windows.")
            .Cu(Paths.Advanced, "MMTaskbarMode", 1).Exclusive("taskbar-mm-mode").Explorer();
        T("ui.taskbar-mm-active", "Multiple displays: only where the window is open", "Each taskbar only shows the windows on its own monitor.")
            .Cu(Paths.Advanced, "MMTaskbarMode", 2).Exclusive("taskbar-mm-mode").Explorer();

        T("ui.taskbar-seconds", "Show seconds in the taskbar clock",
                "Adds seconds to the clock (uses slightly more power).")
            .Cu(Paths.Advanced, "ShowSecondsInSystemClock", 1, 0)
            .Explorer();

        T("ui.taskbar-small-icons", "Small taskbar buttons (Windows 10)",
                "Uses small taskbar buttons on Windows 10.")
            .Cu(Paths.Advanced, "TaskbarSmallIcons", 1, 0)
            .Win10Only().Explorer();

        T("ui.taskbar-people-hide", "Hide People on the taskbar (Windows 10)",
                "Removes the People button from the Windows 10 taskbar.")
            .Cu(Paths.Advanced + @"\People", "PeopleBand", 0, 1)
            .Win10Only().Explorer().Tags(Standard);

        T("ui.notifications-off", "App notifications (toasts)",
                "Turns off notification banners and sounds for all apps. Alarms and reminders are also silenced.")
            .Cu(@"Software\Microsoft\Windows\CurrentVersion\PushNotifications", "ToastEnabled", 0, 1)
            .Medium();

        T("ui.notification-center-off", "Notification center and calendar flyout",
                "Policy: removes the notification center (and on Windows 11 the calendar flyout) from the taskbar.")
            .Cu(Paths.ExplorerPolicy, "DisableNotificationCenter", 1)
            .Medium().SignOut();
    }

    private void StartMenu()
    {
        Group("Start & search");

        T("ui.start-previous-layout", "Previous Start menu layout",
                "Turns off the redesigned Start menu feature flag (feature 3036241548) on Windows 11 24H2/25H2, bringing back the previous layout with separate pinned and All apps pages. Windows updates can change feature flags.")
            .Lm(Features + @"\3036241548", "EnabledState", 1)
            .Win11(26100).Medium().Reboot();

        T("ui.start-webview-off", "Start menu web content (WebView2)",
                "Turns off the feature flag (1694661260) that loads Start menu parts (account and recommendations) through WebView2 on Windows 11 24H2 and newer.")
            .Lm(Features + @"\1694661260", "EnabledState", 1)
            .Win11(26100).Medium().Reboot();

        T("ui.start-more-pins", "Start layout: more pins", "Shows more pinned apps and fewer recommendations.")
            .Cu(Paths.Advanced, "Start_Layout", 1, 0).Exclusive("start-layout").Win11(22621).Explorer();
        T("ui.start-more-recommendations", "Start layout: more recommendations", "Shows more recommendations and fewer pins.")
            .Cu(Paths.Advanced, "Start_Layout", 2, 0).Exclusive("start-layout").Win11(22621).Explorer();

        T("ui.start-recent-files-off", "Recent files in Start and Jump Lists",
                "Start, Jump Lists and File Explorer no longer show recently opened files.")
            .Cu(Paths.Advanced, "Start_TrackDocs", 0, 1)
            .Tags(Privacy);

        T("ui.start-hide-recommended", "Remove the Recommended section (policy)",
                "Policy that removes the Recommended section from Start. Windows honors it on Education and Enterprise editions.")
            .Cu(Paths.ExplorerPolicy, "HideRecommendedSection", 1)
            .Lm(@"SOFTWARE\Policies\Microsoft\Windows\Explorer", "HideRecommendedSection", 1)
            .Win11().EnterpriseOnly().Explorer();

        T("ui.start-hide-all-apps", "Remove All apps from Start",
                "Removes the All apps list from Start. Apps can still be found by typing their name.")
            .Cu(Paths.ExplorerPolicyCv, "NoStartMenuMorePrograms", 1)
            .Exclusive("start-all-apps").Medium().SignOut();

        T("ui.start-allapps-category", "All apps view: categories", "All apps in Start grouped into categories (new Start on Windows 11 24H2/25H2).")
            .Cu(Start, "AllAppsViewMode", 0).Exclusive("start-all-apps").Win11(26100).Explorer();
        T("ui.start-allapps-grid", "All apps view: grid", "All apps in Start shown as a grid.")
            .Cu(Start, "AllAppsViewMode", 1).Exclusive("start-all-apps").Win11(26100).Explorer();
        T("ui.start-allapps-list", "All apps view: list", "All apps in Start shown as an alphabetical list.")
            .Cu(Start, "AllAppsViewMode", 2).Exclusive("start-all-apps").Win11(26100).Explorer();

        T("ui.start-phone-link-off", "Phone Link panel in Start",
                "Removes the mobile device (Phone Link) companion panel next to Start.")
            .Cu(Start + @"\Companions\Microsoft.YourPhone_8wekyb3d8bbwe", "IsEnabled", 0)
            .Win11(26100).Explorer().Tags(Standard, Debloat);

        T("ui.search-web-off", "Bing web results in Start search",
                "Policy: Start / taskbar search only searches this PC and no longer sends what you type to Bing.")
            .Cu(Paths.ExplorerPolicy, "DisableSearchBoxSuggestions", 1)
            .Cu(Paths.Search, "BingSearchEnabled", 0, 1, max: 21999)
            .Explorer().Recommended().Tags(Standard, Gaming, Battery, Privacy, Debloat);

        T("ui.store-search-results-off", "Microsoft Store results in Start search",
                "Denies write access to the Store's local search database so Start search stops showing Store app suggestions.")
            .Action(SpecialActions.StoreSearchResults())
            .Tags(Privacy, Debloat);

        T("ui.settings-home-hide", "Hide the Settings Home page",
                "Hides the Home page in Settings (with its account and Microsoft 365 promotions). Settings opens on System instead.")
            .LmSz(Paths.ExplorerPolicyCv.Replace("Software", "SOFTWARE", StringComparison.Ordinal), "SettingsPageVisibility", "hide:home")
            .Win11(22631).Tags(Debloat);
    }

    private void Explorer()
    {
        Group("File Explorer");

        T("ui.explorer-launch-thispc", "Open File Explorer to This PC", "File Explorer opens on This PC.")
            .Cu(Paths.Advanced, "LaunchTo", 1).Exclusive("explorer-launch").Explorer();
        T("ui.explorer-launch-home", "Open File Explorer to Home / Quick access", "File Explorer opens on Home (Windows 11) or Quick access (Windows 10). Windows default.")
            .Cu(Paths.Advanced, "LaunchTo", 2).Exclusive("explorer-launch").Explorer();
        T("ui.explorer-launch-downloads", "Open File Explorer to Downloads", "File Explorer opens on your Downloads folder.")
            .Cu(Paths.Advanced, "LaunchTo", 3).Exclusive("explorer-launch").Win11(22621).Explorer();
        T("ui.explorer-launch-onedrive", "Open File Explorer to OneDrive", "File Explorer opens on your OneDrive folder.")
            .Cu(Paths.Advanced, "LaunchTo", 4).Exclusive("explorer-launch").Win11(22621).Explorer();

        T("ui.explorer-show-extensions", "Show file extensions",
                "Shows extensions such as .exe and .pdf for known file types, which makes disguised files (invoice.pdf.exe) easy to spot.")
            .Cu(Paths.Advanced, "HideFileExt", 0, 1)
            .Explorer().Recommended().Tags(Standard, Gaming, Privacy);

        T("ui.explorer-show-hidden", "Show hidden files and folders",
                "Shows hidden files and folders. Protected operating system files stay hidden.")
            .Cu(Paths.Advanced, "Hidden", 1, 2)
            .Explorer();

        T("ui.explorer-hide-home", "Hide Home in the navigation pane",
                "Removes Home from the File Explorer navigation pane and opens File Explorer on This PC.")
            .Cu(Paths.ClsidCu + @"\{f874310e-b6b7-47dc-bc84-b9e6b38f5903}", "System.IsPinnedToNameSpaceTree", 0)
            .Cu(Paths.Advanced, "LaunchTo", 1)
            .Win11().Explorer();

        T("ui.explorer-hide-gallery", "Hide Gallery in the navigation pane",
                "Removes Gallery from the File Explorer navigation pane.")
            .Cu(Paths.ClsidCu + @"\{e88865ea-0e1c-4e20-9aa6-edcd0212c87c}", "System.IsPinnedToNameSpaceTree", 0)
            .Win11(22621).Explorer();

        T("ui.explorer-hide-onedrive", "Hide OneDrive in the navigation pane",
                "Removes the OneDrive entry from the File Explorer navigation pane. OneDrive keeps syncing.")
            .Cu(Paths.ClsidCu + @"\{018D5C66-4533-4307-9B53-224DE2ED1FE6}", "System.IsPinnedToNameSpaceTree", 0)
            .Explorer();

        T("ui.explorer-hide-duplicate-drives", "Hide duplicate removable drives",
                "Removable drives no longer appear twice (under This PC and as their own entry) in the navigation pane.")
            .DelKey(RegHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Desktop\NameSpace\DelegateFolders\{F5FB2C77-0E2F-4A16-A381-3E560C68BC83}")
            .DelKey(RegHive.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Explorer\Desktop\NameSpace\DelegateFolders\{F5FB2C77-0E2F-4A16-A381-3E560C68BC83}")
            .Explorer();

        T("ui.explorer-hide-3d-objects", "Hide 3D Objects from This PC",
                "Removes the 3D Objects folder from This PC (Windows 10). The folder on disk is not deleted.")
            .DelKey(RegHive.LocalMachine, Paths.MyComputerNs + @"\{0DB7E03F-FC29-4DC6-9020-FF41B59E513A}")
            .DelKey(RegHive.LocalMachine, Paths.MyComputerNs.Replace(@"SOFTWARE\", @"SOFTWARE\WOW6432Node\", StringComparison.Ordinal) + @"\{0DB7E03F-FC29-4DC6-9020-FF41B59E513A}")
            .Win10Only().Explorer().Tags(Standard);

        T("ui.explorer-hide-music", "Hide Music from This PC",
                "Removes the Music folder from This PC (Windows 10). The folder on disk is not deleted.")
            .DelKey(RegHive.LocalMachine, Paths.MyComputerNs + @"\{3dfdf296-dbec-4fb4-81d1-6a3438bcf4de}")
            .DelKey(RegHive.LocalMachine, Paths.MyComputerNs.Replace(@"SOFTWARE\", @"SOFTWARE\WOW6432Node\", StringComparison.Ordinal) + @"\{3dfdf296-dbec-4fb4-81d1-6a3438bcf4de}")
            .Win10Only().Explorer();

        var folders = T("ui.explorer-add-all-folders", "Show user folders under This PC",
                "Shows Desktop, Documents, Downloads, Music, Pictures and Videos under This PC in the navigation pane (Windows 11 hides them).")
            .Win11().Explorer();
        foreach (var guid in new[]
                 {
                     "{B4BFCC3A-DB2C-424C-B029-7FE99A87C641}", "{d3162b92-9365-467a-956b-92703aca08af}", "{088e3905-0323-4b02-9826-5d99428e115f}",
                     "{3dfdf296-dbec-4fb4-81d1-6a3438bcf4de}", "{24ad3ad4-a569-4530-98e1-ab02f9417aa8}", "{f86fa3ab-70d2-4fc7-9c99-fcbf05467f3a}",
                 })
        {
            folders.DelValue(RegHive.LocalMachine, $@"{Paths.MyComputerNs}\{guid}", "HideIfEnabled");
            folders.Reg(RegHive.LocalMachine, $@"{Paths.MyComputerNs}\{guid}", "HiddenByDefault", RegValue.DWord(0), requireKey: true);
        }

        T("ui.folder-discovery-off", "Automatic folder type discovery",
                "Stops File Explorer from guessing a folder type (Pictures, Music...) from its contents, which makes large folders open much faster. Saved folder views are reset once.")
            .DelKey(RegHive.CurrentUser, @"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\BagMRU", countsForStatus: false)
            .DelKey(RegHive.CurrentUser, @"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\Bags", countsForStatus: false)
            .CuSz(@"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\Bags\AllFolders\Shell", "FolderType", "NotSpecified")
            .Explorer().Tags(Gaming);

        T("ui.explorer-compact", "Compact view",
                "Reduces the spacing between items in File Explorer (Windows 11).")
            .Cu(Paths.Advanced, "UseCompactMode", 1, 0)
            .Win11().Explorer();

        T("ui.explorer-full-path", "Full path in the title bar",
                "Shows the full folder path in the File Explorer title/tab.")
            .Cu(Paths.Explorer + @"\CabinetState", "FullPath", 1, 0)
            .Explorer();

        T("ui.explorer-no-recent", "Recent and frequent items in Home / Quick access",
                "File Explorer no longer shows recently used files and frequently used folders.")
            .Cu(Paths.Explorer, "ShowRecent", 0, 1)
            .Cu(Paths.Explorer, "ShowFrequent", 0, 1)
            .Explorer().Tags(Privacy);

        T("ui.drive-letters-first", "Drive letters before drive names", "Shows \"(C:) Windows\" instead of \"Windows (C:)\".")
            .Cu(Paths.Explorer, "ShowDriveLettersFirst", 4).Exclusive("drive-letters").Explorer();
        T("ui.drive-letters-last", "Drive letters after drive names", "Shows \"Windows (C:)\" (Windows default).")
            .Cu(Paths.Explorer, "ShowDriveLettersFirst", 0).Exclusive("drive-letters").Explorer();
        T("ui.drive-letters-network-first", "Network drive letters first", "Shows letters first only for network drives.")
            .Cu(Paths.Explorer, "ShowDriveLettersFirst", 1).Exclusive("drive-letters").Explorer();
        T("ui.drive-letters-hidden", "Hide drive letters", "Hides drive letters in File Explorer.")
            .Cu(Paths.Explorer, "ShowDriveLettersFirst", 2).Exclusive("drive-letters").Explorer();
    }

    private void ContextMenu()
    {
        Group("Context menu");

        T("ui.classic-context-menu", "Classic right-click menu",
                "Restores the full Windows 10 style right-click menu on Windows 11 (no \"Show more options\" step).")
            .Reg(RegHive.CurrentUser, Paths.ClsidCu + @"\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32", "", RegValue.Sz(string.Empty))
            .Win11().Explorer().Recommended().Tags(Standard, Gaming);

        Blocker("ui.context-give-access-off", "Remove \"Give access to\"", "{f81e9010-6ea4-11ce-a7ff-00aa003ca9f6}", "Removes the legacy \"Give access to\" sharing entry.");
        Blocker("ui.context-share-off", "Remove \"Share\"", "{e2bf9676-5f8f-435c-97eb-11607a5bedf7}", "Removes the modern \"Share\" entry.");
        Blocker("ui.context-include-library-off", "Remove \"Include in library\"", "{3dad6c5d-2167-4cae-9914-f99e41c12cfa}", "Removes \"Include in library\" from folders.");
        Blocker("ui.context-cast-off", "Remove \"Cast to Device\"", "{7AD84985-87B4-4a16-BE58-8B72A5B390F7}", "Removes \"Cast to Device\" from media files.");
        Blocker("ui.context-previous-versions-off", "Remove \"Restore previous versions\"", "{596AB062-B4D2-4215-9F74-E9109B0A8153}", "Removes the \"Restore previous versions\" entry (File History and restore points stay available in Properties).");
        Blocker("ui.context-compatibility-off", "Remove \"Troubleshoot compatibility\"", "{1d27f844-3a1f-4410-85ac-14651078412d}", "Removes \"Troubleshoot compatibility\" from programs.");
    }

    private void Blocker(string id, string name, string clsid, string description) =>
        T(id, name, description + " Uses the documented Shell Extensions\\Blocked list, so the handler itself stays installed.")
            .LmSz(Blocked, clsid, string.Empty)
            .Explorer();

    private void Desktop()
    {
        Group("Desktop & appearance");

        T("ui.dark-mode", "Dark mode",
                "Uses dark mode for Windows and apps.")
            .Cu(Paths.Personalize, "AppsUseLightTheme", 0, 1)
            .Cu(Paths.Personalize, "SystemUsesLightTheme", 0, 1);

        T("ui.transparency-off", "Transparency effects",
                "Turns off transparency (acrylic/mica blur) in the taskbar, Start and windows. Slightly lowers GPU load.")
            .Cu(Paths.Personalize, "EnableTransparency", 0, 1)
            .Tags(Battery);

        T("ui.accent-title-bars", "Accent color on title bars",
                "Shows the accent color on title bars and window borders.")
            .Cu(@"Software\Microsoft\Windows\DWM", "ColorPrevalence", 1, 0);

        T("ui.desktop-spotlight-off", "Windows Spotlight on the desktop: off",
                "Turns off the Windows Spotlight desktop background and removes its \"Learn about this picture\" icon.")
            .Cu(@"Software\Policies\Microsoft\Windows\CloudContent", "DisableSpotlightCollectionOnDesktop", 1)
            .DelValue(RegHive.CurrentUser, NewStartPanel, "{2cc5ca98-6485-489a-920e-b3e88a6ccce3}")
            .Exclusive("desktop-spotlight").Win11(22621).Explorer().Tags(Debloat);

        T("ui.desktop-spotlight-hide-icon", "Windows Spotlight: hide the desktop icon",
                "Keeps Spotlight backgrounds but hides the \"Learn about this picture\" desktop icon.")
            .Cu(NewStartPanel, "{2cc5ca98-6485-489a-920e-b3e88a6ccce3}", 1)
            .Exclusive("desktop-spotlight").Win11(22621).Explorer();

        T("ui.desktop-icon-thispc", "This PC icon on the desktop",
                "Shows the This PC icon on the desktop.")
            .Cu(NewStartPanel, "{20D04FE0-3AEA-1069-A2D8-08002B30309D}", 0)
            .Explorer();

        T("ui.wallpaper-quality", "Full-quality desktop wallpaper",
                "Stops Windows from recompressing JPEG wallpapers to 85% quality.")
            .Cu(Paths.Desktop, "JPEGImportQuality", 100)
            .SignOut();

        T("ui.multiplane-overlay-off", "Multiplane overlay (MPO)",
                "Turns off multiplane overlay in the desktop window manager. Fixes flickering and black screens on some NVIDIA/multi-monitor setups; can slightly increase GPU usage.")
            .Lm(@"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode", 5)
            .Medium().Reboot();

        T("ui.rtc-utc", "Hardware clock in UTC",
                "Windows interprets the hardware clock as UTC, like Linux and macOS. Only needed when dual-booting; otherwise the clock can be wrong until the next time sync.")
            .Lm(@"SYSTEM\CurrentControlSet\Control\TimeZoneInformation", "RealTimeIsUniversal", 1, 0)
            .Medium().Reboot();

        T("ui.bitlocker-auto-encryption-off", "Automatic device encryption",
                "Prevents Windows from turning on BitLocker device encryption automatically (for example after signing in with a Microsoft account or on a reinstall). Drives that are already encrypted stay encrypted.")
            .Lm(@"SYSTEM\CurrentControlSet\Control\BitLocker", "PreventDeviceEncryption", 1)
            .Medium();

        T("ui.rdp-legacy-warning", "Remote Desktop unsigned file warnings",
                "Stops the security warning shown when opening unsigned .rdp files (Windows 11 April 2025 update). Only use if you open .rdp files you trust.")
            .Lm(@"SOFTWARE\Policies\Microsoft\Windows NT\Terminal Services\Client", "RedirectionWarningDialogVersion", 1)
            .Cu(@"Software\Microsoft\Terminal Server Client", "RdpLaunchConsentAccepted", 1)
            .Medium();
    }

    private void Input()
    {
        Group("Input, snapping & Alt+Tab");

        T("ui.sticky-keys-off", "Accessibility keyboard shortcuts",
                "Pressing Shift five times, holding right Shift or holding Num Lock no longer opens the Sticky/Filter/Toggle Keys prompts. The features themselves stay available in Settings.")
            .CuSz(Accessibility + @"\StickyKeys", "Flags", "506", "510")
            .CuSz(Accessibility + @"\Keyboard Response", "Flags", "122", "126")
            .CuSz(Accessibility + @"\ToggleKeys", "Flags", "58", "62")
            .SignOut().Recommended().Tags(Standard, Gaming);

        T("ui.numlock-on", "Num Lock on at startup",
                "Turns Num Lock on at the sign-in screen and after sign-in.")
            .CuSz(@"Control Panel\Keyboard", "InitialKeyboardIndicators", "2", "0")
            .Reg(RegHive.Users, @".DEFAULT\Control Panel\Keyboard", "InitialKeyboardIndicators", RegValue.Sz("2"), RegValue.Sz("2147483648"))
            .SignOut();

        T("ui.scrollbars-always", "Always show scrollbars",
                "Scrollbars stay visible instead of shrinking to thin lines.")
            .Cu(Accessibility, "DynamicScrollbars", 0, 1)
            .Win11();

        T("ui.snap-off", "Window snapping",
                "Turns off snapping windows by dragging them to screen edges (Win+arrow keys still move windows).")
            .CuSz(Paths.Desktop, "WindowArrangementActive", "0", "1")
            .SignOut();

        T("ui.snap-assist-off", "Snap Assist suggestions",
                "After snapping a window, Windows no longer suggests other windows for the remaining space.")
            .Cu(Paths.Advanced, "SnapAssist", 0, 1);

        T("ui.snap-layouts-off", "Snap layouts on the maximize button",
                "Hovering the maximize button or dragging to the top no longer shows snap layouts.")
            .Cu(Paths.Advanced, "EnableSnapBar", 0, 1)
            .Cu(Paths.Advanced, "EnableSnapAssistFlyout", 0, 1)
            .Win11().Explorer();

        T("ui.shake-off", "Title bar window shake",
                "Shaking a window no longer minimizes all other windows.")
            .Cu(Paths.Advanced, "DisallowShaking", 1);

        T("ui.alttab-no-tabs", "Alt+Tab: windows only", "Alt+Tab shows only open windows, no Edge tabs.")
            .Cu(Paths.Advanced, "MultiTaskingAltTabFilter", 3).Exclusive("alttab");
        T("ui.alttab-3-tabs", "Alt+Tab: windows and 3 recent tabs", "Alt+Tab shows windows and the 3 most recent Edge tabs.")
            .Cu(Paths.Advanced, "MultiTaskingAltTabFilter", 2).Exclusive("alttab");
        T("ui.alttab-5-tabs", "Alt+Tab: windows and 5 recent tabs", "Alt+Tab shows windows and the 5 most recent Edge tabs.")
            .Cu(Paths.Advanced, "MultiTaskingAltTabFilter", 1).Exclusive("alttab");
        T("ui.alttab-20-tabs", "Alt+Tab: windows and 20 recent tabs", "Alt+Tab shows windows and the 20 most recent Edge tabs.")
            .Cu(Paths.Advanced, "MultiTaskingAltTabFilter", 0).Exclusive("alttab");
    }

    private void Boot()
    {
        Group("Boot & sign-in");

        T("ui.verbose-status", "Detailed status messages",
                "Shows what Windows is doing during startup, shutdown, sign-in and sign-out (\"Applying user settings\", \"Stopping services\").")
            .Lm(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "VerboseStatus", 1, 0);

        T("ui.bsod-details", "Detailed blue screen",
                "Blue screens show the technical stop parameters instead of the sad face.")
            .Lm(@"SYSTEM\CurrentControlSet\Control\CrashControl", "DisplayParameters", 1, 0)
            .Lm(@"SYSTEM\CurrentControlSet\Control\CrashControl", "DisableEmoticon", 1, 0)
            .Reboot();

        T("ui.legacy-boot-menu", "F8 boot menu (legacy boot menu policy)",
                "Makes F8 open Advanced Boot Options (Safe Mode) during startup again. Startup may take a moment longer because the menu waits for the key.")
            .Action(SpecialActions.LegacyBootMenu())
            .Medium();

        T("ui.first-logon-animation-off", "First sign-in animation",
                "Skips the \"Hi / We're getting things ready\" animation when a new account signs in for the first time.")
            .Lm(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableFirstLogonAnimation", 0);

        T("ui.logon-blur-off", "Blur on the sign-in screen",
                "Policy: the sign-in screen shows the lock screen picture without the acrylic blur.")
            .Lm(Paths.PolicySystem, "DisableAcrylicBackgroundOnLogon", 1);

        T("ui.lock-screen-off", "Lock screen",
                "Policy: skips the lock screen and goes straight to the sign-in screen. Windows only honors it on Enterprise and Education.")
            .Lm(@"SOFTWARE\Policies\Microsoft\Windows\Personalization", "NoLockScreen", 1)
            .EnterpriseOnly();
    }
}
