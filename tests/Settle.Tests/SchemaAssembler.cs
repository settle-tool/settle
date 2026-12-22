using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Settle.Files;

namespace Settle.Tests;

/// <param name="Properties">The keys the fragment adds to its file type's schema.</param>
internal sealed record SchemaFragment(string Path, string FileType, JsonObject Properties);

/// <summary>
/// Assembles each file type's schema from the features' schema fragments. This is test code: the
/// assembled schemas are committed, and a test fails when they are stale.
/// </summary>
internal static class SchemaAssembler
{
    const string Draft07 = "http://json-schema.org/draft-07/schema#";

    static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        IndentSize = 2,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // schemas are files, not HTML
    };

    public static IReadOnlyDictionary<string, JsonObject> AssembleAll(string repositoryRoot)
    {
        var fragments = Directory
            .EnumerateFiles(Path.Combine(repositoryRoot, "src", "Settle", "Features"), "*.schema.json", SearchOption.AllDirectories)
            .Where(p => Path.GetFileName(p) != "fragment.schema.json")
            .Order(StringComparer.Ordinal)
            .Select(Read)
            .ToList();
        foreach (var unknown in fragments.Where(f => FileType.All.All(t => t.Name != f.FileType)))
            throw new InvalidDataException($"{unknown.Path}: unknown fileType '{unknown.FileType}'.");
        return FileType.All.ToDictionary(t => t.Name, t => Assemble(t, [.. fragments.Where(f => f.FileType == t.Name)]));
    }

    static SchemaFragment Read(string path)
    {
        var root = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        return new SchemaFragment(
            path,
            (string?)root["fileType"] ?? throw new InvalidDataException($"{path}: missing fileType."),
            root["properties"]?.AsObject() ?? throw new InvalidDataException($"{path}: missing properties."));
    }

    public static JsonObject Assemble(FileType type, IReadOnlyList<SchemaFragment> fragments)
    {
        var properties = new JsonObject();
        foreach (var fragment in fragments)
        {
            // Before merging, so that one feature's sources for a shared group never pass for another's.
            CheckSources(fragment.Properties, covered: false);
            Merge(properties, fragment.Properties, prefix: "", fragment.Path);
        }

        return new JsonObject
        {
            ["$schema"] = Draft07,
            ["$id"] = type.SchemaUrl,
            ["title"] = $"settle {type.Name} settings",
            ["type"] = "object",
            ["properties"] = Finish(properties, isRoot: true, type),
            ["required"] = new JsonArray("$schema"),
            ["additionalProperties"] = false,
        };
    }

    /// <summary>Adds a fragment's keys. Groups merge; a key defined twice is an error.</summary>
    static void Merge(JsonObject into, JsonObject from, string prefix, string source)
    {
        foreach (var (name, node) in from)
        {
            var key = prefix + name;
            var definition = node!.AsObject();
            if (into[name] is not JsonObject existing)
            {
                into[name] = definition.DeepClone();
                continue;
            }
            if (existing["properties"] is JsonObject existingProperties && definition["properties"] is JsonObject newProperties)
            {
                Merge(existingProperties, newProperties, key + ".", source);
                MergeDescription(existing, definition, key, source);
                MergeSources(existing, definition);
            }
            else
                throw new InvalidDataException($"{source}: '{key}' is already defined by another fragment.");
        }
    }

    /// <summary>Takes a group's description from whichever fragment has one. Two different ones are an error.</summary>
    static void MergeDescription(JsonObject into, JsonObject from, string key, string source)
    {
        if ((string?)from["markdownDescription"] is not { } description)
            return;
        if ((string?)into["markdownDescription"] is { } existing && existing != description)
            throw new InvalidDataException($"{source}: another fragment already describes '{key}' differently.");
        into["markdownDescription"] = description;
    }

    /// <summary>Adds one fragment's sources for a group to those of the fragments before it.</summary>
    static void MergeSources(JsonObject into, JsonObject from)
    {
        if (from["x-settle"]?["sources"] is not JsonArray sources)
            return;
        if (into["x-settle"]?["sources"] is not JsonArray existing)
        {
            into["x-settle"] = from["x-settle"]!.DeepClone();
            return;
        }
        foreach (var source in sources)
            existing.Add(source!.DeepClone());
    }

    /// <summary>Checks every key, closes every group to unknown keys, and sorts keys for stable diffs.</summary>
    static JsonObject Finish(JsonObject properties, bool isRoot, FileType type, string prefix = "")
    {
        var finished = new JsonObject();
        if (isRoot)
            finished["$schema"] = new JsonObject { ["const"] = type.SchemaUrl };
        foreach (var (name, node) in properties.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var key = prefix + name;
            var definition = node!.AsObject().DeepClone().AsObject();
            if (definition["properties"] is JsonObject children)
            {
                definition["type"] = "object";
                definition["properties"] = Finish(children, isRoot: false, type, key + ".");
                definition["additionalProperties"] = false;
            }
            else
            {
                CheckLeaf(key, definition);
                definition["description"] ??= (string?)definition["markdownDescription"];
            }
            finished[name] = definition;
        }
        return finished;
    }

    /// <summary>Checks that every key has sources: its own, or those of a group it is in.</summary>
    static void CheckSources(JsonObject properties, bool covered, string prefix = "")
    {
        foreach (var (name, node) in properties)
        {
            var key = prefix + name;
            var sourced = covered || node!["x-settle"]?["sources"] is JsonArray { Count: > 0 };
            if (node!["properties"] is JsonObject children)
                CheckSources(children, sourced, key + ".");
            else if (!sourced)
                throw new InvalidDataException($"'{key}' needs x-settle sources, its own or its group's.");
        }
    }

    static void CheckLeaf(string key, JsonObject leaf)
    {
        if (leaf["type"] is null && leaf["enum"] is null)
            throw new InvalidDataException($"'{key}' needs a type or an enum.");
        if (string.IsNullOrWhiteSpace((string?)leaf["markdownDescription"]))
            throw new InvalidDataException($"'{key}' needs a markdownDescription.");
        if (leaf["x-settle"] is not JsonObject settle)
            throw new InvalidDataException($"'{key}' needs x-settle.");
        CheckManual(key, leaf["type"], settle["manual"] as JsonObject);
    }

    /// <summary>Checks the steps, which a boolean may have for each of its values instead of once.</summary>
    static void CheckManual(string key, JsonNode? type, JsonObject? manual)
    {
        var perValue = (string?)type == "boolean" && manual is not null && (manual.ContainsKey("false") || manual.ContainsKey("true"));
        foreach (var steps in perValue ? [manual!["false"], manual["true"]] : (JsonNode?[])[manual])
        {
            if (steps?["steps"] is not JsonArray { Count: > 0 })
                throw new InvalidDataException($"'{key}' needs x-settle manual steps.");
            if (steps["automationId"] is { } id && string.IsNullOrWhiteSpace((string?)id))
                throw new InvalidDataException($"'{key}' has a blank automationId.");
        }
    }

    public static string Serialize(JsonObject schema) => schema.ToJsonString(WriteOptions) + "\n";

    /// <summary>Every setting in a schema, by its dotted key.</summary>
    public static IEnumerable<KeyValuePair<string, JsonObject>> Leaves(JsonObject schema) =>
        LeavesOf(schema["properties"]!.AsObject(), prefix: "");

    static IEnumerable<KeyValuePair<string, JsonObject>> LeavesOf(JsonObject properties, string prefix)
    {
        foreach (var (name, node) in properties)
        {
            if (prefix.Length == 0 && name == "$schema")
                continue;
            var definition = node!.AsObject();
            if (definition["properties"] is JsonObject children)
            {
                foreach (var leaf in LeavesOf(children, prefix + name + "."))
                    yield return leaf;
            }
            else
            {
                yield return new(prefix + name, definition);
            }
        }
    }
}

internal static class Repository
{
    public static string Root { get; } = Find();

    static string Find()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "settle.slnx")))
                return dir.FullName;
        }
        throw new DirectoryNotFoundException("Cannot find the repository root (settle.slnx).");
    }
}
