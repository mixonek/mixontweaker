using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MixonTweaks.Core.Platform;

namespace MixonTweaks.Core.Engine.Actions;

/// <summary>
/// Removes a Microsoft Store (Appx) app for the current user (or all users), removes its provisioned
/// copy so new accounts do not get it, and marks it as deprovisioned so feature updates do not bring it back.
/// Revert re-registers the package when it is still staged, otherwise reinstalls it from the Microsoft Store.
/// </summary>
public sealed partial class AppxRemoveAction : TweakAction
{
    public const string DeprovisionedKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Appx\AppxAllUserStore\Deprovisioned";

    public AppxRemoveAction(string packageName, string? storeProductId, bool matchContains = false)
    {
        if (!NameRegex().IsMatch(packageName))
        {
            throw new ArgumentException($"Invalid package name '{packageName}'.", nameof(packageName));
        }

        PackageName = packageName;
        StoreProductId = storeProductId;
        MatchContains = matchContains;
    }

    public string PackageName { get; }

    public string? StoreProductId { get; }

    /// <summary>When true every package whose name contains <see cref="PackageName"/> is removed (used for publisher-prefixed third-party apps).</summary>
    public bool MatchContains { get; }

    public override string Signature => $"appx|{PackageName}".ToLowerInvariant();

    public override string KindLabel => "App";

    /// <summary>Same state when the same package families are installed (versions may change after a reinstall).</summary>
    public override bool SameState(ActionSnapshot expected, ActionSnapshot actual) =>
        InstalledFamilies(expected).SetEquals(InstalledFamilies(actual));

    private static HashSet<string> InstalledFamilies(ActionSnapshot snapshot) =>
        (snapshot.Data["installed"] as JsonArray ?? new JsonArray()).OfType<JsonObject>()
            .Select(o => o["family"]?.GetValue<string>())
            .OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    public override string Describe() =>
        $"Removes app package {(MatchContains ? $"*{PackageName}*" : PackageName)} (current user or all users per Settings), removes its provisioned copy and blocks re-provisioning";

    public override string DescribeRevert() => StoreProductId is null
        ? "Re-registers the app if it is still staged; otherwise opens its Microsoft Store page for reinstallation."
        : $"Re-registers the app if it is still staged; otherwise reinstalls it from the Microsoft Store (product {StoreProductId}).";

    public bool Matches(string name) => MatchContains
        ? name.Contains(PackageName, StringComparison.OrdinalIgnoreCase)
        : string.Equals(name, PackageName, StringComparison.OrdinalIgnoreCase);

    /// <summary>Family name from a provisioned package name (Name_Version_Arch_Resource_PublisherId).</summary>
    public static string FamilyFromPackageName(string packageName)
    {
        var parts = packageName.Split('_');
        return parts.Length >= 2 ? $"{parts[0]}_{parts[^1]}" : packageName;
    }

    public override async Task<ActionState> DetectAsync(TweakContext context)
    {
        var inventory = await context.Platform.Appx.GetInventoryAsync(false, context.Token).ConfigureAwait(false);
        var (installed, provisioned) = Find(inventory, context.Options.ProtectedApps);
        if (installed.Count > 0 || provisioned.Count > 0)
        {
            return ActionState.NotApplied;
        }

        return ActionState.Absent("App is not installed");
    }

    public override async Task<ActionSnapshot> CaptureAsync(TweakContext context)
    {
        var inventory = await context.Platform.Appx.GetInventoryAsync(false, context.Token).ConfigureAwait(false);
        var (installed, provisioned) = Find(inventory, context.Options.ProtectedApps);
        var families = installed.Select(p => p.PackageFamilyName)
            .Concat(provisioned.Select(p => FamilyFromPackageName(p.PackageName)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var installedJson = new JsonArray();
        foreach (var package in installed)
        {
            installedJson.Add(new JsonObject
            {
                ["fullName"] = package.PackageFullName,
                ["family"] = package.PackageFamilyName,
                ["location"] = package.InstallLocation,
            });
        }

        var familiesJson = new JsonArray();
        foreach (var family in families)
        {
            familiesJson.Add(new JsonObject
            {
                ["family"] = family,
                ["deprovisionedKeyExisted"] = context.Registry.KeyExists(RegHive.LocalMachine, $"{DeprovisionedKey}\\{family}"),
            });
        }

        var data = new JsonObject
        {
            ["installed"] = installedJson,
            ["provisioned"] = new JsonArray(provisioned.Select(p => (JsonNode?)JsonValue.Create(p.PackageName)).ToArray()),
            ["families"] = familiesJson,
        };
        var summary = installed.Count == 0 && provisioned.Count == 0
            ? $"App {PackageName}: not installed"
            : $"App {PackageName}: installed ({string.Join(", ", installed.Select(p => p.PackageFullName))}), provisioned: {provisioned.Count}";
        return Snapshot(summary, data);
    }

    public override async Task ApplyAsync(TweakContext context)
    {
        var appx = context.Platform.Appx;
        var inventory = await appx.GetInventoryAsync(false, context.Token).ConfigureAwait(false);
        var (installed, provisioned) = Find(inventory, context.Options.ProtectedApps);
        var blocked = inventory.Installed.Where(p => Matches(p.Name) && context.Options.ProtectedApps.IsProtected(p.Name)).Select(p => p.Name).Distinct().ToList();
        if (blocked.Count > 0)
        {
            context.Log.Warn($"Skipped protected package(s): {string.Join(", ", blocked)}");
        }

        if (installed.Count == 0 && provisioned.Count == 0)
        {
            return;
        }

        var nonRemovable = installed.Where(p => p.NonRemovable).ToList();
        if (nonRemovable.Count > 0)
        {
            throw new InvalidOperationException($"{string.Join(", ", nonRemovable.Select(p => p.Name))} is marked as non-removable by Windows.");
        }

        await appx.RemoveAsync(
            installed.Select(p => p.PackageFullName).ToList(),
            provisioned.Select(p => p.PackageName).ToList(),
            context.Options.AppxScope,
            context.Token).ConfigureAwait(false);

        foreach (var family in installed.Select(p => p.PackageFamilyName).Concat(provisioned.Select(p => FamilyFromPackageName(p.PackageName))).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            context.Registry.CreateKey(RegHive.LocalMachine, $"{DeprovisionedKey}\\{family}");
        }

        var after = await appx.GetInventoryAsync(true, context.Token).ConfigureAwait(false);
        var (stillInstalled, _) = Find(after, context.Options.ProtectedApps);
        if (stillInstalled.Count > 0)
        {
            throw new InvalidOperationException($"{PackageName} is still installed after removal. Windows may require a restart to finish removing it.");
        }
    }

    public override async Task RestoreAsync(TweakContext context, ActionSnapshot snapshot)
    {
        var appx = context.Platform.Appx;
        var failures = new List<string>();
        var families = (snapshot.Data["families"] as JsonArray ?? new JsonArray()).OfType<JsonObject>().ToList();
        foreach (var entry in families)
        {
            var family = entry["family"]?.GetValue<string>();
            if (string.IsNullOrEmpty(family))
            {
                continue;
            }

            if (entry["deprovisionedKeyExisted"]?.GetValue<bool>() != true)
            {
                context.Registry.DeleteKeyTree(RegHive.LocalMachine, $"{DeprovisionedKey}\\{family}");
            }
        }

        var wasInstalled = (snapshot.Data["installed"] as JsonArray ?? new JsonArray()).OfType<JsonObject>()
            .Select(o => o["family"]?.GetValue<string>())
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (wasInstalled.Count == 0)
        {
            wasInstalled = families.Select(o => o["family"]?.GetValue<string>()).OfType<string>().ToList();
        }

        foreach (var family in wasInstalled)
        {
            context.Token.ThrowIfCancellationRequested();
            if (await appx.TryRegisterAsync(family, context.Token).ConfigureAwait(false))
            {
                context.Log.Info($"Re-registered {family}.");
                continue;
            }

            if (StoreProductId is not null && await appx.TryInstallFromStoreAsync(StoreProductId, context.Token).ConfigureAwait(false))
            {
                context.Log.Info($"Reinstalled {family} from the Microsoft Store.");
                continue;
            }

            appx.OpenStorePage(family);
            failures.Add(family);
        }

        await appx.GetInventoryAsync(true, context.Token).ConfigureAwait(false);
        if (failures.Count > 0)
        {
            throw new InvalidOperationException(
                $"{string.Join(", ", failures)} could not be reinstalled automatically. The Microsoft Store page was opened so you can install it with one click.");
        }
    }

    public override async Task RevertToDefaultAsync(TweakContext context)
    {
        if (StoreProductId is not null)
        {
            if (!await context.Platform.Appx.TryInstallFromStoreAsync(StoreProductId, context.Token).ConfigureAwait(false))
            {
                throw new InvalidOperationException($"{PackageName} could not be installed from the Microsoft Store.");
            }

            await context.Platform.Appx.GetInventoryAsync(true, context.Token).ConfigureAwait(false);
        }
        else
        {
            context.Log.Warn($"No backup and no Store product id for {PackageName}; reinstall it from the Microsoft Store manually.");
        }
    }

    private (List<AppxPackageInfo> Installed, List<ProvisionedPackageInfo> Provisioned) Find(AppxInventory inventory, ProtectedApps protectedApps)
    {
        var installed = inventory.Installed.Where(p => Matches(p.Name) && !protectedApps.IsProtected(p.Name)).ToList();
        var provisioned = inventory.Provisioned.Where(p => Matches(p.DisplayName) && !protectedApps.IsProtected(p.DisplayName)).ToList();
        return (installed, provisioned);
    }

    [GeneratedRegex(@"^[A-Za-z0-9.\-_]+$")]
    private static partial Regex NameRegex();
}
