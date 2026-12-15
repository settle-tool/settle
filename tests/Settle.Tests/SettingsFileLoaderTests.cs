using Settle.Files;
using Settle.Results;
using Settle.Settings;

namespace Settle.Tests;

public class SettingsFileLoaderTests
{
    static (SettingsFile? File, Report Report) Parse(string text)
    {
        var report = new Report();
        return (SettingsFileLoader.Parse("f.json", text, report, Catalog.All), report);
    }

    static string SingleError(string text)
    {
        var (file, report) = Parse(text);
        Assert.Null(file);
        var finding = Assert.Single(report.Findings);
        Assert.Equal(FindingKind.InvalidFile, finding.Kind);
        return finding.Message;
    }

    [Theory]
    [InlineData("windows-machine")]
    [InlineData("windows-user")]
    [InlineData("edge")]
    [InlineData("chrome")]
    public void The_schema_url_selects_the_file_type(string name)
    {
        var (file, report) = Parse($$"""{ "$schema": "https://settle-tool.github.io/schemas/{{name}}/v1.json" }""");
        Assert.Empty(report.Findings);
        Assert.Equal(name, file!.Type.Name);
    }

    [Fact]
    public void A_missing_schema_is_an_error_that_shows_an_example()
    {
        Assert.Equal(
            "f.json: Missing \"$schema\". It names the file type, for example \"https://settle-tool.github.io/schemas/windows-user/v1.json\".",
            SingleError("{}"));
    }

    [Fact]
    public void A_schema_must_be_a_string()
    {
        Assert.Equal("f.json: \"$schema\" must be a string.", SingleError("""{ "$schema": 1 }"""));
    }

    [Fact]
    public void A_newer_schema_version_says_a_newer_settle_may_support_it()
    {
        Assert.Equal(
            "f.json: \"$schema\" is version 2 of the edge schema, but this version of settle supports only version 1. A newer version of settle may support it.",
            SingleError("""{ "$schema": "https://settle-tool.github.io/schemas/edge/v2.json" }"""));
    }

    [Theory]
    [InlineData("https://settle-tool.github.io/schemas/firefox/v1.json")]
    [InlineData("https://example.com/windows-user/v1.json")]
    [InlineData("https://settle-tool.github.io/schemas/windows-user/v1.json#")]
    [InlineData("HTTPS://settle-tool.github.io/schemas/windows-user/v1.json")]
    public void Schema_urls_match_exactly(string url)
    {
        Assert.StartsWith($"f.json: \"$schema\" is not a settle file type: \"{url}\". Expected one of ", SingleError($$"""{ "$schema": "{{url}}" }"""));
    }

    [Fact]
    public void Unknown_keys_say_a_newer_settle_may_support_them()
    {
        var (file, report) = Parse("""{ "$schema": "https://settle-tool.github.io/schemas/windows-user/v1.json", "autoPlay": false, "x": 1, "y": 2 }""");
        Assert.Null(file);
        Assert.Equal(
            [
                "f.json: Unknown key 'x' for file type windows-user. A newer version of settle may support it.",
                "f.json: Unknown key 'y' for file type windows-user. A newer version of settle may support it.",
            ],
            report.Findings.Select(f => f.Message));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("\"text\"")]
    public void The_root_must_be_an_object(string text)
    {
        Assert.Equal("f.json: A settings file must be a JSON object.", SingleError(text));
    }

    [Fact]
    public void Invalid_json_reports_the_line()
    {
        Assert.StartsWith("f.json: Invalid JSON on line 3: ", SingleError("{\n  \"$schema\": \"x\",\n  oops\n}"));
    }

    [Fact]
    public void Duplicate_keys_are_errors()
    {
        Assert.StartsWith("f.json: Invalid JSON", SingleError("""{ "$schema": "a", "$schema": "b" }"""));
    }

    [Fact]
    public void Comments_and_trailing_commas_are_errors()
    {
        Assert.StartsWith("f.json: Invalid JSON", SingleError("{ // note\n}"));
        Assert.StartsWith("f.json: Invalid JSON", SingleError("""{ "$schema": "a", }"""));
    }
}
