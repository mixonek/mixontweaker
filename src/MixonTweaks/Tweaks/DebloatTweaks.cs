using MixonTweaks.Core.Engine;
using MixonTweaks.Core.Platform;
using static MixonTweaks.Tweaks.PresetTags;

namespace MixonTweaks.Tweaks;

/// <summary>Preinstalled app removal and related clean-ups.</summary>
public sealed class DebloatTweaks : CatalogSection
{
    private enum Kind
    {
        /// <summary>Selected by "Select recommended": promoted or rarely used apps.</summary>
        Recommended,

        /// <summary>Useful to some people; only removed when chosen.</summary>
        Optional,

        /// <summary>Gaming apps (Xbox).</summary>
        Gaming,

        /// <summary>PC manufacturer apps.</summary>
        Oem,
    }

    private sealed record App(string Package, string Name, string? StoreId, Kind Kind, string Note = "", bool Contains = false, RiskLevel Risk = RiskLevel.Low, string? Slug = null);

    private static readonly App[] MicrosoftApps =
    {
        new("Clipchamp.Clipchamp", "Clipchamp video editor", "9P1J8S7CCWWT", Kind.Recommended),
        new("Microsoft.3DBuilder", "3D Builder", null, Kind.Recommended),
        new("Microsoft.549981C3F5F10", "Cortana app", null, Kind.Recommended, "The standalone Cortana app has been retired by Microsoft."),
        new("Microsoft.BingFinance", "MSN Money", null, Kind.Recommended),
        new("Microsoft.BingFoodAndDrink", "MSN Food & Drink", null, Kind.Recommended),
        new("Microsoft.BingHealthAndFitness", "MSN Health & Fitness", null, Kind.Recommended),
        new("Microsoft.BingNews", "Microsoft News / Microsoft Start", "9WZDNCRFHVFW", Kind.Recommended),
        new("Microsoft.BingSports", "MSN Sports", null, Kind.Recommended),
        new("Microsoft.BingTranslator", "Bing Translator", null, Kind.Recommended),
        new("Microsoft.BingTravel", "MSN Travel", null, Kind.Recommended),
        new("Microsoft.BingWeather", "Weather", "9WZDNCRFJ3Q2", Kind.Recommended),
        new("Microsoft.Copilot", "Copilot app", "9NHT9RB2F4HD", Kind.Recommended, "The Copilot key opens nothing (or search) after removal."),
        new("Microsoft.Windows.AIHub", "AI Hub", null, Kind.Recommended),
        new("Microsoft.Getstarted", "Tips", null, Kind.Recommended),
        new("Microsoft.Messaging", "Messaging", null, Kind.Recommended),
        new("Microsoft.Microsoft3DViewer", "3D Viewer", "9NBLGGH42THS", Kind.Recommended),
        new("Microsoft.MicrosoftJournal", "Microsoft Journal", "9N318R854RHH", Kind.Recommended),
        new("Microsoft.MicrosoftOfficeHub", "Microsoft 365 (Office) hub", "9WZDNCRD29V9", Kind.Recommended, "Installed Office desktop apps are not affected."),
        new("Microsoft.MicrosoftPowerBIForWindows", "Power BI", null, Kind.Recommended),
        new("Microsoft.MicrosoftSolitaireCollection", "Solitaire Collection", "9WZDNCRFHWD2", Kind.Recommended),
        new("Microsoft.MicrosoftStickyNotes", "Sticky Notes", "9NBLGGH4QGHW", Kind.Recommended, "Notes synced to your Microsoft account stay in the cloud."),
        new("Microsoft.MixedReality.Portal", "Mixed Reality Portal", "9NG1H8B3ZC7M", Kind.Recommended),
        new("Microsoft.NetworkSpeedTest", "Network Speed Test", null, Kind.Recommended),
        new("Microsoft.Office.OneNote", "OneNote for Windows 10", "9WZDNCRFHVJL", Kind.Recommended, "The OneNote desktop app is not affected."),
        new("Microsoft.Office.Sway", "Sway", "9WZDNCRD2G0J", Kind.Recommended),
        new("Microsoft.OneConnect", "Mobile Plans", null, Kind.Recommended),
        new("Microsoft.Print3D", "Print 3D", null, Kind.Recommended),
        new("Microsoft.PowerAutomateDesktop", "Power Automate", "9NFTCH6J7FHV", Kind.Recommended),
        new("Microsoft.SkypeApp", "Skype", null, Kind.Recommended, "Skype has been retired by Microsoft."),
        new("Microsoft.Todos", "Microsoft To Do", "9NBLGGH5R558", Kind.Recommended),
        new("Microsoft.Windows.DevHome", "Dev Home", "9N8MHTPHNGVV", Kind.Recommended),
        new("Microsoft.WindowsAlarms", "Clock (alarms & timers)", "9WZDNCRFJ3PR", Kind.Recommended),
        new("Microsoft.WindowsFeedbackHub", "Feedback Hub", "9NBLGGH4R32N", Kind.Recommended),
        new("Microsoft.WindowsMaps", "Maps", "9WZDNCRDTBVB", Kind.Recommended),
        new("Microsoft.WindowsSoundRecorder", "Sound Recorder", "9WZDNCRFHWKN", Kind.Recommended),
        new("Microsoft.ZuneVideo", "Movies & TV", "9WZDNCRFJ3P2", Kind.Recommended),
        new("MicrosoftCorporationII.MicrosoftFamily", "Microsoft Family", "9PDJDJS743XF", Kind.Recommended),
        new("MicrosoftTeams", "Microsoft Teams (personal, chat)", null, Kind.Recommended),
        new("MSTeams", "Microsoft Teams (new)", "XP8BT8DW290MPQ", Kind.Recommended, "Do not remove if you use Teams for work or school."),
        new("Microsoft.BingSearch", "Bing Search", null, Kind.Optional),
        new("Microsoft.GetHelp", "Get Help", "9PKDZBMV1H3T", Kind.Optional, "Windows troubleshooters and \"Get help\" links use this app.", Risk: RiskLevel.Medium),
        new("Microsoft.M365Companions", "Microsoft 365 Companions", null, Kind.Optional),
        new("Microsoft.MSPaint", "Paint 3D", null, Kind.Optional),
        new("Microsoft.Paint", "Paint", "9PCFS5B6T72H", Kind.Optional),
        new("Microsoft.OutlookForWindows", "Outlook (new)", "9NRX63209R7B", Kind.Optional),
        new("Microsoft.People", "People", null, Kind.Optional),
        new("MicrosoftCorporationII.Windows365", "Windows 365", null, Kind.Optional),
        new("Microsoft.RemoteDesktop", "Remote Desktop (Store app)", "9WZDNCRFJ3PS", Kind.Optional, "The built-in Remote Desktop Connection (mstsc) is not affected."),
        new("Microsoft.ScreenSketch", "Snipping Tool", "9MZ95KL8MR0L", Kind.Optional, "Win+Shift+S and the Print Screen key screenshot tool stop working.", Risk: RiskLevel.Medium),
        new("Microsoft.StartExperiencesApp", "Start Experiences", null, Kind.Optional),
        new("Microsoft.Whiteboard", "Whiteboard", "9MSPC6MP8FM4", Kind.Optional),
        new("Microsoft.WindowsCamera", "Camera", "9WZDNCRFJBBG", Kind.Optional),
        new("Microsoft.windowscommunicationsapps", "Mail and Calendar", null, Kind.Optional, "Retired by Microsoft and replaced by Outlook (new)."),
        new("Microsoft.YourPhone", "Phone Link", "9NMPJ99VJBWV", Kind.Optional),
        new("Microsoft.ZuneMusic", "Media Player / Groove Music", "9WZDNCRFJ3PT", Kind.Optional, "Music and video files then open in another player."),
        new("MicrosoftWindows.CrossDevice", "Cross Device Experience Host", null, Kind.Optional, "Phone Link features in Start and File Explorer use it."),
        new("MicrosoftCorporationII.QuickAssist", "Quick Assist", "9P7BP5VNWKX5", Kind.Optional, "Used to get or give remote help."),
        new("Microsoft.XboxApp", "Xbox Console Companion", null, Kind.Gaming),
        new("Microsoft.GamingApp", "Xbox app", "9MV0B5HZVK9Z", Kind.Gaming, "Needed for Game Pass PC games: they cannot be installed, updated or started without it.", Risk: RiskLevel.Medium),
        new("Microsoft.XboxGamingOverlay", "Xbox Game Bar", "9NZKPSTSNW4P", Kind.Gaming, "Win+G, game clips and the performance overlay stop working."),
        new("Microsoft.XboxGameOverlay", "Xbox Game Bar plugin", null, Kind.Gaming),
        new("Microsoft.XboxSpeechToTextOverlay", "Xbox speech-to-text overlay", null, Kind.Gaming),
        new("Microsoft.Xbox.TCUI", "Xbox TCUI (sign-in dialogs)", null, Kind.Gaming, "Some games use it for Xbox sign-in and friends dialogs.", Risk: RiskLevel.High),
        new("Microsoft.XboxIdentityProvider", "Xbox Identity Provider", null, Kind.Gaming, "Games that sign in with an Xbox account stop working.", Risk: RiskLevel.High),
    };

    private static readonly App[] ThirdPartyApps =
    {
        new("ACGMediaPlayer", "ACG Media Player", null, Kind.Recommended, Contains: true),
        new("ActiproSoftwareLLC", "Actipro Software apps", null, Kind.Recommended, Contains: true),
        new("AdobeSystemsIncorporated.AdobePhotoshopExpress", "Adobe Photoshop Express", null, Kind.Recommended),
        new("Amazon.com.Amazon", "Amazon", null, Kind.Recommended),
        new("AmazonVideo.PrimeVideo", "Prime Video", "9P6RC76MSMMJ", Kind.Recommended),
        new("Asphalt8Airborne", "Asphalt 8", null, Kind.Recommended, Contains: true),
        new("AutodeskSketchBook", "Autodesk SketchBook", null, Kind.Recommended, Contains: true),
        new("CaesarsSlotsFreeCasino", "Caesars Slots", null, Kind.Recommended, Contains: true),
        new("COOKINGFEVER", "Cooking Fever", null, Kind.Recommended, Contains: true),
        new("CyberLinkMediaSuiteEssentials", "CyberLink Media Suite", null, Kind.Recommended, Contains: true),
        new("DisneyMagicKingdoms", "Disney Magic Kingdoms", null, Kind.Recommended, Contains: true),
        new("Disney.37853FC22B2CE", "Disney+", "9NXQXXLFST89", Kind.Recommended),
        new("DrawboardPDF", "Drawboard PDF", null, Kind.Recommended, Contains: true),
        new("Duolingo-LearnLanguagesforFree", "Duolingo", null, Kind.Recommended, Contains: true),
        new("FACEBOOK.FACEBOOK", "Facebook", null, Kind.Recommended),
        new("Facebook.Instagram", "Instagram", "9NBLGGH5L9XT", Kind.Recommended),
        new("FarmVille2CountryEscape", "FarmVille 2", null, Kind.Recommended, Contains: true),
        new("Flipboard", "Flipboard", null, Kind.Recommended, Contains: true),
        new("HiddenCity", "Hidden City", null, Kind.Recommended, Contains: true),
        new("HULULLC.HULUPLUS", "Hulu", null, Kind.Recommended),
        new("iHeartRadio", "iHeartRadio", null, Kind.Recommended, Contains: true),
        new("king.com.BubbleWitch3Saga", "Bubble Witch 3 Saga", null, Kind.Recommended),
        new("king.com.CandyCrushSaga", "Candy Crush Saga", "9NBLGGH18846", Kind.Recommended),
        new("king.com.CandyCrushSodaSaga", "Candy Crush Soda Saga", null, Kind.Recommended),
        new("LinkedInforWindows", "LinkedIn", "9WZDNCRFJ4Q7", Kind.Recommended, Contains: true),
        new("MarchofEmpires", "March of Empires", null, Kind.Recommended, Contains: true),
        new("4DF9E0F8.Netflix", "Netflix", "9WZDNCRFJ3TJ", Kind.Recommended),
        new("NYTCrossword", "NYT Crossword", null, Kind.Recommended, Contains: true),
        new("OneCalendar", "One Calendar", null, Kind.Recommended, Contains: true),
        new("PandoraMediaInc", "Pandora", null, Kind.Recommended, Contains: true),
        new("PhototasticCollage", "Phototastic Collage", null, Kind.Recommended, Contains: true),
        new("PicsArt-PhotoStudio", "PicsArt", null, Kind.Recommended, Contains: true),
        new("PolarrPhotoEditorAcademicEdition", "Polarr Photo Editor", null, Kind.Recommended, Contains: true),
        new("flaregamesGmbH.RoyalRevolt", "Royal Revolt", null, Kind.Recommended),
        new("Sidia.LiveWallpaper", "Live Wallpaper", null, Kind.Recommended),
        new("SlingTV", "Sling TV", null, Kind.Recommended, Contains: true),
        new("SpotifyAB.SpotifyMusic", "Spotify", "9NCBCSZSJRSB", Kind.Recommended),
        new("BytedancePte.Ltd.TikTok", "TikTok", "9NH2GPH4JZS4", Kind.Recommended),
        new("TuneInRadio", "TuneIn Radio", null, Kind.Recommended, Contains: true),
        new("WinZipUniversal", "WinZip Universal", null, Kind.Recommended, Contains: true),
    };

    private static readonly App[] OemApps =
    {
        new("AD2F1837.OMENCommandCenter", "HP OMEN Gaming Hub", null, Kind.Oem, "Controls fans, performance modes, battery charge limits or Fn keys on this brand's laptops; removing it can leave the fans, keyboard backlight or charge limit stuck in their current mode.", Risk: RiskLevel.High),
        new("AD2F1837.HPAIExperienceCenter", "HP AI Companion", null, Kind.Oem),
        new("AD2F1837.HPConnectedMusic", "HP Connected Music", null, Kind.Oem),
        new("AD2F1837.HPConnectedPhotopoweredbySnapfish", "HP Connected Photo", null, Kind.Oem),
        new("AD2F1837.HPDesktopSupportUtilities", "HP Desktop Support Utilities", null, Kind.Oem),
        new("AD2F1837.HPEasyClean", "HP Easy Clean", null, Kind.Oem),
        new("AD2F1837.HPFileViewer", "HP File Viewer", null, Kind.Oem),
        new("AD2F1837.HPJumpStarts", "HP JumpStarts", null, Kind.Oem),
        new("AD2F1837.HPPCHardwareDiagnosticsWindows", "HP PC Hardware Diagnostics", null, Kind.Oem),
        new("AD2F1837.HPPowerManager", "HP Power Manager", null, Kind.Oem, "Controls fans, performance modes, battery charge limits or Fn keys on this brand's laptops; removing it can leave the fans, keyboard backlight or charge limit stuck in their current mode.", Risk: RiskLevel.High),
        new("AD2F1837.HPPrinterControl", "HP Printer Control", null, Kind.Oem),
        new("AD2F1837.HPPrivacySettings", "HP Privacy Settings", null, Kind.Oem),
        new("AD2F1837.HPQuickDrop", "HP QuickDrop", null, Kind.Oem),
        new("AD2F1837.HPQuickTouch", "HP QuickTouch", null, Kind.Oem),
        new("AD2F1837.HPRegistration", "HP Registration", null, Kind.Oem),
        new("AD2F1837.HPSupportAssistant", "HP Support Assistant", null, Kind.Oem),
        new("AD2F1837.HPSureShieldAI", "HP Sure Sense", null, Kind.Oem),
        new("AD2F1837.HPSystemInformation", "HP System Information", null, Kind.Oem),
        new("AD2F1837.HPWelcome", "HP Welcome", null, Kind.Oem),
        new("AD2F1837.HPWorkWell", "HP WorkWell", null, Kind.Oem),
        new("AD2F1837.myHP", "myHP", null, Kind.Oem),
        new("E046963F.LenovoCompanion", "Lenovo Vantage", null, Kind.Oem, "Controls fans, performance modes, battery charge limits or Fn keys on this brand's laptops; removing it can leave the fans, keyboard backlight or charge limit stuck in their current mode.", Risk: RiskLevel.High),
        new("LenovoCompanyLimited.LenovoVantageService", "Lenovo Vantage Service", null, Kind.Oem, "Controls fans, performance modes, battery charge limits or Fn keys on this brand's laptops; removing it can leave the fans, keyboard backlight or charge limit stuck in their current mode.", Risk: RiskLevel.High),
        new("E0469640.SmartAppearance", "Lenovo Smart Appearance", null, Kind.Oem),
        new("DellInc.DellSupportAssistforPCs", "Dell SupportAssist", null, Kind.Oem),
        new("DellInc.DellDigitalDelivery", "Dell Digital Delivery", null, Kind.Oem),
        new("DellInc.DellMobileConnect", "Dell Mobile Connect", null, Kind.Oem),
        new("AcerIncorporated.AcerCareCenterS", "Acer Care Center", null, Kind.Oem, "Controls fans, performance modes, battery charge limits or Fn keys on this brand's laptops; removing it can leave the fans, keyboard backlight or charge limit stuck in their current mode.", Risk: RiskLevel.High),
        new("AcerIncorporated.AcerRegistration", "Acer Registration", null, Kind.Oem),
        new("B9ECED6F.ASUSPCAssistant", "MyASUS", null, Kind.Oem, "Controls fans, performance modes, battery charge limits or Fn keys on this brand's laptops; removing it can leave the fans, keyboard backlight or charge limit stuck in their current mode.", Risk: RiskLevel.High),
        new("B9ECED6F.Glidex", "ASUS GlideX", null, Kind.Oem),
        new("B9ECED6F.ScreenPadMaster", "ASUS ScreenPad", null, Kind.Oem),
        new("9426MICRO-STARINTERNATION.MSICenter", "MSI Center", null, Kind.Oem, "Controls fans, performance modes, battery charge limits or Fn keys on this brand's laptops; removing it can leave the fans, keyboard backlight or charge limit stuck in their current mode.", Risk: RiskLevel.High),
        new("9426MICRO-STARINTERNATION.BusinessCenter", "MSI Center Pro", null, Kind.Oem, "Controls fans, performance modes, battery charge limits or Fn keys on this brand's laptops; removing it can leave the fans, keyboard backlight or charge limit stuck in their current mode.", Risk: RiskLevel.High),
        new("SAMSUNGELECTRONICSCoLtd.SamsungQuickShare", "Samsung Quick Share", null, Kind.Oem),
        new("SAMSUNGELECTRONICSCO.LTD.PCGallery", "Samsung Gallery", null, Kind.Oem),
        new("SAMSUNGELECTRONICSCoLtd.SamsungFlux", "Samsung Flow", null, Kind.Oem),
        new("SAMSUNGELECTRONICSCoLtd.SamsungNotes", "Samsung Notes", null, Kind.Oem),
        new("SAMSUNGELECTRONICSCO.LTD.SamsungStudio", "Samsung Studio", null, Kind.Oem),
        new("SAMSUNGELECTRONICSCO.LTD.SamsungScreenRecording", "Samsung Screen Recorder", null, Kind.Oem),
        new("SAMSUNGELECTRONICSCO.LTD.Bixby", "Samsung Bixby", null, Kind.Oem),
        new("SAMSUNGELECTRONICSCO.LTD.SamsungWelcome", "Samsung Welcome", null, Kind.Oem),
        new("SAMSUNGELECTRONICSCO.LTD.SmartThingsWindows", "Samsung SmartThings", null, Kind.Oem),
        new("SAMSUNGELECTRONICSCoLtd.MultiControl", "Samsung Multi Control", null, Kind.Oem),
        new("SAMSUNGELECTRONICSCoLtd.SecondScreen", "Samsung Second Screen", null, Kind.Oem),
        new("SAMSUNGELECTRONICSCO.LTD.PENUP", "Samsung PENUP", null, Kind.Oem),
        new("LGElectronics.LGMonitorApp", "LG Monitor App", null, Kind.Oem),
    };

    protected override TweakCategory Category => TweakCategory.Debloat;

    /// <summary>All package names this catalog may remove (used by tests to check against the protected list).</summary>
    public static IEnumerable<string> AllPackages =>
        MicrosoftApps.Concat(ThirdPartyApps).Concat(OemApps).Select(a => a.Package).Concat(ExtraPackages);

    private static readonly string[] ExtraPackages = { "MicrosoftWindows.Client.WebExperience", "Microsoft.WidgetsPlatformRuntime", "Microsoft.MicrosoftPCManager", "Microsoft.PCManager" };

    protected override void Define()
    {
        Group("Microsoft apps");
        foreach (var app in MicrosoftApps.Where(a => a.Kind is Kind.Recommended or Kind.Optional))
        {
            Add(app);
        }

        T("debloat.app.pc-manager", "Remove Microsoft PC Manager",
                "Removes Microsoft PC Manager (both package names used by Microsoft).")
            .Appx("Microsoft.MicrosoftPCManager", "9PM860492SZD")
            .Appx("Microsoft.PCManager", null)
            .Recommended().Tags(Debloat);

        T("debloat.app.widgets", "Remove Widgets",
                "Removes the Windows Web Experience Pack (Widgets board) and the Widgets platform runtime. The Widgets taskbar button disappears.")
            .Appx("MicrosoftWindows.Client.WebExperience", "9MSSGKG348SP")
            .Appx("Microsoft.WidgetsPlatformRuntime", null)
            .Win11().Medium().Warning("Some third-party widgets and the lock screen weather also use these packages.")
            .Tags(Debloat);

        Group("Xbox & gaming apps");
        foreach (var app in MicrosoftApps.Where(a => a.Kind == Kind.Gaming))
        {
            Add(app);
        }

        Group("Promoted third-party apps");
        foreach (var app in ThirdPartyApps)
        {
            Add(app, standard: true);
        }

        Group("PC manufacturer apps");
        foreach (var app in OemApps)
        {
            Add(app);
        }

        Group("Microsoft clean-ups");

        T("debloat.onedrive-remove", "Uninstall OneDrive",
                "Stops OneDrive and runs its own uninstaller. Files already in your OneDrive folder stay on disk; files that were only in the cloud stay in the cloud.")
            .Action(SpecialActions.OneDrive())
            .Medium().Warning("Files that were \"online-only\" (not downloaded) cannot be opened offline until OneDrive is reinstalled.")
            .Tags(Debloat);

        T("debloat.onedrive-policy", "Prevent OneDrive file sync (policy)",
                "Policy that prevents OneDrive from syncing files. OneDrive stays installed but cannot be used for file storage.")
            .Lm(@"SOFTWARE\Policies\Microsoft\Windows\OneDrive", "DisableFileSyncNGSC", 1)
            .Medium().Tags(Debloat);

        T("debloat.edge-default-nags-off", "Stop Microsoft Edge \"make default\" prompts",
                "Policies that stop Edge from asking to become the default browser and from running default browser campaigns. Edge itself stays installed (removing Edge breaks WebView2-based parts of Windows).")
            .Lm(Paths.Edge, "DefaultBrowserSettingEnabled", 0)
            .Lm(Paths.Edge, "DefaultBrowserSettingsCampaignEnabled", 0)
            .Recommended().Tags(Standard, Debloat);

        T("debloat.new-outlook-toggle-off", "Hide the \"Try the new Outlook\" toggle",
                "Hides the new Outlook toggle in classic Outlook and stops automatic migration to the new Outlook.")
            .Cu(@"Software\Microsoft\Office\16.0\Outlook\Options\General", "HideNewOutlookToggle", 1)
            .Cu(@"Software\Policies\Microsoft\Office\16.0\Outlook\Options\General", "DoNewOutlookAutoMigration", 0)
            .Tags(Debloat);

        T("debloat.teams-autostart-off", "Stop Teams (personal) auto-install on Windows 11",
                "Stops Windows 11 from re-installing the Chat / Teams personal app for new users.")
            .Lm(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Communications", "ConfigureChatAutoInstall", 0)
            .Win11().Tags(Standard, Debloat);

        T("debloat.dev-home-autoinstall-off", "Stop Outlook (new) and Dev Home auto-install",
                "Removes the orchestrator entries that silently install the new Outlook and Dev Home on Windows 11 23H2 and newer.")
            .DelKey(RegHive.LocalMachine, @"SOFTWARE\Microsoft\WindowsUpdate\Orchestrator\UScheduler_Oobe\OutlookUpdate")
            .DelKey(RegHive.LocalMachine, @"SOFTWARE\Microsoft\WindowsUpdate\Orchestrator\UScheduler_Oobe\DevHomeUpdate")
            .Win11(22631).Tags(Standard, Debloat);
    }

    private void Add(App app, bool standard = false)
    {
        var slug = app.Slug ?? Slugify(app.Package);
        var description = $"Removes the {app.Name} app ({app.Package}{(app.Contains ? ", any publisher prefix" : string.Empty)}).";
        if (app.Note.Length > 0)
        {
            description += " " + app.Note;
        }

        description += app.StoreId is null
            ? " Revert re-registers it if Windows still has it, otherwise opens its Microsoft Store page."
            : " Revert reinstalls it from the Microsoft Store.";

        var builder = T($"debloat.app.{slug}", $"Remove {app.Name}", description)
            .Appx(app.Package, app.StoreId, app.Contains);
        switch (app.Kind)
        {
            case Kind.Recommended:
                builder.Recommended().Tags(Debloat);
                if (standard || app.Package.StartsWith("Microsoft.Bing", StringComparison.Ordinal))
                {
                    builder.Tags(Standard);
                }

                break;
            case Kind.Gaming:
                builder.Tags(AppGaming);
                break;
            case Kind.Oem when app.Risk != RiskLevel.High:
                builder.Tags(AppOem);
                break;
        }

        if (app.Risk == RiskLevel.Medium)
        {
            builder.Medium();
        }
        else if (app.Risk == RiskLevel.High)
        {
            builder.High();
        }

        if (app.Risk != RiskLevel.Low && app.Note.Length > 0)
        {
            builder.Warning(app.Note);
        }
    }

    private static string Slugify(string package)
    {
        var name = package;
        foreach (var prefix in new[] { "MicrosoftCorporationII.", "MicrosoftWindows.", "Microsoft." })
        {
            if (name.StartsWith(prefix, StringComparison.Ordinal))
            {
                name = name[prefix.Length..];
                break;
            }
        }

        var chars = name.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray();
        return new string(chars).Trim('-');
    }
}
