using MixonTweaks.Core;
using MixonTweaks.Core.Logging;
using MixonTweaks.Core.Platform;
using MixonTweaks.Core.Services;
using MixonTweaks.Tweaks;
using Xunit;

namespace MixonTweaks.Tests;

public sealed class ServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mt-svc-" + Guid.NewGuid().ToString("N"));

    public ServiceTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // Temp folder cleanup is best effort.
        }
    }

    [Fact]
    public void Settings_RoundTrip_And_Defaults_On_Corrupt_File()
    {
        var log = new MemoryLogger();
        var settings = new AppSettings { CreateRestorePoint = false, AppxScope = AppxRemovalScope.AllUsers, ExtraProtectedApps = { "Contoso.App", "Fabrikam.*" } };
        settings.Save(_dir);
        var loaded = AppSettings.Load(_dir, log);
        Assert.False(loaded.CreateRestorePoint);
        Assert.Equal(AppxRemovalScope.AllUsers, loaded.AppxScope);
        Assert.Equal(new[] { "Contoso.App", "Fabrikam.*" }, loaded.ExtraProtectedApps);

        File.WriteAllText(Path.Combine(_dir, AppSettings.SettingsFile), "{ not json");
        var fallback = AppSettings.Load(_dir, log);
        Assert.True(fallback.CreateRestorePoint);
        Assert.Contains(log.Entries, e => e.Level == LogLevel.Warn);
    }

    [Fact]
    public async Task Cleanup_Measures_And_Deletes_Only_Old_Files()
    {
        var folder = Path.Combine(_dir, "cache");
        Directory.CreateDirectory(Path.Combine(folder, "sub"));
        var oldFile = Path.Combine(folder, "sub", "old.tmp");
        var newFile = Path.Combine(folder, "new.tmp");
        File.WriteAllBytes(oldFile, new byte[1000]);
        File.WriteAllBytes(newFile, new byte[500]);
        File.SetLastWriteTimeUtc(oldFile, DateTime.UtcNow.AddDays(-10));
        var target = new CleanupTarget { Id = "t", Name = "Test", Description = "Test target", Folders = new[] { folder }, OlderThan = TimeSpan.FromDays(1) };
        var service = new CleanupService(new FakeCommandRunner(), new FakeRecycleBin(), new MemoryLogger());

        Assert.Equal(1000, service.Measure(target, CancellationToken.None));
        var result = await service.CleanAsync(target, null, CancellationToken.None);

        Assert.Equal(1000, result.BytesFreed);
        Assert.Equal(1, result.FilesDeleted);
        Assert.False(File.Exists(oldFile));
        Assert.True(File.Exists(newFile));
        Assert.False(Directory.Exists(Path.Combine(folder, "sub")));
        Assert.True(Directory.Exists(folder));
    }

    [Fact]
    public async Task Cleanup_RecycleBin_Reports_Measured_Difference()
    {
        var bin = new FakeRecycleBin { Size = 4096 };
        var service = new CleanupService(new FakeCommandRunner(), bin, new MemoryLogger());
        var target = CleanupService.DefaultTargets().Single(t => t.Kind == CleanupKind.RecycleBin);
        var result = await service.CleanAsync(target, null, CancellationToken.None);
        Assert.Equal(4096, result.BytesFreed);
        Assert.Equal(0, bin.Size);
    }

    [Fact]
    public void Cleanup_Expands_Wildcard_Folders()
    {
        foreach (var profile in new[] { "Default", "Profile 1" })
        {
            Directory.CreateDirectory(Path.Combine(_dir, "User Data", profile, "Cache"));
        }

        var found = CleanupService.ExpandFolders(new[] { Path.Combine(_dir, "User Data", "*", "Cache") }).ToList();
        Assert.Equal(2, found.Count);
    }

    [Theory]
    [InlineData(0L, "0 bytes")]
    [InlineData(2048L, "2 KB")]
    [InlineData(5L * 1024 * 1024, "5.0 MB")]
    [InlineData(3L * 1024 * 1024 * 1024, "3.00 GB")]
    public void Size_Format(long bytes, string expected)
    {
        Assert.Equal(expected, CleanupService.Format(bytes).Replace(',', '.'));
    }

    [Fact]
    public void Winget_Export_Parse_And_Exit_Codes()
    {
        const string json = """{"Sources":[{"Packages":[{"PackageIdentifier":"Mozilla.Firefox"},{"PackageIdentifier":"7zip.7zip"}],"SourceDetails":{"Name":"winget"}}]}""";
        var ids = WingetService.ParseExport(json);
        Assert.Contains("mozilla.firefox", ids);
        Assert.Equal(2, ids.Count);
        Assert.Empty(WingetService.ParseExport("garbage"));

        Assert.True(WingetService.Interpret(WingetOperation.Install, "X", 0).Success);
        Assert.True(WingetService.Interpret(WingetOperation.Install, "X", WingetService.PackageAlreadyInstalled).Success);
        Assert.True(WingetService.Interpret(WingetOperation.Upgrade, "X", WingetService.UpdateNotApplicable).Success);
        Assert.True(WingetService.Interpret(WingetOperation.Install, "X", WingetService.RebootRequiredToFinish).NeedsReboot);
        Assert.False(WingetService.Interpret(WingetOperation.Install, "X", WingetService.HashMismatch).Success);
        Assert.Equal(-1978335189, WingetService.UpdateNotApplicable);
    }

    [Fact]
    public void App_Catalog_Uses_Valid_Unique_Winget_Ids()
    {
        Assert.True(AppCatalog.All.Count >= 200);
        Assert.Equal(AppCatalog.All.Count, AppCatalog.All.Select(a => a.WingetId).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(AppCatalog.All, a =>
        {
            Assert.Matches(@"^[A-Za-z0-9][A-Za-z0-9.\-_+]*\.[A-Za-z0-9.\-_+]+$", a.WingetId);
            Assert.False(string.IsNullOrWhiteSpace(a.Name));
            Assert.False(string.IsNullOrWhiteSpace(a.Category));
        });
    }

    [Fact]
    public void Network_Adapter_Parsing()
    {
        const string json = """
            WARNING: ignored
            [{"Index":12,"Name":"Ethernet","Description":"Intel(R) Ethernet","Status":"Up","Mac":"00-11-22-33-44-55","Speed":"1 Gbps","Guid":"{ABC}","Dhcp":true,"IPv4":"192.168.1.20","Prefix":24,"Gateway":"192.168.1.1","Dns4":["192.168.1.1"],"Dns6":[],"StaticDns":false},
             {"Index":5,"Name":"Wi-Fi","Description":"Wireless","Status":"Disconnected","Mac":"","Speed":"0 bps","Guid":"","Dhcp":false,"IPv4":"","Prefix":0,"Gateway":"","Dns4":"1.1.1.1","Dns6":null,"StaticDns":true}]
            """;
        var adapters = NetworkService.ParseAdapters(json);
        Assert.Equal(2, adapters.Count);
        Assert.True(adapters[0].IsUp);
        Assert.Equal("192.168.1.20/24 (DHCP)", adapters[0].AddressDisplay);
        Assert.Null(adapters[1].IPv4);
        Assert.Equal(new[] { "1.1.1.1" }, adapters[1].DnsV4);
        Assert.Empty(NetworkService.ParseAdapters("no json"));
    }

    [Theory]
    [InlineData("192.168.1.50", 24, "192.168.1.1", null)]
    [InlineData("192.168.1.50", 24, null, null)]
    [InlineData("192.168.1", 24, null, "not a valid IPv4")]
    [InlineData("192.168.1.50", 33, null, "prefix")]
    [InlineData("192.168.1.50", 24, "192.168.2.1", "same subnet")]
    [InlineData("127.0.0.5", 8, null, "loopback")]
    [InlineData("10.0.0.1", 8, "10.0.0.1", "same as the IP")]
    public void Static_Ip_Validation(string ip, int prefix, string? gateway, string? error)
    {
        var result = NetworkService.ValidateStatic(ip, prefix, gateway, Array.Empty<string>());
        if (error is null)
        {
            Assert.Null(result);
        }
        else
        {
            Assert.NotNull(result);
            Assert.Contains(error, result, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Mask_To_Prefix()
    {
        Assert.Equal(24, NetworkService.MaskToPrefix("255.255.255.0"));
        Assert.Equal(20, NetworkService.MaskToPrefix("255.255.240.0"));
        Assert.Null(NetworkService.MaskToPrefix("255.0.255.0"));
        Assert.Null(NetworkService.MaskToPrefix("bad"));
    }

    [Fact]
    public void Dns_Providers_Are_Valid_Addresses()
    {
        Assert.All(DnsProvider.All, p =>
        {
            Assert.Equal(2, p.IPv4.Count);
            Assert.All(p.IPv4.Concat(p.IPv6), a => Assert.True(System.Net.IPAddress.TryParse(a, out _), a));
        });
    }

    [Fact]
    public void Startup_Entries_Toggle_Like_Task_Manager()
    {
        var registry = new InMemoryRegistry();
        registry.SetValue(RegHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "Spotify", RegValue.Sz("\"C:\\spotify.exe\" /min"));
        registry.SetValue(RegHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "SecurityHealth", RegValue.ExpandSz("%windir%\\system32\\SecurityHealthSystray.exe"));
        var startupFolder = Path.Combine(_dir, "Startup");
        Directory.CreateDirectory(startupFolder);
        File.WriteAllText(Path.Combine(startupFolder, "Tool.lnk"), "x");
        File.WriteAllText(Path.Combine(startupFolder, "desktop.ini"), "x");
        var service = new StartupService(registry, new MemoryLogger(), startupFolder, Path.Combine(_dir, "missing"));

        var entries = service.List();
        Assert.Equal(3, entries.Count);
        Assert.All(entries, e => Assert.True(e.Enabled));

        var spotify = entries.Single(e => e.Name == "Spotify");
        service.SetEnabled(spotify, false);
        var value = registry.GetValue(RegHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", "Spotify");
        Assert.Equal(12, value!.Bytes!.Length);
        Assert.Equal(3, value.Bytes[0]);
        Assert.False(service.List().Single(e => e.Name == "Spotify").Enabled);
        Assert.NotNull(registry.GetValue(RegHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "Spotify"));

        service.SetEnabled(service.List().Single(e => e.Name == "Tool.lnk"), false);
        Assert.NotNull(registry.GetValue(RegHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder", "Tool.lnk"));

        service.SetEnabled(service.List().Single(e => e.Name == "Spotify"), true);
        Assert.True(service.List().Single(e => e.Name == "Spotify").Enabled);
        Assert.False(StartupService.IsEnabled(RegValue.Binary("070000000000000000000000")));
        Assert.True(StartupService.IsEnabled(RegValue.Binary("060000000000000000000000")));
    }

    [Theory]
    [InlineData("Windows Resource Protection did not find any integrity violations.", "No integrity violations")]
    [InlineData("Windows Resource Protection found corrupt files and successfully repaired them.", "successfully repaired")]
    [InlineData("Windows Resource Protection found corrupt files but was unable to fix some of them.", "DISM RestoreHealth")]
    public void Sfc_Output_Is_Interpreted(string output, string expected)
    {
        var spaced = string.Join("\0", output.ToCharArray());
        Assert.Contains(expected, RepairService.InterpretSfc(spaced));
    }

    [Fact]
    public async Task Repair_Operations_Have_Unique_Ids_And_Run_Commands()
    {
        var commands = new FakeCommandRunner();
        var repair = new RepairService(commands, new FakeServiceManager(), new ShellControl(commands, new MemoryLogger()), new MemoryLogger());
        var ops = repair.Operations();
        Assert.Equal(ops.Count, ops.Select(o => o.Id).Distinct().Count());
        Assert.All(ops, o => Assert.True(o.Description.Length > 20));

        var dism = ops.Single(o => o.Id == "repair.dism-check");
        var result = await dism.Run(_ => { }, CancellationToken.None);
        Assert.True(result.Success);
        Assert.Contains(commands.Calls, c => c.Arguments.Contains("/CheckHealth", StringComparison.Ordinal));
    }

    [Fact]
    public void Legacy_Panels_Are_Unique()
    {
        Assert.True(LegacyPanel.All.Count >= 35);
        Assert.Equal(LegacyPanel.All.Count, LegacyPanel.All.Select(p => p.Name).Distinct().Count());
    }

    [Fact]
    public void System_Info_Format_Groups_Sections()
    {
        var text = SystemReports.Format(new[] { new InfoItem("Windows", "Edition", "Windows 11 Pro"), new InfoItem("Processor", "Name", "CPU") }, new DateTime(2026, 1, 2, 3, 4, 5));
        Assert.Contains("[Windows]", text);
        Assert.Contains("[Processor]", text);
        Assert.Contains("2026-01-02 03:04:05", text);
    }
}
