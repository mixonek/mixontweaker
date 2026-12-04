using MixonTweaks.Core;
using MixonTweaks.Core.Engine;
using MixonTweaks.Core.Logging;
using MixonTweaks.Core.Platform;
using MixonTweaks.Core.Platform.Windows;
using MixonTweaks.Tweaks;
using Xunit;

namespace MixonTweaks.Tests;

public sealed class ParserTests
{
    [Fact]
    public void PowercfgListIsParsedByGuid()
    {
        const string output = "\r\nExisting Power Schemes (* Active)\r\n-----------------------------------\r\n" +
            "Power Scheme GUID: 381b4222-f694-41f0-9685-ff5bb260df2e  (Ausbalanciert) *\r\n" +
            "Power Scheme GUID: 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c  (Höchstleistung)\r\n";
        var schemes = PowercfgPowerManager.ParseSchemes(output);
        Assert.Equal(2, schemes.Count);
        Assert.True(schemes[0].IsActive);
        Assert.Equal("Höchstleistung", schemes[1].Name);
    }

    [Fact]
    public void PowercfgQueryTakesLastTwoHexValues()
    {
        const string output = "Power Setting GUID: 5ca83367-6e45-459f-a27b-476b1d01c936  (Lid close action)\r\n" +
            "  Minimum Possible Setting: 0x00000000\r\n  Maximum Possible Setting: 0x00000003\r\n" +
            "  Current AC Power Setting Index: 0x00000001\r\n  Current DC Power Setting Index: 0x00000002\r\n";
        var values = PowercfgPowerManager.ParseQuery(output);
        Assert.Equal(1u, values.Ac);
        Assert.Equal(2u, values.Dc);
    }

    [Fact]
    public void AppxInventoryHandlesSingleObjectsAndNoise()
    {
        const string json = "WARNING: something\r\n{\"Installed\":{\"Name\":\"A.B\",\"PackageFullName\":\"A.B_1_x64__x\",\"PackageFamilyName\":\"A.B_x\",\"InstallLocation\":null,\"NonRemovable\":true},\"Provisioned\":[{\"DisplayName\":\"A.B\",\"PackageName\":\"A.B_1_neutral_~_x\"}]}";
        var inventory = WindowsAppxManager.Parse(json);
        Assert.Single(inventory.Installed);
        Assert.True(inventory.Installed[0].NonRemovable);
        Assert.Single(inventory.Provisioned);
        Assert.Equal("A.B_x", Core.Engine.Actions.AppxRemoveAction.FamilyFromPackageName("A.B_1_neutral_~_x"));
        Assert.Same(AppxInventory.Empty, WindowsAppxManager.Parse("no json"));
    }

    [Fact]
    public void RegValueRoundTripsThroughJson()
    {
        var values = new[]
        {
            RegValue.DWord(0xFFFFFFFFL), RegValue.QWord(long.MaxValue), RegValue.Sz("text"), RegValue.ExpandSz("%windir%"),
            RegValue.Multi("a", "b"), RegValue.Binary("00ff10"),
        };
        foreach (var value in values)
        {
            Assert.Equal(value, RegValue.FromJson(value.ToJson()));
        }

        Assert.Equal(0xFFFFFFFFL, RegValue.DWord(-1).Number);
        Assert.NotEqual(RegValue.Sz("1"), RegValue.DWord(1));
    }

    [Fact]
    public void RegExportFormatsAllKinds()
    {
        var registry = new InMemoryRegistry();
        registry.SetValue(RegHive.CurrentUser, @"Software\X", "S", RegValue.Sz("a\"b\\c"));
        registry.SetValue(RegHive.CurrentUser, @"Software\X", "D", RegValue.DWord(255));
        registry.SetValue(RegHive.CurrentUser, @"Software\X", "", RegValue.Sz("def"));
        var text = RegExporter.Build(registry, new[] { (RegHive.CurrentUser, @"Software\X"), (RegHive.CurrentUser, @"Software\Missing") });
        Assert.Contains("[HKEY_CURRENT_USER\\Software\\X]", text, StringComparison.Ordinal);
        Assert.Contains("\"S\"=\"a\\\"b\\\\c\"", text, StringComparison.Ordinal);
        Assert.Contains("\"D\"=dword:000000ff", text, StringComparison.Ordinal);
        Assert.Contains("@=\"def\"", text, StringComparison.Ordinal);
    }

    [Fact]
    public void BackupStoreSavesArchivesAndQuarantinesCorruptFiles()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mixontweaks-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var log = new MemoryLogger();
            var store = new BackupStore(dir, log);
            store.Save(new TweakBackup { TweakId = "a.b", TweakName = "A", CreatedUtc = DateTime.UtcNow, OsBuild = 1 });
            Assert.True(store.Has("a.b"));
            File.WriteAllText(Path.Combine(dir, "broken.json"), "{ not json");
            var reopened = new BackupStore(dir, log);
            Assert.True(reopened.Has("a.b"));
            Assert.False(reopened.Has("broken"));
            reopened.Archive("a.b");
            Assert.False(reopened.Has("a.b"));
            Assert.True(Directory.Exists(Path.Combine(dir, "Reverted")));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void DataFoldersFallBackWhenExeFolderIsNotWritable()
    {
        var root = Path.Combine(Path.GetTempPath(), "mixontweaks-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var exeDir = Path.Combine(root, "exe");
            Directory.CreateDirectory(exeDir);
            File.WriteAllText(Path.Combine(exeDir, DataFolders.FolderName), "a file blocks the folder");
            var local = Path.Combine(root, "local");
            var folders = DataFolders.Initialize(exeDir, local);
            Assert.True(folders.IsFallback);
            Assert.StartsWith(local, folders.Root, StringComparison.Ordinal);
            Assert.True(Directory.Exists(folders.Logs) && Directory.Exists(folders.Backups) && Directory.Exists(folders.Config) && Directory.Exists(folders.Exports));

            var normal = DataFolders.Initialize(Path.Combine(root, "ok"), local);
            Assert.False(normal.IsFallback);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void OldLogsArePruned()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mixontweaks-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            for (var i = 0; i < 35; i++)
            {
                File.WriteAllText(Path.Combine(dir, $"mixontweaks_2026-01-{i % 28 + 1:00}_10-00-{i:00}.log"), "x");
            }

            FileLogger.PruneOldLogs(dir, 30);
            Assert.Equal(30, Directory.GetFiles(dir, "mixontweaks_*.log").Length);
            using (var logger = new FileLogger(dir, 30, new DateTime(2026, 12, 4, 10, 0, 0)))
            {
                logger.Info("hello");
                logger.Error("boom", new InvalidOperationException("inner"));
                Assert.NotNull(logger.FilePath);
            }

            var text = File.ReadAllText(Path.Combine(dir, "mixontweaks_2026-12-04_10-00-00.log"));
            Assert.Contains("[INFO ] hello", text, StringComparison.Ordinal);
            Assert.Contains("InvalidOperationException", text, StringComparison.Ordinal);
            Assert.True(Directory.GetFiles(dir, "mixontweaks_*.log").Length <= 30);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void ProtectedPatternsMatchWildcards()
    {
        Assert.True(ProtectedApps.Matches("Microsoft.VCLibs*", "Microsoft.VCLibs.140.00"));
        Assert.False(ProtectedApps.Matches("Microsoft.VCLibs*", "Contoso.Microsoft.VCLibs"));
        var apps = new ProtectedApps(new[] { "Contoso.*" });
        Assert.True(apps.IsProtected("Contoso.App"));
        Assert.True(apps.IsProtected("Microsoft.WindowsStore"));
        Assert.False(apps.IsProtected("Microsoft.BingNews"));
    }

    [Fact]
    public void PresetFilesRoundTrip()
    {
        var catalog = TweakCatalog.All;
        var json = Presets.Export("Mine", new[] { "privacy.adid-off", "ui.dark-mode", "does.not-exist" });
        var (name, tweaks, unknown) = Presets.Import(json, catalog);
        Assert.Equal("Mine", name);
        Assert.Equal(2, tweaks.Count);
        Assert.Equal(new[] { "does.not-exist" }, unknown);
        Assert.Throws<InvalidDataException>(() => Presets.Import("{}", catalog));
        Assert.Throws<InvalidDataException>(() => Presets.Import("nope", catalog));
    }

    [Fact]
    public void CommandLinesAreSplit()
    {
        Assert.Equal((@"C:\Program Files\OneDrive\OneDriveSetup.exe", "/uninstall"), SpecialActions.SplitCommandLine("\"C:\\Program Files\\OneDrive\\OneDriveSetup.exe\" /uninstall"));
        Assert.Equal((@"C:\Users\a\AppData\Local\Microsoft\OneDrive\23.1\OneDriveSetup.exe", "/uninstall  /peruser"), SpecialActions.SplitCommandLine(@"C:\Users\a\AppData\Local\Microsoft\OneDrive\23.1\OneDriveSetup.exe /uninstall  /peruser"));
    }
}
