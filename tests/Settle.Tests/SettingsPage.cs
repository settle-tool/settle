using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace Settle.Tests;

/// <summary>
/// Writes docs/settings.md, which lists every key, from the assembled schemas. Like them, it is committed, and a test fails
/// when it is stale.
/// </summary>
internal static class SettingsPage
{
    const string Introduction = """
        <!-- Generated from the schemas by the tests. Do not edit it; see "Schema assembly" in DESIGN.md. -->
        # Settings

        Every key that a settings file can have, by file type. This is a reference, not a list of recommendations: some of these settings turn off security protections, and `false` under `apps` uninstalls an app along with its data. Name only the settings you want to change.

        A dot separates the levels of a key: `taskbar.search` is written as `"taskbar": { "search": "iconOnly" }`. The [README](../README.md) explains how to write and apply a file, and [DESIGN.md](../DESIGN.md#unsupported-settings) lists settings that settle cannot support.

        """;

    /// <param name="schemas">The assembled schemas by file type, in the order to list them.</param>
    public static string Write(IEnumerable<KeyValuePair<string, JsonObject>> schemas)
    {
        var page = new StringBuilder(Introduction.ReplaceLineEndings("\n"));
        foreach (var (fileType, schema) in schemas)
        {
            page.Append(CultureInfo.InvariantCulture, $"\n## {fileType}\n");
            WriteGroup(page, schema["properties"]!.AsObject(), prefix: "");
        }
        return page.ToString();
    }

    /// <summary>Writes a group's keys as a table, then each group in it that has a description under its own heading.</summary>
    static void WriteGroup(StringBuilder page, JsonObject properties, string prefix)
    {
        var rows = new List<string>();
        var described = new List<(string Key, JsonObject Group)>();
        Collect(properties, prefix, rows, described);

        if (rows.Count > 0)
        {
            page.Append("\n| Key | Values | What it sets |\n|---|---|---|\n");
            foreach (var row in rows)
                page.Append(row).Append('\n');
        }
        foreach (var (key, group) in described)
        {
            page.Append(CultureInfo.InvariantCulture, $"\n### {key}\n\n{(string?)group["markdownDescription"]}\n");
            WriteGroup(page, group["properties"]!.AsObject(), key + ".");
        }
    }

    /// <summary>Finds the rows of one table. The keys of a group without a description join those of its parent.</summary>
    static void Collect(JsonObject properties, string prefix, List<string> rows, List<(string Key, JsonObject Group)> described)
    {
        foreach (var (name, node) in properties)
        {
            if (prefix.Length == 0 && name == "$schema")
                continue;
            var key = prefix + name;
            var definition = node!.AsObject();
            if (definition["properties"] is not JsonObject children)
                rows.Add($"| `{key}` | {Values(definition)} | {Cell((string?)definition["markdownDescription"])} |");
            else if (definition["markdownDescription"] is not null)
                described.Add((key, definition));
            else
                Collect(children, key + ".", rows, described);
        }
    }

    static string Values(JsonObject leaf)
    {
        if (leaf["enum"] is JsonArray values)
            return string.Join(", ", values.Select(v => $"`{v!.ToJsonString()}`"));
        if ((string?)leaf["type"] == "boolean")
            return "`true`, `false`";
        if (leaf["examples"] is JsonArray { Count: > 0 } examples)
            return $"Text, such as `{examples[0]!.ToJsonString()}`";
        throw new InvalidDataException($"docs/settings.md cannot describe the values of a key of type '{leaf["type"]}'.");
    }

    /// <summary>A table's cell is one line, and a | would end it.</summary>
    static string Cell(string? text) =>
        text!.Replace("|", "\\|", StringComparison.Ordinal).Replace("\n", "<br>", StringComparison.Ordinal);
}
