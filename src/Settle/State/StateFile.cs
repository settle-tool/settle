using System.Text;
using System.Text.Json;
using Settle.Settings;

namespace Settle.State;

/// <summary>
/// The state of one file type or browser profile: the stored value of each key before settle first changed it, and the value settle last
/// wrote. The keys of <see cref="Applied"/> are the tracked keys; a tracked key missing from <see cref="Original"/>
/// was absent.
/// </summary>
internal sealed class StateFile(StateTarget target, string path)
{
    public StateTarget Target { get; } = target;
    public string Path { get; } = path;
    public Dictionary<Setting, Value> Original { get; } = [];
    public Dictionary<Setting, Value> Applied { get; } = [];

    /// <summary>Records a write. A key already tracked keeps its first original.</summary>
    /// <param name="stored">The stored value before the write, or null if the storage was absent.</param>
    public void Record(Setting setting, Value? stored, Value written)
    {
        if (!Applied.ContainsKey(setting) && stored is not null)
            Original[setting] = stored;
        Applied[setting] = written;
    }

    public void Drop(Setting setting)
    {
        Original.Remove(setting);
        Applied.Remove(setting);
    }

    /// <summary>The file's text: two settings files, keys in catalog order, UTF-8 without a byte order mark.</summary>
    public string ToJson()
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            writer.WriteStartObject();
            writer.WritePropertyName("original");
            WriteSection(writer, Original);
            writer.WritePropertyName("applied");
            WriteSection(writer, Applied);
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buffer.ToArray()) + "\n";
    }

    void WriteSection(Utf8JsonWriter writer, Dictionary<Setting, Value> values)
    {
        var root = new Group();
        foreach (var setting in Catalog.All.Where(values.ContainsKey))
        {
            var group = root;
            var parts = setting.Key.Split('.');
            foreach (var part in parts[..^1])
                group = group.Child(part);
            group.Members.Add((parts[^1], values[setting]));
        }
        writer.WriteStartObject();
        writer.WriteString("$schema", Target.Type.SchemaUrl);
        root.WriteMembers(writer);
        writer.WriteEndObject();
    }

    /// <summary>One object level of a settings file, in the order its keys were added.</summary>
    sealed class Group
    {
        public List<(string Name, object Member)> Members { get; } = [];

        public Group Child(string name)
        {
            if (Members.FirstOrDefault(m => m.Name == name).Member is Group existing)
                return existing;
            var group = new Group();
            Members.Add((name, group));
            return group;
        }

        public void WriteMembers(Utf8JsonWriter writer)
        {
            foreach (var (name, member) in Members)
            {
                writer.WritePropertyName(name);
                if (member is Group group)
                {
                    writer.WriteStartObject();
                    group.WriteMembers(writer);
                    writer.WriteEndObject();
                }
                else
                {
                    writer.WriteRawValue(((Value)member).ToJson());
                }
            }
        }
    }
}
