using MixonTweaks.Core.Engine;
using MixonTweaks.Core.Platform;
using static MixonTweaks.Tweaks.PresetTags;

namespace MixonTweaks.Tweaks;

/// <summary>Telemetry, advertising, AI features, permissions, browsers and privacy-related hardening.</summary>
public sealed class PrivacyTweaks : CatalogSection
{
    private const string Siuf = @"Software\Microsoft\Siuf\Rules";
    private const string Wer = @"SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting";
    private const string AppCompat = @"SOFTWARE\Policies\Microsoft\Windows\AppCompat";
    private const string Chrome = @"SOFTWARE\Policies\Google\Chrome";
    private const string Brave = @"SOFTWARE\Policies\BraveSoftware\Brave";
    private const string Firefox = @"SOFTWARE\Policies\Mozilla\Firefox";
    private const string OfficePolicy = @"Software\Policies\Microsoft\office";
    private const string Env = @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment";

    protected override TweakCategory Category => TweakCategory.Privacy;

    protected override void Define()
    {
        Telemetry();
        Advertising();
        Ai();
        ActivityAndSearch();
        Permissions();
        Browsers();
        Hardening();
    }

    private void Telemetry()
    {
        Group("Telemetry & diagnostics");

        T("privacy.telemetry-policy", "Diagnostic data – lowest level",
                "Sets the AllowTelemetry policy to 0. Enterprise and Education stop sending diagnostic data; Home and Pro treat the value as \"Required\" (the minimum those editions allow), which still turns off optional diagnostic data.")
            .Lm(Paths.DataCollection, "AllowTelemetry", 0)
            .Lm(Paths.DataCollectionCv, "AllowTelemetry", 0)
            .Lm(Paths.DataCollection, "LimitDiagnosticLogCollection", 1)
            .Lm(Paths.DataCollection, "LimitDumpCollection", 1)
            .Recommended().Tags(Minimal, Standard, Gaming, Battery, Privacy, Debloat);

        T("privacy.telemetry-service", "Connected User Experiences and Telemetry service",
                "Disables the DiagTrack service that uploads diagnostic data and the WAP push message routing service it uses. Windows keeps working normally; only the telemetry uploader stops.")
            .Service("DiagTrack", ServiceStartMode.Disabled, ServiceStartMode.Automatic)
            .Service("dmwappushservice", ServiceStartMode.Disabled, ServiceStartMode.Manual)
            .AlsoIn(TweakCategory.Services)
            .Recommended().Tags(Standard, Gaming, Battery, Privacy, Debloat, ServiceSafe, ServiceGaming, ServiceAggressive);

        T("privacy.telemetry-tailored", "Tailored experiences",
                "Stops Windows from using your diagnostic data to show personalized tips, ads and recommendations.")
            .Cu(@"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 0, 1)
            .Cu(@"Software\Policies\Microsoft\Windows\CloudContent", "DisableTailoredExperiencesWithDiagnosticData", 1)
            .Recommended().Tags(Minimal, Standard, Gaming, Battery, Privacy, Debloat);

        T("privacy.adid-off", "Advertising ID",
                "Turns off the per-user advertising ID that apps use to show personalized ads, and blocks it by policy.")
            .Cu(@"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 0, 1)
            .Lm(@"SOFTWARE\Policies\Microsoft\Windows\AdvertisingInfo", "DisabledByGroupPolicy", 1)
            .Recommended().Tags(Minimal, Standard, Gaming, Battery, Privacy, Debloat);

        T("privacy.feedback-off", "Feedback requests",
                "Stops Windows from asking for feedback (\"How likely are you to recommend Windows?\") and disables the feedback scheduled tasks.")
            .Cu(Siuf, "NumberOfSIUFInPeriod", 0)
            .DelValue(RegHive.CurrentUser, Siuf, "PeriodInNanoSeconds")
            .Lm(Paths.DataCollection, "DoNotShowFeedbackNotifications", 1)
            .Task(@"\Microsoft\Windows\Feedback\Siuf\DmClient")
            .Task(@"\Microsoft\Windows\Feedback\Siuf\DmClientOnScenarioDownload")
            .Recommended().Tags(Minimal, Standard, Gaming, Battery, Privacy, Debloat);

        T("privacy.inking-typing-off", "Inking & typing personalization",
                "Stops collecting typing and handwriting data to build a personal dictionary and sending it to Microsoft. Text suggestions based on your own typing history become less accurate.")
            .Cu(@"Software\Microsoft\InputPersonalization", "RestrictImplicitInkCollection", 1, 0)
            .Cu(@"Software\Microsoft\InputPersonalization", "RestrictImplicitTextCollection", 1, 0)
            .Cu(@"Software\Microsoft\InputPersonalization\TrainedDataStore", "HarvestContacts", 0, 1)
            .Cu(@"Software\Microsoft\Personalization\Settings", "AcceptedPrivacyPolicy", 0)
            .Cu(@"Software\Microsoft\Input\TIPC", "Enabled", 0)
            .Recommended().Tags(Standard, Privacy, Debloat);

        T("privacy.online-speech-off", "Online speech recognition",
                "Turns off cloud speech recognition. Dictation (Win+H) and voice access fall back to offline recognition where available.")
            .Cu(@"Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy", "HasAccepted", 0)
            .Tags(Privacy);

        T("privacy.app-launch-tracking-off", "App launch tracking",
                "Stops Windows from tracking which apps you start. Start and search no longer rank apps by your usage.")
            .Cu(Paths.Advanced, "Start_TrackProgs", 0, 1)
            .Tags(Standard, Privacy, Debloat);

        T("privacy.error-reporting-off", "Windows Error Reporting",
                "Disables crash report uploads to Microsoft by policy, sets the Windows Error Reporting service to Disabled and turns off its queue task. Crash dumps for your own troubleshooting are no longer created by WER.")
            .Lm(Wer, "Disabled", 1)
            .Service("WerSvc", ServiceStartMode.Disabled, ServiceStartMode.Manual)
            .Task(@"\Microsoft\Windows\Windows Error Reporting\QueueReporting")
            .Medium().Tags(Privacy, Debloat);

        T("privacy.ceip-off", "Customer Experience Improvement Program",
                "Turns off CEIP by policy and disables the CEIP data collection tasks (Consolidator, UsbCeip, KernelCeipTask).")
            .Lm(@"SOFTWARE\Policies\Microsoft\SQMClient\Windows", "CEIPEnable", 0)
            .Lm(@"SOFTWARE\Policies\Microsoft\AppV\CEIP", "CEIPEnable", 0)
            .Task(@"\Microsoft\Windows\Customer Experience Improvement Program\Consolidator")
            .Task(@"\Microsoft\Windows\Customer Experience Improvement Program\UsbCeip")
            .Task(@"\Microsoft\Windows\Customer Experience Improvement Program\KernelCeipTask")
            .Recommended().Tags(Minimal, Standard, Gaming, Battery, Privacy, Debloat);

        T("privacy.appcompat-telemetry-off", "Application compatibility telemetry",
                "Turns off the Application Impact Telemetry and the inventory collector, and disables the Compatibility Appraiser tasks that scan installed programs. Upgrade compatibility checks run only when you start an upgrade.")
            .Lm(AppCompat, "AITEnable", 0)
            .Lm(AppCompat, "DisableInventory", 1)
            .Task(@"\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser")
            .Task(@"\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser Exp")
            .Task(@"\Microsoft\Windows\Application Experience\ProgramDataUpdater")
            .Task(@"\Microsoft\Windows\Application Experience\PcaPatchDbTask")
            .Task(@"\Microsoft\Windows\Application Experience\MareBackup")
            .Tags(Standard, Gaming, Privacy, Debloat);

        T("privacy.diagnostic-tasks-off", "Diagnostic data collector tasks",
                "Disables the disk diagnostic data collector and the Autochk proxy task that send SQM data.")
            .Task(@"\Microsoft\Windows\DiskDiagnostic\Microsoft-Windows-DiskDiagnosticDataCollector")
            .Task(@"\Microsoft\Windows\Autochk\Proxy")
            .Tags(Privacy);

        T("privacy.handwriting-sharing-off", "Handwriting data sharing",
                "Prevents handwriting recognition data and error reports from being sent to Microsoft.")
            .Lm(@"SOFTWARE\Policies\Microsoft\Windows\TabletPC", "PreventHandwritingDataSharing", 1)
            .Lm(@"SOFTWARE\Policies\Microsoft\Windows\HandwritingErrorReports", "PreventHandwritingErrorReports", 1)
            .Tags(Standard, Privacy);

        T("privacy.language-list-off", "Websites access to language list",
                "Websites can no longer read your list of Windows display languages to pick content.")
            .Cu(@"Control Panel\International\User Profile", "HttpAcceptLanguageOptOut", 1)
            .Tags(Standard, Privacy);

        T("privacy.dev-telemetry-off", ".NET and PowerShell telemetry",
                "Sets the machine environment variables DOTNET_CLI_TELEMETRY_OPTOUT=1 and POWERSHELL_TELEMETRY_OPTOUT=1 so the .NET SDK and PowerShell 7 do not send usage data. Applies to newly started programs after sign-out.")
            .LmSz(Env, "DOTNET_CLI_TELEMETRY_OPTOUT", "1")
            .LmSz(Env, "POWERSHELL_TELEMETRY_OPTOUT", "1")
            .SignOut().Tags(Privacy);

        T("privacy.vs-telemetry-off", "Visual Studio telemetry",
                "Turns off the Visual Studio Customer Experience Improvement Program and the feedback tool screenshot/e-mail collection by policy.")
            .Lm(@"SOFTWARE\Policies\Microsoft\VisualStudio\SQM", "OptIn", 0)
            .Lm(@"SOFTWARE\Policies\Microsoft\VisualStudio\Feedback", "DisableFeedbackDialog", 1)
            .Lm(@"SOFTWARE\Policies\Microsoft\VisualStudio\Feedback", "DisableEmailInput", 1)
            .Lm(@"SOFTWARE\Policies\Microsoft\VisualStudio\Feedback", "DisableScreenshotCapture", 1)
            .Tags(Privacy);

        T("privacy.office-telemetry-off", "Microsoft Office telemetry",
                "Sets Office (Microsoft 365 / 2016+) diagnostic data to \"Neither\", turns off the in-app feedback and the telemetry agent tasks. Connected experiences that need the cloud keep working.")
            .Cu(OfficePolicy + @"\16.0\common\clienttelemetry", "sendtelemetry", 3)
            .Cu(OfficePolicy + @"\common\clienttelemetry", "DisableTelemetry", 1)
            .Cu(OfficePolicy + @"\16.0\common\feedback", "enabled", 0)
            .Cu(OfficePolicy + @"\16.0\common\feedback", "includescreenshot", 0)
            .Cu(OfficePolicy + @"\16.0\osm", "enablelogging", 0)
            .Cu(OfficePolicy + @"\16.0\osm", "enableupload", 0)
            .Task(@"\Microsoft\Office\OfficeTelemetryAgentLogOn2016")
            .Task(@"\Microsoft\Office\OfficeTelemetryAgentFallBack2016")
            .Tags(Standard, Privacy);

        T("privacy.hosts-telemetry-block", "Block telemetry hosts in the hosts file",
                "Adds a clearly marked block to the hosts file that resolves well-known Windows telemetry endpoints to 0.0.0.0. Windows Update, the Store and activation endpoints are not included.")
            .Hosts(TelemetryHosts)
            .Medium().Warning("Some antivirus products report hosts file changes. Remove the block with Revert if a Microsoft service misbehaves.")
            .AlsoIn(TweakCategory.Network)
            .Tags(Privacy);
    }

    /// <summary>Telemetry-only endpoints (no update, Store, activation, or Defender endpoints).</summary>
    public static readonly IReadOnlyList<string> TelemetryHosts = new[]
    {
        "vortex.data.microsoft.com",
        "vortex-win.data.microsoft.com",
        "telecommand.telemetry.microsoft.com",
        "oca.telemetry.microsoft.com",
        "sqm.telemetry.microsoft.com",
        "watson.telemetry.microsoft.com",
        "redir.metaservices.microsoft.com",
        "choice.microsoft.com",
        "df.telemetry.microsoft.com",
        "reports.wes.df.telemetry.microsoft.com",
        "wes.df.telemetry.microsoft.com",
        "services.wes.df.telemetry.microsoft.com",
        "sqm.df.telemetry.microsoft.com",
        "telemetry.microsoft.com",
        "watson.ppe.telemetry.microsoft.com",
        "telemetry.appex.bing.net",
        "telemetry.urs.microsoft.com",
        "settings-sandbox.data.microsoft.com",
        "vortex-sandbox.data.microsoft.com",
        "watson.microsoft.com",
        "survey.watson.microsoft.com",
        "statsfe2.ws.microsoft.com",
        "corpext.msitadfs.glbdns2.microsoft.com",
        "compatexchange.cloudapp.net",
        "a-0001.a-msedge.net",
        "statsfe2.update.microsoft.com.akadns.net",
        "diagnostics.support.microsoft.com",
        "corp.sts.microsoft.com",
        "statsfe1.ws.microsoft.com",
        "feedback.windows.com",
        "feedback.microsoft-hohm.com",
        "feedback.search.microsoft.com",
    };

    private void Advertising()
    {
        Group("Ads, tips & suggestions");

        T("privacy.start-suggestions-off", "Suggestions in Start",
                "Removes app suggestions (\"promoted apps\") from Start and the recommendations for tips, shortcuts and new apps.")
            .Cu(Paths.Cdm, "SystemPaneSuggestionsEnabled", 0, 1)
            .Cu(Paths.Cdm, "SubscribedContent-338388Enabled", 0, 1)
            .Cu(Paths.Advanced, "Start_IrisRecommendations", 0, 1, min: 22000)
            .Recommended().Tags(Minimal, Standard, Gaming, Battery, Privacy, Debloat);

        T("privacy.tips-off", "Tips, tricks and suggestions",
                "Stops the \"Get tips and suggestions when using Windows\" notifications.")
            .Cu(Paths.Cdm, "SubscribedContent-338389Enabled", 0, 1)
            .Cu(Paths.Cdm, "SoftLandingEnabled", 0, 1)
            .Recommended().Tags(Minimal, Standard, Gaming, Battery, Privacy, Debloat);

        T("privacy.welcome-experience-off", "Welcome experience and \"finish setting up\" screens",
                "Stops the full-screen Windows welcome experience after updates and the \"Let's finish setting up your device\" prompts.")
            .Cu(Paths.Cdm, "SubscribedContent-310093Enabled", 0, 1)
            .Cu(@"Software\Microsoft\Windows\CurrentVersion\UserProfileEngagement", "ScoobeSystemSettingEnabled", 0, 1)
            .Recommended().Tags(Minimal, Standard, Gaming, Battery, Privacy, Debloat);

        T("privacy.settings-suggestions-off", "Suggested content in Settings",
                "Removes suggested content and promotions from the Settings app.")
            .Cu(Paths.Cdm, "SubscribedContent-338393Enabled", 0, 1)
            .Cu(Paths.Cdm, "SubscribedContent-353694Enabled", 0, 1)
            .Cu(Paths.Cdm, "SubscribedContent-353696Enabled", 0, 1)
            .Recommended().Tags(Minimal, Standard, Gaming, Battery, Privacy, Debloat);

        T("privacy.lockscreen-tips-off", "Lock screen fun facts and tips",
                "Removes the tips, tricks and \"fun facts\" overlay from the lock screen. Your lock screen picture stays the same.")
            .Cu(Paths.Cdm, "RotatingLockScreenOverlayEnabled", 0, 1)
            .Cu(Paths.Cdm, "SubscribedContent-338387Enabled", 0, 1)
            .Recommended().Tags(Minimal, Standard, Gaming, Battery, Privacy, Debloat);

        T("privacy.silent-app-installs-off", "Automatic installation of suggested apps",
                "Stops Windows from silently installing promoted apps (games, social apps) for your account. Already installed apps are not removed.")
            .Cu(Paths.Cdm, "SilentInstalledAppsEnabled", 0, 1)
            .Cu(Paths.Cdm, "OemPreInstalledAppsEnabled", 0, 1)
            .Cu(Paths.Cdm, "PreInstalledAppsEnabled", 0, 1)
            .Cu(Paths.Cdm, "PreInstalledAppsEverEnabled", 0, 1)
            .Recommended().Tags(Minimal, Standard, Gaming, Battery, Privacy, Debloat);

        T("privacy.consumer-features-policy", "Microsoft consumer experiences (policy)",
                "Policy that stops Windows from installing third-party consumer apps and showing account-based suggestions. Windows only honors it on Enterprise and Education; on other editions use \"Automatic installation of suggested apps\" instead.")
            .Lm(Paths.CloudContent, "DisableWindowsConsumerFeatures", 1)
            .EnterpriseOnly().Tags(Standard, Privacy, Debloat);

        T("privacy.explorer-sync-ads-off", "Sync provider ads in File Explorer",
                "Stops File Explorer from showing OneDrive and Microsoft 365 promotions.")
            .Cu(Paths.Advanced, "ShowSyncProviderNotifications", 0, 1)
            .Recommended().Tags(Minimal, Standard, Gaming, Battery, Privacy, Debloat);

        T("privacy.account-notifications-off", "Microsoft account notifications",
                "Removes the Microsoft account nag badges in Start and Settings (\"back up your files\", \"finish setting up your account\").")
            .Cu(Paths.Advanced, "Start_AccountNotifications", 0, 1, min: 22000)
            .Cu(@"Software\Microsoft\Windows\CurrentVersion\SystemSettings\AccountNotifications", "EnableAccountNotifications", 0, 1)
            .Recommended().Tags(Standard, Gaming, Privacy, Debloat);

        T("privacy.suggested-notifications-off", "Suggested actions and backup reminders",
                "Turns off \"Suggested\" notifications and the Windows Backup reminder notifications.")
            .Cu(@"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings\Windows.SystemToast.Suggested", "Enabled", 0)
            .Cu(@"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings\Windows.SystemToast.BackupReminder", "Enabled", 0)
            .Tags(Standard, Privacy, Debloat);

        T("privacy.phone-suggestions-off", "Phone linking suggestions",
                "Stops suggestions to connect your phone to this PC.")
            .Cu(@"Software\Microsoft\Windows\CurrentVersion\Mobility", "OptedIn", 0)
            .Tags(Standard, Privacy, Debloat);

        T("privacy.settings-365-ads-off", "Microsoft 365 ads in Settings",
                "Policy that removes Microsoft 365 and account promotions from the Settings home page.")
            .Lm(Paths.CloudContent, "DisableConsumerAccountStateContent", 1)
            .Win11().Recommended().Tags(Standard, Gaming, Privacy, Debloat);

        T("privacy.widgets-off", "Widgets / News and interests",
                "Turns off the Widgets board (Windows 11) or News and interests (Windows 10) by policy. The taskbar button disappears.")
            .Lm(@"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 0, min: 22000)
            .Lm(@"SOFTWARE\Policies\Microsoft\Windows\Windows Feeds", "EnableFeeds", 0, max: 21999)
            .Explorer().Recommended().Tags(Standard, Gaming, Battery, Privacy, Debloat);
    }

    private void Ai()
    {
        Group("AI & Copilot");

        T("privacy.copilot-off", "Copilot",
                "Hides the Copilot taskbar button and turns off the built-in Windows Copilot by policy. On 24H2 and newer Copilot is a separate app: remove it on the Debloat page.")
            .Cu(Paths.Advanced, "ShowCopilotButton", 0)
            .Cu(@"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1)
            .Lm(@"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1)
            .Win11(22621).Explorer().Recommended().Tags(Standard, Gaming, Battery, Privacy, Debloat);

        T("privacy.recall-off", "Recall snapshots",
                "Turns off Recall: no screen snapshots are saved and Recall cannot be enabled. Only Copilot+ PCs have Recall.")
            .Cu(Paths.WindowsAi, "DisableAIDataAnalysis", 1)
            .Lm(Paths.WindowsAi, "DisableAIDataAnalysis", 1)
            .Lm(Paths.WindowsAi, "AllowRecallEnablement", 0)
            .Lm(Paths.WindowsAi, "TurnOffSavingSnapshots", 1)
            .Win11(26100).Reboot().Recommended().Tags(Standard, Gaming, Battery, Privacy, Debloat);

        T("privacy.click-to-do-off", "Click to Do",
                "Turns off Click to Do (AI actions on screen content, Copilot+ PCs).")
            .Cu(Paths.WindowsAi, "DisableClickToDo", 1)
            .Lm(Paths.WindowsAi, "DisableClickToDo", 1)
            .Win11(26100).Recommended().Tags(Standard, Privacy, Debloat);

        T("privacy.ai-service-manual", "AI Fabric service – manual start",
                "Sets the Windows AI Fabric service (WSAIFabricSvc) to start only when an app needs it instead of at every boot.")
            .Service("WSAIFabricSvc", ServiceStartMode.Manual, ServiceStartMode.Automatic)
            .Win11(26100).AlsoIn(TweakCategory.Services).Tags(Standard, Gaming, Battery, Privacy, ServiceSafe, ServiceGaming, ServiceAggressive);

        T("privacy.edge-ai-off", "Microsoft Edge AI features",
                "Turns off Copilot in the Edge sidebar, page context sharing, AI history search, compose and the local AI model download by policy.")
            .Lm(Paths.Edge, "CopilotCDPPageContext", 0)
            .Lm(Paths.Edge, "CopilotPageContext", 0)
            .Lm(Paths.Edge, "HubsSidebarEnabled", 0)
            .Lm(Paths.Edge, "Microsoft365CopilotChatIconEnabled", 0)
            .Lm(Paths.Edge, "EdgeEntraCopilotPageContext", 0)
            .Lm(Paths.Edge, "EdgeHistoryAISearchEnabled", 0)
            .Lm(Paths.Edge, "ComposeInlineEnabled", 0)
            .Lm(Paths.Edge, "GenAILocalFoundationalModelSettings", 1)
            .Lm(Paths.Edge, "NewTabPageBingChatEnabled", 0)
            .Tags(Privacy, Debloat);

        T("privacy.chrome-ai-off", "Google Chrome AI features",
                "Turns off Gemini in Chrome, Help me write, tab compare, AI history search, DevTools AI, theme generation and the on-device AI model download by policy.")
            .Lm(Chrome, "GeminiSettings", 1)
            .Lm(Chrome, "GenAILocalFoundationalModelSettings", 1)
            .Lm(Chrome, "HelpMeWriteSettings", 2)
            .Lm(Chrome, "TabCompareSettings", 2)
            .Lm(Chrome, "HistorySearchSettings", 2)
            .Lm(Chrome, "DevToolsGenAiSettings", 2)
            .Lm(Chrome, "CreateThemesSettings", 2)
            .Lm(Chrome, "AutofillPredictionSettings", 2)
            .Tags(Privacy);

        T("privacy.paint-ai-off", "Paint AI features",
                "Turns off Cocreator, Image Creator, generative fill/erase and background removal in Paint by policy.")
            .Lm(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint", "DisableCocreator", 1)
            .Lm(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint", "DisableGenerativeFill", 1)
            .Lm(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint", "DisableImageCreator", 1)
            .Lm(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint", "DisableGenerativeErase", 1)
            .Lm(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint", "DisableRemoveBackground", 1)
            .Win11().Tags(Privacy, Debloat);

        T("privacy.notepad-ai-off", "Notepad AI features",
                "Turns off Copilot rewrite, summarize and other AI features in Notepad by policy.")
            .Lm(@"SOFTWARE\Policies\WindowsNotepad", "DisableAIFeatures", 1)
            .Win11().Tags(Privacy, Debloat);
    }

    private void ActivityAndSearch()
    {
        Group("Activity, search & sync");

        T("privacy.activity-history", "Activity history",
                "Stops Windows from collecting, storing and uploading your activity history (opened files, websites, apps).")
            .Lm(Paths.PolicySystem, "EnableActivityFeed", 0)
            .Lm(Paths.PolicySystem, "PublishUserActivities", 0)
            .Lm(Paths.PolicySystem, "UploadUserActivities", 0)
            .Recommended().Tags(Minimal, Standard, Gaming, Battery, Privacy, Debloat);

        T("privacy.clipboard-cloud-off", "Clipboard sync across devices",
                "Prevents clipboard content from being synced to your other devices through the cloud. Local clipboard history keeps working.")
            .Lm(Paths.PolicySystem, "AllowCrossDeviceClipboard", 0)
            .Tags(Standard, Privacy);

        T("privacy.clipboard-history-off", "Clipboard history",
                "Turns off clipboard history (Win+V shows only the current item).")
            .Lm(Paths.PolicySystem, "AllowClipboardHistory", 0)
            .Tags(Privacy);

        T("privacy.search-history-off", "Search history on this device",
                "Stops Windows Search from keeping your search history on this device.")
            .Cu(Paths.SearchSettings, "IsDeviceSearchHistoryEnabled", 0, 1)
            .Tags(Standard, Privacy);

        T("privacy.cloud-search-off", "Cloud content search",
                "Windows Search no longer searches your Microsoft account / work account cloud content (OneDrive, Outlook, Bing).")
            .Cu(Paths.SearchSettings, "IsMSACloudSearchEnabled", 0, 1)
            .Cu(Paths.SearchSettings, "IsAADCloudSearchEnabled", 0, 1)
            .Lm(Paths.SearchPolicy, "AllowCloudSearch", 0)
            .Tags(Standard, Privacy);

        T("privacy.search-highlights-off", "Search highlights",
                "Removes the trending searches and daily illustrations from the search box and search home.")
            .Cu(Paths.SearchSettings, "IsDynamicSearchBoxEnabled", 0, 1)
            .Lm(Paths.SearchPolicy, "EnableDynamicContentInWSB", 0)
            .Recommended().Tags(Standard, Gaming, Privacy, Debloat);

        T("privacy.cortana-off", "Cortana",
                "Turns off Cortana by policy and withdraws Cortana consent.")
            .Lm(Paths.SearchPolicy, "AllowCortana", 0)
            .Cu(Paths.Search, "CortanaConsent", 0)
            .Tags(Standard, Privacy, Debloat);

        T("privacy.settings-sync-off", "Settings sync",
                "Stops syncing Windows settings (theme, passwords, language) to your Microsoft account.")
            .Lm(@"SOFTWARE\Policies\Microsoft\Windows\SettingSync", "DisableSettingSync", 2)
            .Lm(@"SOFTWARE\Policies\Microsoft\Windows\SettingSync", "DisableSettingSyncUserOverride", 1)
            .Tags(Privacy);

        T("privacy.messaging-sync-off", "Text message cloud backup",
                "Stops backing up text messages to the cloud.")
            .Lm(@"SOFTWARE\Policies\Microsoft\Windows\Messaging", "AllowMessageSync", 0)
            .Tags(Privacy);

        T("privacy.location-device-off", "Location access for this device",
                "Turns off location for the whole device (the main switch in Settings > Privacy > Location). Apps and Windows cannot get your location; Find my device and automatic time zone stop working.")
            .LmSz(Paths.ConsentStore + @"\location", "Value", "Deny", "Allow")
            .Lm(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Sensor\Overrides\{BFA794E4-F964-4FDB-90F6-51056BFE4B44}", "SensorPermissionState", 0, 1)
            .Medium().Tags(Privacy);

        T("privacy.location-policy-off", "Location services (policy)",
                "Turns off location services by policy and disables the Geolocation service. The setting is locked until reverted.")
            .Lm(@"SOFTWARE\Policies\Microsoft\Windows\LocationAndSensors", "DisableLocation", 1)
            .Service("lfsvc", ServiceStartMode.Disabled, ServiceStartMode.Manual)
            .Medium().Warning("Automatic time zone, Find my device and weather/maps location stop working.")
            .Tags(Privacy);

        T("privacy.maps-auto-update-off", "Offline maps automatic updates",
                "Stops automatic downloading and updating of offline maps and disables the Maps scheduled tasks.")
            .Lm(@"SYSTEM\Maps", "AutoUpdateEnabled", 0, 1)
            .Task(@"\Microsoft\Windows\Maps\MapsUpdateTask")
            .Task(@"\Microsoft\Windows\Maps\MapsToastTask")
            .Tags(Standard, Gaming, Battery, Privacy, Debloat);

        T("privacy.find-my-device-off", "Find my device",
                "Turns off Find my device by policy, so this PC's location is not reported to your Microsoft account.")
            .Lm(@"SOFTWARE\Policies\Microsoft\FindMyDevice", "AllowFindMyDevice", 0)
            .Tags(Privacy);
    }

    private void Permissions()
    {
        Group("App permissions");

        Consent("privacy.perm-camera", "webcam", "Camera access for apps", "Apps can no longer use the camera. Video calls and Windows Hello face sign-in in apps need it.", true);
        Consent("privacy.perm-microphone", "microphone", "Microphone access for apps", "Apps can no longer use the microphone. Voice and video calls need it.", true);
        Consent("privacy.perm-contacts", "contacts", "Contacts access for apps", "Apps can no longer read your contacts.", false);
        Consent("privacy.perm-calendar", "appointments", "Calendar access for apps", "Apps can no longer read your calendar.", false);
        Consent("privacy.perm-call-history", "phoneCallHistory", "Call history access for apps", "Apps can no longer read your call history.", false);
        Consent("privacy.perm-email", "email", "E-mail access for apps", "Apps can no longer read your e-mail.", false);
        Consent("privacy.perm-tasks", "userDataTasks", "Tasks access for apps", "Apps can no longer read your tasks.", false);
        Consent("privacy.perm-messaging", "chat", "Messaging access for apps", "Apps can no longer read or send text messages.", false);
        Consent("privacy.perm-radios", "radios", "Radio control for apps", "Apps can no longer turn Bluetooth or Wi-Fi radios on or off.", false);
        Consent("privacy.perm-other-devices", "bluetoothSync", "Communication with unpaired devices", "Apps can no longer talk to unpaired wireless devices.", false);
        Consent("privacy.perm-app-diagnostics", "appDiagnostics", "App diagnostics access", "Apps can no longer read diagnostic information about other running apps.", false);
        Consent("privacy.perm-documents", "documentsLibrary", "Documents library access for apps", "Store apps can no longer access your Documents library (desktop apps are not affected).", true);
        Consent("privacy.perm-pictures", "picturesLibrary", "Pictures library access for apps", "Store apps can no longer access your Pictures library (Photos needs it).", true);
        Consent("privacy.perm-videos", "videosLibrary", "Videos library access for apps", "Store apps can no longer access your Videos library.", true);
        Consent("privacy.perm-file-system", "broadFileSystemAccess", "Full file system access for apps", "Store apps can no longer request access to all files.", false);
        Consent("privacy.perm-account-info", "userAccountInformation", "Account info access for apps", "Apps can no longer read your name, picture and account info.", false);
        Consent("privacy.perm-notifications", "userNotificationListener", "Notification access for apps", "Apps can no longer read your notifications.", false);
        Consent("privacy.perm-motion", "activity", "Motion / activity history for apps", "Apps can no longer read motion and activity data.", false);
        Consent("privacy.perm-screenshots", "graphicsCaptureProgrammatic", "Screenshots by apps", "Apps can no longer take screenshots programmatically.", false);
        Consent("privacy.perm-phone-calls", "phoneCall", "Phone calls for apps", "Apps can no longer make phone calls.", false);
        Consent("privacy.perm-cellular", "cellularData", "Cellular data for apps", "Apps can no longer use cellular data.", false);

        T("privacy.perm-voice-activation", "Voice activation for apps",
                "Apps such as voice assistants can no longer listen for a voice keyword.")
            .Cu(@"Software\Microsoft\Speech_OneCore\Settings\VoiceActivation\UserPreferenceForAllApps", "AgentActivationEnabled", 0, 1)
            .Tags(Privacy);

        T("privacy.perm-location-policy", "Location access for apps (policy)",
                "Policy that denies location access to every app. The per-app switches in Settings are locked until reverted.")
            .Lm(@"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsAccessLocation", 2)
            .Medium().Tags(Privacy);
    }

    private void Consent(string id, string capability, string name, string description, bool medium)
    {
        var builder = T(id, name, description + " You can still allow it again in Settings > Privacy.")
            .CuSz($@"{Paths.ConsentStore}\{capability}", "Value", "Deny", "Allow")
            .Tags(Privacy);
        if (medium)
        {
            builder.Medium();
        }
    }

    private void Browsers()
    {
        Group("Browsers");

        T("privacy.edge-telemetry-off", "Microsoft Edge diagnostic data",
                "Sets Edge diagnostic data to off and stops personalization reporting and feedback by policy.")
            .Lm(Paths.Edge, "DiagnosticData", 0)
            .Lm(Paths.Edge, "PersonalizationReportingEnabled", 0)
            .Lm(Paths.Edge, "UserFeedbackAllowed", 0)
            .Lm(Paths.Edge, "ConfigureDoNotTrack", 1)
            .Recommended().Tags(Standard, Privacy, Debloat);

        T("privacy.edge-ads-off", "Microsoft Edge ads and suggestions",
                "Removes sponsored content from the new tab page, shopping assistant, Rewards, wallet donations, first-run experience, recommendations and \"make Edge default\" campaigns by policy.")
            .Lm(Paths.Edge, "NewTabPageContentEnabled", 0)
            .Lm(Paths.Edge, "NewTabPageHideDefaultTopSites", 1)
            .Lm(Paths.Edge, "EdgeShoppingAssistantEnabled", 0)
            .Lm(Paths.Edge, "AlternateErrorPagesEnabled", 0)
            .Lm(Paths.Edge, "ShowRecommendationsEnabled", 0)
            .Lm(Paths.Edge, "WalletDonationEnabled", 0)
            .Lm(Paths.Edge, "HideFirstRunExperience", 1)
            .Lm(Paths.Edge, "ShowMicrosoftRewards", 0)
            .Lm(Paths.Edge, "SpotlightExperiencesAndRecommendationsEnabled", 0)
            .Lm(Paths.Edge, "ShowAcrobatSubscriptionButton", 0)
            .Lm(Paths.Edge, "EdgeCollectionsEnabled", 0)
            .Lm(Paths.Edge, "MicrosoftEdgeInsiderPromotionEnabled", 0)
            .Lm(Paths.Edge, "WebWidgetAllowed", 0)
            .Recommended().Tags(Standard, Privacy, Debloat);

        T("privacy.edge-background-off", "Microsoft Edge startup boost and background mode",
                "Edge no longer preloads at sign-in and no longer keeps running after you close it. Saves memory; Edge starts slightly slower.")
            .Lm(Paths.Edge, "StartupBoostEnabled", 0)
            .Lm(Paths.Edge, "BackgroundModeEnabled", 0)
            .AlsoIn(TweakCategory.Performance)
            .Tags(Standard, Gaming, Battery, Debloat);

        T("privacy.edge-desktop-shortcut-off", "Edge desktop shortcut after updates",
                "Prevents Edge updates from re-creating the desktop shortcut.")
            .Lm(@"SOFTWARE\Policies\Microsoft\EdgeUpdate", "CreateDesktopShortcutDefault", 0)
            .Tags(Standard, Debloat);

        T("privacy.chrome-telemetry-off", "Google Chrome usage statistics",
                "Turns off Chrome usage statistics and crash reports, URL-keyed data collection and Safe Browsing extended reporting by policy.")
            .Lm(Chrome, "MetricsReportingEnabled", 0)
            .Lm(Chrome, "UrlKeyedAnonymizedDataCollectionEnabled", 0)
            .Lm(Chrome, "SafeBrowsingExtendedReportingEnabled", 0)
            .Lm(Chrome, "UserFeedbackAllowed", 0)
            .Tags(Privacy);

        T("privacy.firefox-telemetry-off", "Mozilla Firefox telemetry",
                "Turns off Firefox telemetry, studies and the default browser agent by policy.")
            .Lm(Firefox, "DisableTelemetry", 1)
            .Lm(Firefox, "DisableFirefoxStudies", 1)
            .Lm(Firefox, "DisableDefaultBrowserAgent", 1)
            .Tags(Privacy);

        T("privacy.brave-debloat", "Brave browser debloat",
                "Turns off Brave Rewards, Wallet, VPN, Leo AI, News, Talk, Tor windows and usage pings by policy.")
            .Lm(Brave, "BraveRewardsDisabled", 1)
            .Lm(Brave, "BraveWalletDisabled", 1)
            .Lm(Brave, "BraveVPNDisabled", 1)
            .Lm(Brave, "BraveAIChatEnabled", 0)
            .Lm(Brave, "BraveStatsPingEnabled", 0)
            .Lm(Brave, "BraveNewsDisabled", 1)
            .Lm(Brave, "BraveTalkDisabled", 1)
            .Lm(Brave, "TorDisabled", 1)
            .Lm(Brave, "BraveP3AEnabled", 0)
            .Lm(Brave, "UrlKeyedAnonymizedDataCollectionEnabled", 0)
            .Lm(Brave, "SafeBrowsingExtendedReportingEnabled", 0)
            .Lm(Brave, "MetricsReportingEnabled", 0)
            .Tags(Privacy);
    }

    private void Hardening()
    {
        Group("Security hardening");

        T("privacy.wpbt-off", "Windows Platform Binary Table execution",
                "Stops Windows from running programs that the firmware (BIOS/UEFI) injects through WPBT, which some vendors use to reinstall their software.")
            .Lm(@"SYSTEM\CurrentControlSet\Control\Session Manager", "DisableWpbtExecution", 1)
            .Reboot().Recommended().Tags(Standard, Privacy, Debloat);

        T("privacy.llmnr-off", "LLMNR name resolution",
                "Turns off Link-Local Multicast Name Resolution, which can be abused to capture credentials on local networks. Name resolution through DNS is not affected.")
            .Lm(@"SOFTWARE\Policies\Microsoft\Windows NT\DNSClient", "EnableMulticast", 0)
            .AlsoIn(TweakCategory.Network).Tags(Privacy);

        T("privacy.wdigest-off", "WDigest plain-text credentials",
                "Makes sure WDigest does not keep plain-text passwords in memory (already the default on current Windows; this locks it explicitly).")
            .Lm(@"SYSTEM\CurrentControlSet\Control\SecurityProviders\WDigest", "UseLogonCredential", 0)
            .Tags(Standard, Privacy);

        T("privacy.autorun-off", "AutoRun / AutoPlay on all drives",
                "Programs on USB drives and discs can no longer start automatically.")
            .Lm(Paths.ExplorerPolicyCv, "NoDriveTypeAutoRun", 255)
            .Lm(Paths.ExplorerPolicyCv, "NoAutorun", 1)
            .Tags(Standard, Privacy);

        T("privacy.remote-assistance-off", "Remote Assistance",
                "Turns off Remote Assistance invitations to this PC. Quick Assist and Remote Desktop are separate and not affected.")
            .Lm(@"SYSTEM\CurrentControlSet\Control\Remote Assistance", "fAllowToGetHelp", 0, 1)
            .Tags(Standard, Privacy);

        T("privacy.password-reveal-off", "Password reveal button",
                "Removes the eye button that shows a typed password in password boxes.")
            .Lm(@"SOFTWARE\Policies\Microsoft\Windows\CredUI", "DisablePasswordReveal", 1)
            .Tags(Privacy);

        T("privacy.wsh-off", "Windows Script Host",
                "Blocks .vbs and .js scripts run by wscript/cscript, a common malware delivery method.")
            .Lm(@"SOFTWARE\Microsoft\Windows Script Host\Settings", "Enabled", 0)
            .Medium().Warning("Some installers and company login scripts use VBScript and will fail until you revert this.")
            .Tags(Privacy);
    }
}
