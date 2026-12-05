using System.Text.Json.Nodes;
using MixonTweaks.Core.Platform;

namespace MixonTweaks.Core.Engine.Actions;

/// <summary>Sets a registry value of any type.</summary>
public sealed class RegistryValueAction : TweakAction
{
    public RegistryValueAction(RegHive hive, string path, string name, RegValue value, RegValue? windowsDefault = null)
    {
        Hive = hive;
        Path = path;
        Name = name;
        Value = value;
        WindowsDefault = windowsDefault;
    }

    public RegHive Hive { get; }

    public string Path { get; }

    public string Name { get; }

    public RegValue Value { get; }

    /// <summary>Value restored by "revert" when no backup exists. Null means the value is deleted.</summary>
    public RegValue? WindowsDefault { get; }

    /// <summary>When true the action is "not available" if the key does not exist (nothing is created).</summary>
    public bool RequireKeyExists { get; init; }

    public override string Signature => $"reg|{Hive}|{Path}|{Name}".ToLowerInvariant();

    public override string KindLabel => "Registry";

    protected override IReadOnlyList<string>? StateKeys { get; } = new[] { "existed", "value" };

    private string ValueLabel => Name.Length == 0 ? "(Default)" : Name;

    public override string Describe() => $"{RegPath.Full(Hive, Path)}  {ValueLabel} = {Value.Display()}";

    public override string DescribeRevert() => WindowsDefault is null
        ? "Restores the previous value, or deletes it (and keys MixonTweaks created) if it did not exist."
        : $"Restores the previous value (Windows default: {WindowsDefault.Display()}).";

    public override Task<ActionState> DetectAsync(TweakContext context)
    {
        if (RequireKeyExists && !context.Registry.KeyExists(Hive, Path))
        {
            return Task.FromResult(ActionState.Unavailable($"{RegPath.Full(Hive, Path)} does not exist"));
        }

        var current = context.Registry.GetValue(Hive, Path, Name);
        return Task.FromResult(ActionState.From(Value.Equals(current)));
    }

    public override Task<ActionSnapshot> CaptureAsync(TweakContext context)
    {
        var current = context.Registry.GetValue(Hive, Path, Name);
        var data = new JsonObject { ["existed"] = current is not null };
        if (current is not null)
        {
            data["value"] = current.ToJson();
        }

        var firstMissing = RegPath.FirstMissing(context.Registry, Hive, Path);
        if (firstMissing is not null)
        {
            data["firstMissingKey"] = firstMissing;
        }

        return Task.FromResult(Snapshot($"{RegPath.Full(Hive, Path)}\\{ValueLabel} = {current?.Display() ?? "(not set)"}", data));
    }

    public override Task ApplyAsync(TweakContext context)
    {
        context.Registry.SetValue(Hive, Path, Name, Value);
        return Task.CompletedTask;
    }

    public override Task RestoreAsync(TweakContext context, ActionSnapshot snapshot)
    {
        var data = snapshot.Data;
        if (data["existed"]?.GetValue<bool>() == true && data["value"] is JsonNode valueNode)
        {
            context.Registry.SetValue(Hive, Path, Name, RegValue.FromJson(valueNode));
        }
        else
        {
            context.Registry.DeleteValue(Hive, Path, Name);
        }

        if (data["firstMissingKey"]?.GetValue<string>() is { } firstMissing)
        {
            RegPath.PruneEmpty(context.Registry, Hive, Path, firstMissing);
        }

        return Task.CompletedTask;
    }

    public override Task RevertToDefaultAsync(TweakContext context)
    {
        if (WindowsDefault is null)
        {
            context.Registry.DeleteValue(Hive, Path, Name);
        }
        else
        {
            context.Registry.SetValue(Hive, Path, Name, WindowsDefault);
        }

        return Task.CompletedTask;
    }
}

/// <summary>Deletes a registry value.</summary>
public sealed class RegistryDeleteValueAction : TweakAction
{
    public RegistryDeleteValueAction(RegHive hive, string path, string name, RegValue? windowsDefault = null)
    {
        Hive = hive;
        Path = path;
        Name = name;
        WindowsDefault = windowsDefault;
    }

    public RegHive Hive { get; }

    public string Path { get; }

    public string Name { get; }

    public RegValue? WindowsDefault { get; }

    public override string Signature => $"reg|{Hive}|{Path}|{Name}".ToLowerInvariant();

    public override string KindLabel => "Registry";

    protected override IReadOnlyList<string>? StateKeys { get; } = new[] { "existed", "value" };

    public override string Describe() => $"{RegPath.Full(Hive, Path)}  {(Name.Length == 0 ? "(Default)" : Name)} – value deleted";

    public override string DescribeRevert() => "Writes the deleted value back with its original type and data.";

    public override Task<ActionState> DetectAsync(TweakContext context) =>
        Task.FromResult(ActionState.From(context.Registry.GetValue(Hive, Path, Name) is null));

    public override Task<ActionSnapshot> CaptureAsync(TweakContext context)
    {
        var current = context.Registry.GetValue(Hive, Path, Name);
        var data = new JsonObject { ["existed"] = current is not null };
        if (current is not null)
        {
            data["value"] = current.ToJson();
        }

        return Task.FromResult(Snapshot($"{RegPath.Full(Hive, Path)}\\{Name} = {current?.Display() ?? "(not set)"}", data));
    }

    public override Task ApplyAsync(TweakContext context)
    {
        context.Registry.DeleteValue(Hive, Path, Name);
        return Task.CompletedTask;
    }

    public override Task RestoreAsync(TweakContext context, ActionSnapshot snapshot)
    {
        if (snapshot.Data["existed"]?.GetValue<bool>() == true && snapshot.Data["value"] is JsonNode node)
        {
            context.Registry.SetValue(Hive, Path, Name, RegValue.FromJson(node));
        }

        return Task.CompletedTask;
    }

    public override Task RevertToDefaultAsync(TweakContext context)
    {
        if (WindowsDefault is not null)
        {
            context.Registry.SetValue(Hive, Path, Name, WindowsDefault);
        }

        return Task.CompletedTask;
    }
}

/// <summary>Deletes a registry key including all sub keys. The full tree is stored in the backup.</summary>
public sealed class RegistryDeleteKeyAction : TweakAction
{
    private const int MaxValues = 5000;

    public RegistryDeleteKeyAction(RegHive hive, string path)
    {
        Hive = hive;
        Path = path;
    }

    public RegHive Hive { get; }

    public string Path { get; }

    public override string Signature => $"regkey|{Hive}|{Path}".ToLowerInvariant();

    public override string KindLabel => "Registry";

    public override string Describe() => $"{RegPath.Full(Hive, Path)} – key deleted";

    public override string DescribeRevert() => "Recreates the key with all of its original values and sub keys.";

    public override Task<ActionState> DetectAsync(TweakContext context) =>
        Task.FromResult(ActionState.From(!context.Registry.KeyExists(Hive, Path)));

    public override Task<ActionSnapshot> CaptureAsync(TweakContext context)
    {
        var exists = context.Registry.KeyExists(Hive, Path);
        var data = new JsonObject { ["existed"] = exists };
        var count = 0;
        if (exists)
        {
            data["tree"] = ExportTree(context.Registry, Hive, Path, 0, ref count);
        }

        return Task.FromResult(Snapshot($"{RegPath.Full(Hive, Path)} {(exists ? $"exists ({count} values)" : "does not exist")}", data));
    }

    public override Task ApplyAsync(TweakContext context)
    {
        context.Registry.DeleteKeyTree(Hive, Path);
        return Task.CompletedTask;
    }

    public override Task RestoreAsync(TweakContext context, ActionSnapshot snapshot)
    {
        if (snapshot.Data["existed"]?.GetValue<bool>() == true && snapshot.Data["tree"] is JsonObject tree)
        {
            ImportTree(context.Registry, Hive, Path, tree);
        }

        return Task.CompletedTask;
    }

    public override Task RevertToDefaultAsync(TweakContext context)
    {
        context.Log.Warn($"No backup exists for {RegPath.Full(Hive, Path)}; a deleted key can only be restored from a backup.");
        return Task.CompletedTask;
    }

    internal static JsonObject ExportTree(IRegistry registry, RegHive hive, string path, int depth, ref int count)
    {
        var values = new JsonObject();
        foreach (var name in registry.GetValueNames(hive, path))
        {
            if (count >= MaxValues)
            {
                break;
            }

            var value = registry.GetValue(hive, path, name);
            if (value is not null)
            {
                values[name] = value.ToJson();
                count++;
            }
        }

        var keys = new JsonObject();
        if (depth < 12)
        {
            foreach (var sub in registry.GetSubKeyNames(hive, path))
            {
                keys[sub] = ExportTree(registry, hive, $"{path}\\{sub}", depth + 1, ref count);
            }
        }

        return new JsonObject { ["values"] = values, ["keys"] = keys };
    }

    internal static void ImportTree(IRegistry registry, RegHive hive, string path, JsonObject tree)
    {
        registry.CreateKey(hive, path);
        if (tree["values"] is JsonObject values)
        {
            foreach (var pair in values)
            {
                if (pair.Value is not null)
                {
                    registry.SetValue(hive, path, pair.Key, RegValue.FromJson(pair.Value));
                }
            }
        }

        if (tree["keys"] is JsonObject keys)
        {
            foreach (var pair in keys)
            {
                if (pair.Value is JsonObject child)
                {
                    ImportTree(registry, hive, $"{path}\\{pair.Key}", child);
                }
            }
        }
    }
}

/// <summary>Sets a value in every sub key of a key (e.g. every network interface).</summary>
public sealed class RegistryEachSubkeyAction : TweakAction
{
    public RegistryEachSubkeyAction(RegHive hive, string basePath, string name, RegValue value, string? subkeyPrefix = null)
    {
        Hive = hive;
        BasePath = basePath;
        Name = name;
        Value = value;
        SubkeyPrefix = subkeyPrefix;
    }

    public RegHive Hive { get; }

    public string BasePath { get; }

    public string Name { get; }

    public RegValue Value { get; }

    public string? SubkeyPrefix { get; }

    public override string Signature => $"regeach|{Hive}|{BasePath}|{Name}".ToLowerInvariant();

    public override string KindLabel => "Registry";

    public override string Describe() =>
        $"{RegPath.Full(Hive, BasePath)}\\{(SubkeyPrefix is null ? "<every sub key>" : $"{SubkeyPrefix}<every matching sub key>")}  {Name} = {Value.Display()}";

    public override string DescribeRevert() => "Restores the previous value in every sub key (deletes it where it did not exist).";

    private IReadOnlyList<string> Targets(IRegistry registry) => registry.GetSubKeyNames(Hive, BasePath)
        .Where(k => SubkeyPrefix is null || k.StartsWith(SubkeyPrefix, StringComparison.OrdinalIgnoreCase))
        .ToList();

    public override Task<ActionState> DetectAsync(TweakContext context)
    {
        var targets = Targets(context.Registry);
        if (targets.Count == 0)
        {
            return Task.FromResult(ActionState.Unavailable("No matching sub keys"));
        }

        var applied = targets.All(k => Value.Equals(context.Registry.GetValue(Hive, $"{BasePath}\\{k}", Name)));
        return Task.FromResult(ActionState.From(applied));
    }

    public override Task<ActionSnapshot> CaptureAsync(TweakContext context)
    {
        var entries = new JsonObject();
        var parts = new List<string>();
        foreach (var key in Targets(context.Registry))
        {
            var current = context.Registry.GetValue(Hive, $"{BasePath}\\{key}", Name);
            entries[key] = current?.ToJson();
            parts.Add($"{key}: {current?.Display() ?? "(not set)"}");
        }

        return Task.FromResult(Snapshot($"{RegPath.Full(Hive, BasePath)}\\*\\{Name}: {string.Join("; ", parts)}", new JsonObject { ["entries"] = entries }));
    }

    public override Task ApplyAsync(TweakContext context)
    {
        foreach (var key in Targets(context.Registry))
        {
            context.Registry.SetValue(Hive, $"{BasePath}\\{key}", Name, Value);
        }

        return Task.CompletedTask;
    }

    public override Task RestoreAsync(TweakContext context, ActionSnapshot snapshot)
    {
        var entries = snapshot.Data["entries"] as JsonObject ?? new JsonObject();
        foreach (var key in Targets(context.Registry))
        {
            var path = $"{BasePath}\\{key}";
            if (entries.TryGetPropertyValue(key, out var node) && node is not null)
            {
                context.Registry.SetValue(Hive, path, Name, RegValue.FromJson(node));
            }
            else
            {
                context.Registry.DeleteValue(Hive, path, Name);
            }
        }

        return Task.CompletedTask;
    }

    public override Task RevertToDefaultAsync(TweakContext context)
    {
        foreach (var key in Targets(context.Registry))
        {
            context.Registry.DeleteValue(Hive, $"{BasePath}\\{key}", Name);
        }

        return Task.CompletedTask;
    }
}
