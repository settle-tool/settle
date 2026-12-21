using Settle.Windows;

namespace Settle.Tests;

/// <summary>An in-memory registry. Key and value names compare case-insensitively, as in Windows.</summary>
internal sealed class FakeRegistry : IRegistry
{
    readonly Dictionary<(RegistryRoot, string), Dictionary<string, RegistryData>> keys = new(new KeyComparer());

    /// <summary>The hives loaded under HKU now, by the name they are loaded as, and the file each came from.</summary>
    readonly Dictionary<string, string> loaded = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every name a hive was ever loaded as, so that touching one after it is unloaded fails the test.</summary>
    readonly HashSet<string> mounts = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every write and delete, in order, so tests can assert that nothing changed.</summary>
    public List<string> Changes { get; } = [];

    /// <summary>Makes writes and deletes fail as they do without permission.</summary>
    public bool FailWrites { get; set; }

    /// <summary>The hive files that exist. Their keys are set and read with the Hive methods.</summary>
    public HashSet<string> HiveFiles { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Hive files another program has loaded.</summary>
    public HashSet<string> HivesLoadedElsewhere { get; } = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyCollection<string> LoadedHives => loaded.Keys;

    public void AddKey(RegistryRoot root, string key) => KeyValues(root, key);

    public void Set(RegistryValueName value, RegistryData data) => KeyValues(value.Root, value.Key)[value.Name] = data;

    public bool KeyExists(RegistryRoot root, string key) => keys.ContainsKey(Resolve(root, key));

    public IReadOnlyList<string> ValueNames(RegistryRoot root, string key) =>
        keys.TryGetValue((root, key), out var values) ? [.. values.Keys] : [];

    public IReadOnlyList<string> SubKeyNames(RegistryRoot root, string key)
    {
        var (r, k) = Resolve(root, key);
        return [.. keys.Keys
            .Where(e => e.Item1 == r && e.Item2.StartsWith(k + @"\", StringComparison.OrdinalIgnoreCase))
            .Select(e => e.Item2[(k.Length + 1)..].Split('\\')[0])
            .Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    public void DeleteKey(RegistryRoot root, string key)
    {
        if (FailWrites)
            throw new UnauthorizedAccessException("Access is denied.");
        var (r, k) = Resolve(root, key);
        Changes.Add($@"delete key {RegistryValueName.RootName(r)}\{k}");
        foreach (var gone in keys.Keys.Where(e => e.Item1 == r
            && (string.Equals(e.Item2, k, StringComparison.OrdinalIgnoreCase) || e.Item2.StartsWith(k + @"\", StringComparison.OrdinalIgnoreCase))).ToList())
        {
            keys.Remove(gone);
        }
    }

    public RegistryData? Read(RegistryValueName value) =>
        keys.TryGetValue(Resolve(value.Root, value.Key), out var values) && values.TryGetValue(value.Name, out var data) ? data : null;

    public void Write(RegistryValueName value, RegistryData data)
    {
        if (FailWrites)
            throw new UnauthorizedAccessException("Access is denied.");
        var (root, key) = Resolve(value.Root, value.Key);
        Changes.Add($"set {value with { Root = root, Key = key }} = {data}");
        KeyValues(root, key)[value.Name] = data;
    }

    public void Delete(RegistryValueName value)
    {
        if (FailWrites)
            throw new UnauthorizedAccessException("Access is denied.");
        var (root, key) = Resolve(value.Root, value.Key);
        Changes.Add($"delete {value with { Root = root, Key = key }}");
        if (keys.TryGetValue((root, key), out var values))
            values.Remove(value.Name);
    }

    public IDisposable LoadHive(string file, string name)
    {
        if (!HiveFiles.Contains(file))
            throw new IOException($"Cannot load {file}: The system cannot find the file specified.");
        if (HivesLoadedElsewhere.Contains(file) || loaded.ContainsValue(file))
            throw new IOException($"Cannot load {file}, because another program has it loaded.");
        Assert.False(loaded.ContainsKey(name), $@"HKU\{name} is already loaded.");
        loaded[name] = file;
        mounts.Add(name);
        return new Loaded(loaded, name);
    }

    sealed class Loaded(Dictionary<string, string> loaded, string name) : IDisposable
    {
        public void Dispose() => loaded.Remove(name);
    }

    /// <summary>A value in a hive file, whether or not it is loaded.</summary>
    public static RegistryValueName InHive(string file, string key, string name) => new(RegistryRoot.Users, $@"{FileKey(file)}\{key}", name);

    public void AddHiveKey(string file, string key) => KeyValues(RegistryRoot.Users, $@"{FileKey(file)}\{key}");

    /// <summary>Where a hive file's keys are kept, loaded or not.</summary>
    static string FileKey(string file) => $"<{file}>";

    /// <summary>Maps a key in a loaded hive to its file's keys.</summary>
    (RegistryRoot, string) Resolve(RegistryRoot root, string key)
    {
        if (root != RegistryRoot.Users)
            return (root, key);
        var separator = key.IndexOf('\\', StringComparison.Ordinal);
        var top = separator < 0 ? key : key[..separator];
        if (loaded.TryGetValue(top, out var file))
            return (root, FileKey(file) + key[top.Length..]);
        Assert.False(mounts.Contains(top), $@"HKU\{top} is used after it was unloaded.");
        return (root, key);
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
