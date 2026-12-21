namespace Settle.Windows;

internal enum RegistryRoot
{
    CurrentUser,
    LocalMachine,

    /// <summary>Every loaded account's hive, each under its SID.</summary>
    Users,
}

/// <summary>One named value in one registry key.</summary>
internal readonly record struct RegistryValueName(RegistryRoot Root, string Key, string Name)
{
    public override string ToString() => $@"{RootName(Root)}\{Key}\{Name}";

    public static string RootName(RegistryRoot root) => root switch
    {
        RegistryRoot.CurrentUser => "HKCU",
        RegistryRoot.LocalMachine => "HKLM",
        _ => "HKU",
    };
}

internal abstract record RegistryData;

internal sealed record DwordData(uint Value) : RegistryData
{
    public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

internal sealed record QwordData(ulong Value) : RegistryData
{
    public override string ToString() => $"REG_QWORD {Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
}

internal sealed record StringData(string Value) : RegistryData
{
    public override string ToString() => $"REG_SZ \"{Value}\"";
}

internal sealed record BinaryData(byte[] Value) : RegistryData
{
    public bool Equals(BinaryData? other) => other is not null && Value.AsSpan().SequenceEqual(other.Value);
    public override int GetHashCode() => Value.Aggregate(0, HashCode.Combine);
    public override string ToString() => $"REG_BINARY {Convert.ToHexString(Value)}";
}

/// <summary>Data of a type settle never writes. Reading it means the storage is not as expected.</summary>
internal sealed record OtherData(string Kind) : RegistryData
{
    public override string ToString() => $"a {Kind} value";
}

/// <summary>The registry, so tests can supply an in-memory one.</summary>
internal interface IRegistry
{
    bool KeyExists(RegistryRoot root, string key);

    /// <returns>The names of the key's values, or none if the key does not exist.</returns>
    IReadOnlyList<string> ValueNames(RegistryRoot root, string key);

    /// <returns>The names of the key's subkeys, or none if the key does not exist.</returns>
    IReadOnlyList<string> SubKeyNames(RegistryRoot root, string key);

    /// <returns>The value's data, or null if the value does not exist.</returns>
    RegistryData? Read(RegistryValueName value);

    /// <summary>Writes the value, creating its key if needed.</summary>
    void Write(RegistryValueName value, RegistryData data);

    /// <summary>Deletes the value. Deleting a value that does not exist is not an error.</summary>
    void Delete(RegistryValueName value);

    /// <summary>Deletes the key with its values and subkeys. Deleting a key that does not exist is not an error.</summary>
    void DeleteKey(RegistryRoot root, string key);

    /// <summary>
    /// Loads a hive file under HKU, as reg load does, until the result is disposed, which saves and unloads it. A hive
    /// a crashed run left under the same name is unloaded first.
    /// </summary>
    /// <param name="name">The key under HKU to load it as.</param>
    /// <exception cref="IOException">The file does not exist, or another program has it loaded.</exception>
    IDisposable LoadHive(string file, string name);
}
