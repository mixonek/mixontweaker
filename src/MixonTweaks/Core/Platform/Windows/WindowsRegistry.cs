using Microsoft.Win32;

namespace MixonTweaks.Core.Platform.Windows;

/// <summary>The real Windows registry (64-bit view).</summary>
public sealed class WindowsRegistry : IRegistry
{
    public bool KeyExists(RegHive hive, string path)
    {
        using var root = Root(hive);
        using var key = root.OpenSubKey(path, false);
        return key is not null;
    }

    public RegValue? GetValue(RegHive hive, string path, string name)
    {
        using var root = Root(hive);
        using var key = root.OpenSubKey(path, false);
        if (key is null)
        {
            return null;
        }

        var raw = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (raw is null)
        {
            return null;
        }

        var kind = key.GetValueKind(name);
        return kind switch
        {
            RegistryValueKind.String => RegValue.Sz(raw as string ?? string.Empty),
            RegistryValueKind.ExpandString => RegValue.ExpandSz(raw as string ?? string.Empty),
            RegistryValueKind.MultiString => RegValue.Multi(raw as string[] ?? Array.Empty<string>()),
            RegistryValueKind.DWord => RegValue.DWord(unchecked((uint)Convert.ToInt32(raw, System.Globalization.CultureInfo.InvariantCulture))),
            RegistryValueKind.QWord => RegValue.QWord(Convert.ToInt64(raw, System.Globalization.CultureInfo.InvariantCulture)),
            _ => RegValue.Binary(raw as byte[] ?? Array.Empty<byte>()),
        };
    }

    public void SetValue(RegHive hive, string path, string name, RegValue value)
    {
        using var root = Root(hive);
        using var key = root.CreateSubKey(path, true)
            ?? throw new InvalidOperationException($"Registry key {RegPath.Full(hive, path)} could not be created.");
        switch (value.Kind)
        {
            case RegKind.DWord:
                key.SetValue(name, unchecked((int)(uint)value.Number), RegistryValueKind.DWord);
                break;
            case RegKind.QWord:
                key.SetValue(name, value.Number, RegistryValueKind.QWord);
                break;
            case RegKind.String:
                key.SetValue(name, value.Text ?? string.Empty, RegistryValueKind.String);
                break;
            case RegKind.ExpandString:
                key.SetValue(name, value.Text ?? string.Empty, RegistryValueKind.ExpandString);
                break;
            case RegKind.MultiString:
                key.SetValue(name, value.Lines ?? Array.Empty<string>(), RegistryValueKind.MultiString);
                break;
            default:
                key.SetValue(name, value.Bytes ?? Array.Empty<byte>(), RegistryValueKind.Binary);
                break;
        }
    }

    public bool DeleteValue(RegHive hive, string path, string name)
    {
        using var root = Root(hive);
        using var key = root.OpenSubKey(path, true);
        if (key is null || !key.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        key.DeleteValue(name, false);
        return true;
    }

    public void CreateKey(RegHive hive, string path)
    {
        using var root = Root(hive);
        using var key = root.CreateSubKey(path, true);
    }

    public void DeleteKeyTree(RegHive hive, string path)
    {
        using var root = Root(hive);
        var parent = RegPath.Parent(path);
        if (parent is null)
        {
            root.DeleteSubKeyTree(path, false);
            return;
        }

        using var parentKey = root.OpenSubKey(parent, true);
        parentKey?.DeleteSubKeyTree(path[(parent.Length + 1)..], false);
    }

    public IReadOnlyList<string> GetSubKeyNames(RegHive hive, string path)
    {
        using var root = Root(hive);
        using var key = root.OpenSubKey(path, false);
        return key?.GetSubKeyNames() ?? Array.Empty<string>();
    }

    public IReadOnlyList<string> GetValueNames(RegHive hive, string path)
    {
        using var root = Root(hive);
        using var key = root.OpenSubKey(path, false);
        return key?.GetValueNames() ?? Array.Empty<string>();
    }

    private static RegistryKey Root(RegHive hive) => hive switch
    {
        RegHive.LocalMachine => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64),
        RegHive.CurrentUser => RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64),
        RegHive.Users => RegistryKey.OpenBaseKey(RegistryHive.Users, RegistryView.Registry64),
        _ => RegistryKey.OpenBaseKey(RegistryHive.ClassesRoot, RegistryView.Registry64),
    };
}
