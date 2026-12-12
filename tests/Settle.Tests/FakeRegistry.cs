using Settle.Windows;

namespace Settle.Tests;

/// <summary>An in-memory registry. Key and value names compare case-insensitively, as in Windows.</summary>
internal sealed class FakeRegistry : IRegistry
{
    readonly Dictionary<(RegistryRoot, string), Dictionary<string, RegistryData>> keys = new(new KeyComparer());

    /// <summary>Every write and delete, in order, so tests can assert that nothing changed.</summary>
    public List<string> Changes { get; } = [];

    /// <summary>Makes writes and deletes fail as they do without permission.</summary>
    public bool FailWrites { get; set; }

    public void AddKey(RegistryRoot root, string key) => KeyValues(root, key);

    public void Set(RegistryValueName value, RegistryData data) => KeyValues(value.Root, value.Key)[value.Name] = data;

    public bool KeyExists(RegistryRoot root, string key) => keys.ContainsKey((root, key));

    public RegistryData? Read(RegistryValueName value) =>
        keys.TryGetValue((value.Root, value.Key), out var values) && values.TryGetValue(value.Name, out var data) ? data : null;

    public void Write(RegistryValueName value, RegistryData data)
    {
        if (FailWrites)
            throw new UnauthorizedAccessException("Access is denied.");
        Changes.Add($"set {value} = {data}");
        Set(value, data);
    }

    public void Delete(RegistryValueName value)
    {
        if (FailWrites)
            throw new UnauthorizedAccessException("Access is denied.");
        Changes.Add($"delete {value}");
        if (keys.TryGetValue((value.Root, value.Key), out var values))
            values.Remove(value.Name);
    }

    Dictionary<string, RegistryData> KeyValues(RegistryRoot root, string key)
    {
        if (!keys.TryGetValue((root, key), out var values))
            keys[(root, key)] = values = new(StringComparer.OrdinalIgnoreCase);
        return values;
    }

    sealed class KeyComparer : IEqualityComparer<(RegistryRoot Root, string Key)>
    {
        public bool Equals((RegistryRoot Root, string Key) x, (RegistryRoot Root, string Key) y) =>
            x.Root == y.Root && string.Equals(x.Key, y.Key, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((RegistryRoot Root, string Key) obj) =>
            HashCode.Combine(obj.Root, StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Key));
    }
}
