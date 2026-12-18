using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Settle.Windows;

[SupportedOSPlatform("windows")]
internal sealed class WindowsRegistry : IRegistry
{
    public bool KeyExists(RegistryRoot root, string key)
    {
        using var opened = Open(root).OpenSubKey(key);
        return opened is not null;
    }

    public RegistryData? Read(RegistryValueName value)
    {
        using var key = Open(value.Root).OpenSubKey(value.Key);
        if (key?.GetValue(value.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not { } data)
            return null;
        return key.GetValueKind(value.Name) switch
        {
            RegistryValueKind.DWord => new DwordData(unchecked((uint)(int)data)),
            RegistryValueKind.QWord => new QwordData(unchecked((ulong)(long)data)),
            RegistryValueKind.String => new StringData((string)data),
            RegistryValueKind.Binary => new BinaryData((byte[])data),
            var kind => new OtherData(KindName(kind)),
        };
    }

    public void Write(RegistryValueName value, RegistryData data)
    {
        using var key = Open(value.Root).CreateSubKey(value.Key, writable: true);
        switch (data)
        {
            case DwordData dword:
                key.SetValue(value.Name, unchecked((int)dword.Value), RegistryValueKind.DWord);
                break;
            case QwordData qword:
                key.SetValue(value.Name, unchecked((long)qword.Value), RegistryValueKind.QWord);
                break;
            case StringData text:
                key.SetValue(value.Name, text.Value, RegistryValueKind.String);
                break;
            case BinaryData binary:
                key.SetValue(value.Name, binary.Value, RegistryValueKind.Binary);
                break;
            default:
                throw new ArgumentException($"settle does not write {data}.", nameof(data));
        }
    }

    public void Delete(RegistryValueName value)
    {
        using var key = Open(value.Root).OpenSubKey(value.Key, writable: true);
        key?.DeleteValue(value.Name, throwOnMissingValue: false);
    }

    static RegistryKey Open(RegistryRoot root) => root switch
    {
        RegistryRoot.CurrentUser => Registry.CurrentUser,
        RegistryRoot.LocalMachine => Registry.LocalMachine,
        _ => Registry.Users,
    };

    static string KindName(RegistryValueKind kind) => kind switch
    {
        RegistryValueKind.ExpandString => "REG_EXPAND_SZ",
        RegistryValueKind.MultiString => "REG_MULTI_SZ",
        _ => "REG_NONE",
    };
}
