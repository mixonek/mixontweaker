using System.Text;
using MixonTweaks.Core.Engine;
using MixonTweaks.Core.Platform;
using MixonTweaks.Tweaks;
using Xunit;

namespace MixonTweaks.Tests;

/// <summary>The process wrapper, language independence of detection, and Windows version and edition filtering.</summary>
public sealed class PlatformRulesTests
{
    private static IReadOnlyList<TweakDefinition> Catalog => TweakCatalog.All;

    /// <summary>Programs whose output is translated into the display language. Detection must never read it.</summary>
    private static readonly string[] LocalizedTools =
    {
        "bcdedit", "icacls", "netsh", "sc.exe", "schtasks", "dism", "reg.exe", "wmic", "systeminfo", "ipconfig", "powercfg", "whoami", "net.exe",
    };

    [Fact]
    public void CommandsAreArgumentListsWithATimeout()
    {
        Assert.ThrowsAny<ArgumentException>(() => new CommandSpec(" ", Array.Empty<string>()));
        Assert.Throws<ArgumentNullException>(() => new CommandSpec("tool.exe", null!));
        Assert.Throws<ArgumentException>(() => CommandSpec.Create("tool.exe", "ok", "bad\0arg"));
        Assert.Throws<ArgumentException>(() => CommandSpec.Create("tool.exe", "ok", null!));

        var arguments = new[] { "/set", "{default}", "value with spaces", string.Empty };
        var spec = CommandSpec.Create("tool.exe", arguments);
        arguments[0] = "changed";
        Assert.Equal("/set", spec.Arguments[0]);
        Assert.Equal("tool.exe /set {default} \"value with spaces\" \"\"", spec.Describe());
        Assert.Equal(CommandSpec.DefaultTimeout, spec.EffectiveTimeout);
        Assert.True(CommandSpec.DefaultTimeout > TimeSpan.Zero && CommandSpec.DefaultTimeout <= TimeSpan.FromMinutes(30));
        Assert.Equal(TimeSpan.FromSeconds(5), (spec with { Timeout = TimeSpan.FromSeconds(5) }).EffectiveTimeout);

        var ps = CommandSpec.PowerShell("Get-Thing -Name 'x'", "read thing");
        Assert.Equal("PowerShell: read thing", ps.Describe());
        Assert.Equal("-EncodedCommand", ps.Arguments[^2]);
        var script = Encoding.Unicode.GetString(Convert.FromBase64String(ps.Arguments[^1]));
        Assert.EndsWith("Get-Thing -Name 'x'", script, StringComparison.Ordinal);
        Assert.Contains("UTF8", script, StringComparison.Ordinal);
        Assert.Equal("'it''s'", CommandSpec.PsQuote("it's"));
    }

    [Fact]
    public async Task DetectionNeverReadsTranslatedCommandOutput()
    {
        foreach (var profile in new[] { DeviceProfiles.Desktop11, DeviceProfiles.Laptop10 })
        {
            using var rig = new TestRig(Catalog, profile);
            foreach (var tweak in Catalog)
            {
                await rig.Engine.DetectAsync(tweak, default);
            }

            var localized = rig.Commands.Calls
                .Where(c => LocalizedTools.Any(tool => Path.GetFileName(c.FileName).StartsWith(tool, StringComparison.OrdinalIgnoreCase)))
                .Select(c => c.Describe())
                .ToList();
            Assert.Empty(localized);

            // The only commands detection may run are PowerShell reads of enum values, never written changes.
            Assert.All(rig.Commands.Calls, c => Assert.StartsWith("PowerShell: read", c.Describe(), StringComparison.Ordinal));
            Assert.Equal(0, rig.Registry.Writes);
        }
    }

    [Fact]
    public void WindowsVersionAndEditionDecideWhatIsOffered()
    {
        using var win10Home = new TestRig(Catalog, new SystemProfile(19045, 5000, "22H2", "Core", false));
        using var win10Pro = new TestRig(Catalog, new SystemProfile(19045, 5000, "22H2", "Professional", false));
        using var win11First = new TestRig(Catalog, new SystemProfile(22000, 2000, "21H2", "Professional", false));
        using var win11Home = new TestRig(Catalog, new SystemProfile(26100, 2000, "24H2", "Core", false));

        foreach (var tweak in Catalog)
        {
            if (tweak.Edition == EditionRequirement.NotHome && tweak.MaxBuild >= 26100)
            {
                Assert.Equal("Not supported by Windows Home", win11Home.Engine.SystemProblem(tweak));
            }

            if (tweak.MinBuild >= 22000)
            {
                Assert.Equal("Requires Windows 11", win10Pro.Engine.SystemProblem(tweak));
            }

            if (tweak.MaxBuild < 22000)
            {
                Assert.Equal("Only for Windows 10", win11First.Engine.SystemProblem(tweak));
            }

            if (tweak.MinBuild > 22000)
            {
                Assert.Contains("Requires Windows build", win11First.Engine.SystemProblem(tweak), StringComparison.Ordinal);
            }

            if (tweak.Edition == EditionRequirement.Any && tweak.MinBuild <= 19045 && tweak.MaxBuild >= 19045 && tweak.Actions.Any(a => a.AppliesTo(win10Home.Profile)))
            {
                Assert.Null(win10Home.Engine.SystemProblem(tweak));
            }
        }

        // Windows Home gets most of the catalog; Pro-only items are policies Home ignores.
        Assert.True(Catalog.Count(t => win10Home.Engine.SystemProblem(t) is null) > Catalog.Count * 3 / 4);
        Assert.Contains(Catalog, t => t.Edition == EditionRequirement.NotHome);
    }

    [Fact]
    public void NoTweakNeedsTheGroupPolicyEditor()
    {
        var gpedit = Catalog
            .Where(t => t.Description.Contains("gpedit", StringComparison.OrdinalIgnoreCase)
                || t.Actions.Any(a => a.Describe().Contains("gpedit", StringComparison.OrdinalIgnoreCase) || a.Describe().Contains("gpupdate", StringComparison.OrdinalIgnoreCase)))
            .Select(t => t.Id)
            .ToList();
        Assert.Empty(gpedit);
    }
}
