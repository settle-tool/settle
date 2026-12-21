using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Settle.Windows;

[SupportedOSPlatform("windows")]
internal sealed partial class WindowsRegistry : IRegistry
{
    public bool KeyExists(RegistryRoot root, string key)
    {
        using var opened = Open(root).OpenSubKey(key);
        return opened is not null;
    }

    public IReadOnlyList<string> ValueNames(RegistryRoot root, string key)
    {
        using var opened = Open(root).OpenSubKey(key);
        return opened?.GetValueNames() ?? [];
    }

    public IReadOnlyList<string> SubKeyNames(RegistryRoot root, string key)
    {
        using var opened = Open(root).OpenSubKey(key);
        return opened?.GetSubKeyNames() ?? [];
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

    public void DeleteKey(RegistryRoot root, string key) => Open(root).DeleteSubKeyTree(key, throwOnMissingSubKey: false);

    public IDisposable LoadHive(string file, string name)
    {
        Privileges.Enable("SeBackupPrivilege", "SeRestorePrivilege");
        using (var leftover = Registry.Users.OpenSubKey(name))
        {
            if (leftover is not null)
                Unload(name);
        }
        var error = RegLoadKeyW(Users, name, file);
        if (error != 0)
        {
            throw new IOException(error == SharingViolation
                ? $"Cannot load {file}, because another program has it loaded. Unload it (reg unload), then run settle again."
                : $"Cannot load {file}: {new Win32Exception(error).Message}");
        }
        return new Loaded(name);
    }

    static void Unload(string name)
    {
        var error = RegUnLoadKeyW(Users, name);
        if (error != 0)
            throw new IOException($@"Cannot unload HKU\{name}: {new Win32Exception(error).Message}");
    }

    sealed class Loaded(string name) : IDisposable
    {
        bool unloaded;

        public void Dispose()
        {
            if (unloaded)
                return;
            unloaded = true;
            Unload(name);
        }
    }

    const int SharingViolation = 32;
    static readonly nint Users = unchecked((int)0x80000003); // HKEY_USERS

    [LibraryImport("advapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int RegLoadKeyW(nint key, string subKey, string file);

    [LibraryImport("advapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int RegUnLoadKeyW(nint key, string subKey);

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
