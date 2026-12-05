using MixonTweaks.Core.Engine;
using MixonTweaks.Core.Engine.Actions;
using MixonTweaks.Core.Platform;
using MixonTweaks.Tweaks;
using Xunit;

namespace MixonTweaks.Tests;

public sealed class CatalogTests
{
    private static IReadOnlyList<TweakDefinition> Catalog => TweakCatalog.All;

    private static readonly SystemProfile[] Profiles =
    {
        DeviceProfiles.Desktop11,
        DeviceProfiles.Desktop10,
        DeviceProfiles.Laptop11,
        DeviceProfiles.Laptop10,
    };

    private static readonly Dictionary<TweakCategory, string> Prefix = new()
    {
        [TweakCategory.Privacy] = "privacy.",
        [TweakCategory.Services] = "svc.",
        [TweakCategory.Debloat] = "debloat.",
        [TweakCategory.Performance] = "perf.",
        [TweakCategory.Latency] = "lat.",
        [TweakCategory.Laptop] = "laptop.",
        [TweakCategory.Network] = "net.",
        [TweakCategory.Interface] = "ui.",
        [TweakCategory.Updates] = "upd.",
        [TweakCategory.Features] = "feat.",
    };

    [Fact]
    public void CatalogIsLarge()
    {
        Assert.True(Catalog.Count >= 300, $"Catalog has {Catalog.Count} tweaks.");
    }

    [Fact]
    public void IdsAreUniqueAndMatchTheirCategory()
    {
        var duplicates = Catalog.GroupBy(t => t.Id, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        Assert.Empty(duplicates);
        var wrong = Catalog.Where(t => !t.Id.StartsWith(Prefix[t.Category], StringComparison.Ordinal)).Select(t => t.Id).ToList();
        Assert.Empty(wrong);
        Assert.All(Catalog, t => Assert.Matches("^[a-z0-9.-]+$", t.Id));
    }

    [Fact]
    public void EveryTweakIsDescribedAndHasAStatusAction()
    {
        foreach (var tweak in Catalog)
        {
            Assert.False(string.IsNullOrWhiteSpace(tweak.Name), tweak.Id);
            Assert.True(tweak.Description.Length >= 20, $"{tweak.Id} needs a real description.");
            Assert.NotEmpty(tweak.Actions);
            Assert.Contains(tweak.Actions, a => a.CountsForStatus);
            foreach (var action in tweak.Actions)
            {
                Assert.False(string.IsNullOrWhiteSpace(action.Describe()), tweak.Id);
                Assert.False(string.IsNullOrWhiteSpace(action.DescribeRevert()), tweak.Id);
            }
        }
    }

    [Fact]
    public void NoPlaceholderText()
    {
        var pattern = new System.Text.RegularExpressions.Regex(@"\b(TODO|FIXME|TBD)\b|lorem|placeholder|not implemented", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        foreach (var tweak in Catalog)
        {
            var text = $"{tweak.Name} {tweak.Description} {tweak.Warning}";
            Assert.False(pattern.IsMatch(text.Replace("Microsoft To Do", string.Empty, StringComparison.Ordinal).Replace("Todos", string.Empty, StringComparison.Ordinal)), tweak.Id);
        }
    }

    [Fact]
    public void ProtectedAppsAreNeverRemoved()
    {
        var protectedApps = new ProtectedApps(Array.Empty<string>());
        var offending = Catalog.SelectMany(t => t.Actions.OfType<AppxRemoveAction>().Select(a => (t.Id, a.PackageName)))
            .Where(x => protectedApps.IsProtected(x.PackageName))
            .ToList();
        Assert.Empty(offending);
        Assert.Contains(DebloatTweaks.AllPackages, p => p == "Microsoft.BingNews");
        Assert.DoesNotContain(DebloatTweaks.AllPackages, p => protectedApps.IsProtected(p));
    }

    [Fact]
    public void ExclusiveGroupsHaveAtLeastTwoMembers()
    {
        var lonely = Catalog.Where(t => t.ExclusiveGroup is not null)
            .GroupBy(t => t.ExclusiveGroup)
            .Where(g => g.Count() < 2)
            .Select(g => g.Key)
            .ToList();
        Assert.Empty(lonely);
    }

    [Fact]
    public void PresetsDoNotContainConflictingTweaks()
    {
        foreach (var (preset, profile) in Presets.BuiltIn.Append(Presets.ServiceSafe).Append(Presets.ServiceGaming).Append(Presets.ServiceAggressive).SelectMany(p => Profiles.Select(profile => (p, profile))))
        {
            var tweaks = preset.Select(Catalog, profile);
            var exclusive = tweaks.Where(t => t.ExclusiveGroup is not null).GroupBy(t => t.ExclusiveGroup).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            Assert.True(exclusive.Count == 0, $"{preset.Name} contains alternatives of {string.Join(", ", exclusive)}");

            var values = new Dictionary<string, (string Tweak, string Value)>(StringComparer.OrdinalIgnoreCase);
            foreach (var tweak in tweaks)
            {
                foreach (var action in tweak.Actions.OfType<RegistryValueAction>())
                {
                    var value = action.Value.Display();
                    if (values.TryGetValue(action.Signature, out var other) && other.Value != value)
                    {
                        Assert.Fail($"{preset.Name}: {tweak.Id} and {other.Tweak} write different values to {action.Signature}");
                    }

                    values[action.Signature] = (tweak.Id, value);
                }
            }
        }
    }

    [Fact]
    public void RevertAllPresetIsSpecial()
    {
        Assert.Single(Presets.BuiltIn, p => p.RevertsEverything);
        Assert.All(Presets.BuiltIn.Where(p => !p.RevertsEverything), p => Assert.NotEmpty(p.Select(Catalog, DeviceProfiles.Laptop11)));
        Assert.Empty(Presets.BuiltIn.Single(p => p.RevertsEverything).Select(Catalog, DeviceProfiles.Desktop11));
        Assert.NotEmpty(Presets.ServiceSafe.Select(Catalog, DeviceProfiles.Desktop11));
    }

    [Fact]
    public void ServicePresetsAreNested()
    {
        var safe = Presets.ServiceSafe.Select(Catalog, DeviceProfiles.Desktop11).Select(t => t.Id).ToHashSet();
        var gaming = Presets.ServiceGaming.Select(Catalog, DeviceProfiles.Desktop11).Select(t => t.Id).ToHashSet();
        var aggressive = Presets.ServiceAggressive.Select(Catalog, DeviceProfiles.Desktop11).Select(t => t.Id).ToHashSet();
        Assert.True(safe.IsSubsetOf(gaming));
        Assert.True(gaming.IsSubsetOf(aggressive));
    }

    [Fact]
    public void HighRiskTweaksExplainThemselves()
    {
        var missing = Catalog.Where(t => t.Risk == RiskLevel.High && string.IsNullOrWhiteSpace(t.Warning) && t.Description.Length < 120).Select(t => t.Id).ToList();
        Assert.Empty(missing);
    }

    [Fact]
    public async Task RegistryOnlyTweaksRoundTripOnWindows11()
    {
        await RoundTripAsync(new SystemProfile(26100, 2000, "24H2", "Professional", true) { PortableChassis = true, IsModernStandby = true });
    }

    [Fact]
    public async Task RegistryOnlyTweaksRoundTripOnWindows10()
    {
        await RoundTripAsync(new SystemProfile(19045, 5000, "22H2", "Core", false));
    }

    /// <summary>
    /// Applies every registry-only tweak to an empty registry, checks that it is detected as applied,
    /// reverts it and checks that the registry is empty again (nothing left behind).
    /// </summary>
    private static async Task RoundTripAsync(SystemProfile profile)
    {
        var registryOnly = Catalog.Where(t => t.Actions.All(a => a is RegistryValueAction or RegistryDeleteValueAction or RegistryDeleteKeyAction)).ToList();
        Assert.True(registryOnly.Count > 150);
        foreach (var tweak in registryOnly)
        {
            using var rig = new TestRig(Catalog, profile);
            if (rig.Engine.AvailabilityProblem(tweak) is not null)
            {
                continue;
            }

            var result = await rig.Engine.ApplyAsync(tweak, default);
            if (result.Outcome == OperationOutcome.Skipped)
            {
                continue;
            }

            Assert.True(result.Outcome == OperationOutcome.Succeeded, $"{tweak.Id}: {result.Message}");
            var status = await rig.Engine.DetectAsync(tweak, default);
            Assert.True(status.Kind == TweakStatusKind.Applied, $"{tweak.Id} detected as {status.Kind} after apply");

            var revert = await rig.Engine.RevertAsync(tweak, default);
            Assert.True(revert.Outcome == OperationOutcome.Succeeded, $"{tweak.Id} revert: {revert.Message}");
            Assert.True(rig.Registry.IsEmpty, $"{tweak.Id} left registry data behind: {rig.Registry.Dump()}");
        }
    }
}
