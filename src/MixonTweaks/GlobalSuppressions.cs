using System.Diagnostics.CodeAnalysis;

// Each suppression says why the rule does not apply. Everything else from the recommended analyzer set is fixed.
[assembly: SuppressMessage("Reliability", "CA1001:Types that own disposable fields should be disposable", Scope = "type", Target = "~T:MixonTweaks.Core.Engine.TweakEngine",
    Justification = "Only owns a SemaphoreSlim whose wait handle is never used, so it holds no unmanaged resource. One engine lives as long as the app.")]
[assembly: SuppressMessage("Reliability", "CA1001:Types that own disposable fields should be disposable", Scope = "type", Target = "~T:MixonTweaks.Core.Platform.Windows.WindowsAppxManager",
    Justification = "Only owns a SemaphoreSlim whose wait handle is never used. One instance lives as long as the app.")]
[assembly: SuppressMessage("Reliability", "CA1001:Types that own disposable fields should be disposable", Scope = "type", Target = "~T:MixonTweaks.Core.Platform.Windows.WindowsFeatureManager",
    Justification = "Only owns SemaphoreSlim instances whose wait handles are never used. One instance lives as long as the app.")]
[assembly: SuppressMessage("Reliability", "CA1001:Types that own disposable fields should be disposable", Scope = "type", Target = "~T:MixonTweaks.App",
    Justification = "WPF owns the Application object; the log and the single-instance mutex are disposed in OnExit.")]
[assembly: SuppressMessage("Reliability", "CA1001:Types that own disposable fields should be disposable", Scope = "type", Target = "~T:MixonTweaks.ViewModels.MainViewModel",
    Justification = "Each CancellationTokenSource is disposed when its operation ends; the view model lives as long as the main window.")]
[assembly: SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Scope = "member", Target = "~M:MixonTweaks.Core.Logging.ILogger.Error(System.String,System.Exception)",
    Justification = "C#-only application; 'Error' is only a keyword in Visual Basic.")]
[assembly: SuppressMessage("Naming", "CA1720:Identifier contains type name", Scope = "member", Target = "~F:MixonTweaks.Core.Platform.RegKind.String",
    Justification = "Mirrors the registry value kind REG_SZ, named String in Microsoft.Win32.RegistryValueKind.")]
