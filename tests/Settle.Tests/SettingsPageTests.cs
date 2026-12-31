using System.Text.Json.Nodes;
using Settle.Files;

namespace Settle.Tests;

/// <summary>docs/settings.md lists every key, and is generated from the schemas as they are from the fragments.</summary>
public class SettingsPageTests
{
    [Fact]
    public void The_committed_page_matches_the_schemas()
    {
        var path = Path.Combine(Repository.Root, "docs", "settings.md");
        var schemas = SchemaAssembler.AssembleAll(Repository.Root);
        var expected = SettingsPage.Write(FileType.All.Select(t => KeyValuePair.Create(t.Name, schemas[t.Name])));
        if (Environment.GetEnvironmentVariable("SETTLE_UPDATE_SCHEMAS") == "1")
            File.WriteAllText(path, expected);
        var committed = File.Exists(path) ? File.ReadAllText(path).ReplaceLineEndings("\n") : null;
        Assert.True(
            committed == expected,
            "docs/settings.md is stale. Regenerate it with: $env:SETTLE_UPDATE_SCHEMAS=1; dotnet test");
    }

    [Fact]
    public void Every_key_of_every_file_type_has_one_row()
    {
        var schemas = SchemaAssembler.AssembleAll(Repository.Root);
        foreach (var (fileType, schema) in schemas)
        {
            var rows = Rows(SettingsPage.Write([KeyValuePair.Create(fileType, schema)])).Select(r => r.Split('`')[1]);
            Assert.Equal(
                SchemaAssembler.Leaves(schema).Select(l => l.Key).Order(StringComparer.Ordinal),
                rows.Order(StringComparer.Ordinal));
        }
    }

    [Fact]
    public void A_row_has_the_key_its_values_and_its_description()
    {
        var page = Page("""
            {
              "autoPlay": { "type": "boolean", "markdownDescription": "Whether it runs." },
              "search": { "enum": [false, "iconOnly"], "markdownDescription": "How it shows." },
              "shortDate": { "type": "string", "examples": ["yyyy-MM-dd", "M/d/yyyy"], "markdownDescription": "First.\n\nThis | that." }
            }
            """);
        Assert.Equal(
            [
                "| `autoPlay` | `true`, `false` | Whether it runs. |",
                "| `search` | `false`, `\"iconOnly\"` | How it shows. |",
                "| `shortDate` | Text, such as `\"yyyy-MM-dd\"` | First.<br><br>This \\| that. |",
            ],
            Rows(page));
    }

    [Fact]
    public void A_group_with_a_description_has_its_own_heading_and_others_join_their_parent()
    {
        var page = Page("""
            {
              "profile": { "properties": {
                "ads": { "markdownDescription": "Promotions.", "properties": { "rewards": { "type": "boolean", "markdownDescription": "R." } } },
                "passwords": { "properties": { "autofill": { "type": "boolean", "markdownDescription": "A." } } }
              } }
            }
            """);
        Assert.EndsWith(
            """
            ## windows-user

            | Key | Values | What it sets |
            |---|---|---|
            | `profile.passwords.autofill` | `true`, `false` | A. |

            ### profile.ads

            Promotions.

            | Key | Values | What it sets |
            |---|---|---|
            | `profile.ads.rewards` | `true`, `false` | R. |

            """.ReplaceLineEndings("\n"),
            page,
            StringComparison.Ordinal);
    }

    static string Page(string properties) =>
        SettingsPage.Write([KeyValuePair.Create("windows-user", new JsonObject { ["properties"] = JsonNode.Parse(properties) })]);

    static IEnumerable<string> Rows(string page) => page.Split('\n').Where(l => l.StartsWith("| `", StringComparison.Ordinal));
}
