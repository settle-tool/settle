using System.Text.Json.Nodes;
using Settle.Files;
using Settle.Settings;

namespace Settle.Tests;

public class SchemaTests
{
    public static TheoryData<string> FileTypes => [.. FileType.All.Select(t => t.Name)];

    static readonly IReadOnlyDictionary<string, JsonObject> Assembled = SchemaAssembler.AssembleAll(Repository.Root);

    [Theory]
    [MemberData(nameof(FileTypes))]
    public void Committed_schemas_match_the_fragments(string fileType)
    {
        var path = Path.Combine(Repository.Root, "schemas", fileType, $"v{FileType.SchemaVersion}.json");
        var expected = SchemaAssembler.Serialize(Assembled[fileType]);
        if (Environment.GetEnvironmentVariable("SETTLE_UPDATE_SCHEMAS") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, expected);
        }
        var committed = File.Exists(path) ? File.ReadAllText(path).ReplaceLineEndings("\n") : "";
        Assert.True(
            committed == expected,
            $"schemas/{fileType}/v{FileType.SchemaVersion}.json is stale. Regenerate it with: $env:SETTLE_UPDATE_SCHEMAS=1; dotnet test");
    }

    [Theory]
    [MemberData(nameof(FileTypes))]
    public void A_schema_identifies_its_file_type(string fileType)
    {
        var schema = Assembled[fileType];
        var url = FileType.All.Single(t => t.Name == fileType).SchemaUrl;
        Assert.Equal(url, (string?)schema["$id"]);
        Assert.Equal(url, (string?)schema["properties"]!["$schema"]!["const"]);
        Assert.False((bool?)schema["additionalProperties"]);
    }

    [Fact]
    public void Every_schema_leaf_has_exactly_one_setting_that_accepts_the_same_values()
    {
        foreach (var (fileType, schema) in Assembled)
        {
            foreach (var (key, leaf) in SchemaAssembler.Leaves(schema))
            {
                var owners = Catalog.All.Where(s => s.FileType.Name == fileType && s.Key == key).ToList();
                var owner = Assert.Single(owners);
                Assert.Equal(owner.Type.SchemaType, (string?)leaf["type"]);
                Assert.Equal(owner.Type.SchemaEnum, (leaf["enum"] as JsonArray)?.Select(v => v!.ToJsonString()));
                Assert.Equal(owner.Type.Pattern, (string?)leaf["pattern"]);
                Assert.Equal(owner.Type.MaxLength, (int?)leaf["maxLength"]);
            }
        }
    }

    [Fact]
    public void The_schema_says_which_settings_sync()
    {
        foreach (var (fileType, schema) in Assembled)
        {
            foreach (var (key, leaf) in SchemaAssembler.Leaves(schema))
            {
                var owner = Catalog.All.Single(s => s.FileType.Name == fileType && s.Key == key);
                Assert.Equal(owner.Syncs, (bool?)leaf["x-settle"]!["syncs"] ?? false);
            }
        }
    }

    [Fact]
    public void Every_setting_has_a_schema_leaf()
    {
        var leaves = Assembled.SelectMany(p => SchemaAssembler.Leaves(p.Value).Select(l => $"{p.Key}:{l.Key}")).ToHashSet();
        Assert.All(Catalog.All, s => Assert.Contains(s.QualifiedKey, leaves));
    }

    [Fact]
    public void Fragments_for_one_group_merge()
    {
        var schema = SchemaAssembler.Assemble(FileType.WindowsUser,
        [
            Fragment("""{ "ads": { "type": "object", "properties": { "lockScreen": LEAF } } }"""),
            Fragment("""{ "ads": { "type": "object", "properties": { "start": LEAF } } }"""),
        ]);
        Assert.Equal(["ads.lockScreen", "ads.start"], SchemaAssembler.Leaves(schema).Select(l => l.Key));
        Assert.False((bool?)schema["properties"]!["ads"]!["additionalProperties"]);
    }

    [Fact]
    public void A_key_defined_by_two_fragments_is_an_error()
    {
        var e = Assert.Throws<InvalidDataException>(() => SchemaAssembler.Assemble(FileType.WindowsUser,
        [
            Fragment("""{ "autoPlay": LEAF }"""),
            Fragment("""{ "autoPlay": LEAF }"""),
        ]));
        Assert.Contains("'autoPlay'", e.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{ "type": "boolean", "x-settle": { "manual": { "steps": ["a"] }, "sources": ["s"] } }""", "markdownDescription")]
    [InlineData("""{ "type": "boolean", "markdownDescription": "d" }""", "x-settle")]
    [InlineData("""{ "type": "boolean", "markdownDescription": "d", "x-settle": { "manual": { "steps": ["a"] }, "sources": [] } }""", "sources")]
    [InlineData("""{ "type": "boolean", "markdownDescription": "d", "x-settle": { "manual": { "steps": [] }, "sources": ["s"] } }""", "manual steps")]
    [InlineData("""{ "type": "boolean", "markdownDescription": "d", "x-settle": { "manual": { "steps": ["a"], "automationId": "" }, "sources": ["s"] } }""", "automationId")]
    public void A_leaf_needs_a_description_manual_steps_and_sources(string leaf, string missing)
    {
        var e = Assert.Throws<InvalidDataException>(() =>
            SchemaAssembler.Assemble(FileType.WindowsUser, [Fragment($$"""{ "autoPlay": {{leaf}} }""")]));
        Assert.Contains(missing, e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_boolean_can_have_steps_for_each_value()
    {
        const string fine = """{ "steps": ["a"] }""";
        Assemble(fine, fine);
        Assert.Contains("manual steps", Error(fine, null), StringComparison.Ordinal);
        Assert.Contains("manual steps", Error("""{ "steps": [] }""", fine), StringComparison.Ordinal);
        Assert.Contains("automationId", Error(fine, """{ "steps": ["a"], "automationId": " " }"""), StringComparison.Ordinal);

        static string Error(string whenFalse, string? whenTrue) =>
            Assert.Throws<InvalidDataException>(() => Assemble(whenFalse, whenTrue)).Message;

        static void Assemble(string whenFalse, string? whenTrue)
        {
            var manual = $"\"false\": {whenFalse}" + (whenTrue is null ? "" : $", \"true\": {whenTrue}");
            SchemaAssembler.Assemble(
                FileType.WindowsUser,
                [Fragment($$"""
                    { "autoPlay": { "type": "boolean", "markdownDescription": "d", "x-settle": { "manual": { {{manual}} }, "sources": ["s"] } } }
                    """)]);
        }
    }

    [Fact]
    public void A_groups_sources_cover_its_keys()
    {
        var schema = SchemaAssembler.Assemble(FileType.WindowsUser,
            [Fragment("""{ "ads": { "x-settle": { "sources": ["shared"] }, "properties": { "start": UNSOURCED } } }""")]);
        Assert.Equal(["ads.start"], SchemaAssembler.Leaves(schema).Select(l => l.Key));
        Assert.Equal(["shared"], Sources(schema, "ads"));
    }

    [Fact]
    public void A_groups_sources_cover_only_the_keys_in_the_same_fragment()
    {
        var e = Assert.Throws<InvalidDataException>(() => SchemaAssembler.Assemble(FileType.WindowsUser,
        [
            Fragment("""{ "ads": { "x-settle": { "sources": ["shared"] }, "properties": { "start": UNSOURCED } } }"""),
            Fragment("""{ "ads": { "properties": { "lockScreen": UNSOURCED } } }"""),
        ]));
        Assert.Contains("'ads.lockScreen' needs x-settle sources", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Merged_groups_keep_every_fragments_sources()
    {
        var schema = SchemaAssembler.Assemble(FileType.WindowsUser,
        [
            Fragment("""{ "ads": { "properties": { "tips": LEAF } } }"""),
            Fragment("""{ "ads": { "x-settle": { "sources": ["first"] }, "properties": { "start": UNSOURCED } } }"""),
            Fragment("""{ "ads": { "x-settle": { "sources": ["second"] }, "properties": { "lockScreen": UNSOURCED } } }"""),
        ]);
        Assert.Equal(["first", "second"], Sources(schema, "ads"));
    }

    /// <summary>Fragments come in the order of their paths, so the one that describes the group may be any of them.</summary>
    [Fact]
    public void Merged_groups_keep_their_description_whichever_fragment_has_it()
    {
        const string leaf = """{ "type": "boolean", "markdownDescription": "d", "x-settle": { "manual": { "steps": ["s"] }, "sources": ["s"] } }""";
        var plain = Fragment($$"""{ "ads": { "properties": { "start": {{leaf}} } } }""");
        var described = Fragment($$"""{ "ads": { "markdownDescription": "Ads.", "properties": { "lockScreen": {{leaf}} } } }""");

        foreach (var fragments in new[] { new[] { plain, described }, [described, plain] })
            Assert.Equal("Ads.", (string?)SchemaAssembler.Assemble(FileType.WindowsUser, fragments)["properties"]!["ads"]!["markdownDescription"]);
        Assert.Throws<InvalidDataException>(() => SchemaAssembler.Assemble(FileType.WindowsUser,
            [described, Fragment($$"""{ "ads": { "markdownDescription": "Other.", "properties": { "start": {{leaf}} } } }""")]));
    }

    static IEnumerable<string?> Sources(JsonObject schema, string group) =>
        schema["properties"]![group]!["x-settle"]!["sources"]!.AsArray().Select(s => (string?)s);

    const string Unsourced = """{ "type": "boolean", "markdownDescription": "d", "x-settle": { "manual": { "steps": ["a"] } } }""";

    const string Leaf = """
        { "type": "boolean", "markdownDescription": "d", "x-settle": { "manual": { "steps": ["a"] }, "sources": ["s"] } }
        """;

    static SchemaFragment Fragment(string properties) => new(
        "test.schema.json",
        FileType.WindowsUser.Name,
        JsonNode.Parse(properties
            .Replace("LEAF", Leaf, StringComparison.Ordinal)
            .Replace("UNSOURCED", Unsourced, StringComparison.Ordinal))!.AsObject());
}
