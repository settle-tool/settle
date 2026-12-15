using Settle.Files;
using Settle.Results;
using Settle.Settings;

namespace Settle.Tests;

public class ValidationTests
{
    const string User = "https://settle-tool.github.io/schemas/windows-user/v1.json";

    /// <summary>Settings shaped like future ones, so nesting can be tested before real nested settings exist.</summary>
    static readonly IReadOnlyList<Setting> NestedSettings =
    [
        new TestBoolSetting(FileType.WindowsUser, "taskbar.search"),
        new TestBoolSetting(FileType.WindowsUser, "taskbar.taskView"),
        new TestBoolSetting(FileType.WindowsUser, "ads.lockScreen"),
    ];

    static (SettingsFile? File, Report Report) Parse(string body, IReadOnlyList<Setting>? settings = null)
    {
        var report = new Report();
        var text = $$"""{ "$schema": "{{User}}", {{body}} }""";
        return (SettingsFileLoader.Parse("f.json", text, report, settings ?? Catalog.All), report);
    }

    static IEnumerable<string> Errors(string body, IReadOnlyList<Setting>? settings = null)
    {
        var (file, report) = Parse(body, settings);
        Assert.Null(file);
        Assert.All(report.Findings, f => Assert.Equal(FindingKind.InvalidFile, f.Kind));
        return report.Findings.Select(f => f.Message);
    }

    [Theory]
    [InlineData("false", false)]
    [InlineData("true", true)]
    public void AutoPlay_takes_a_boolean(string json, bool expected)
    {
        var (file, report) = Parse($"\"autoPlay\": {json}");
        Assert.Empty(report.Findings);
        var entry = Assert.Single(file!.Entries);
        Assert.Equal("windows-user:autoPlay", entry.Setting.QualifiedKey);
        Assert.Equal(new BoolValue(expected), entry.Desired);
    }

    [Theory]
    [InlineData("\"no\"")]
    [InlineData("0")]
    [InlineData("null")]
    [InlineData("{}")]
    public void A_boolean_setting_rejects_other_values(string json)
    {
        Assert.Equal([$"f.json: 'autoPlay' must be true or false, not {json}."], Errors($"\"autoPlay\": {json}"));
    }

    [Fact]
    public void A_key_belongs_only_to_its_own_file_type()
    {
        var report = new Report();
        var file = SettingsFileLoader.Parse(
            "f.json", """{ "$schema": "https://settle-tool.github.io/schemas/edge/v1.json", "autoPlay": false }""", report, Catalog.All);
        Assert.Null(file);
        Assert.Equal(
            "f.json: Unknown key 'autoPlay' for file type edge. A newer version of settle may support it.",
            Assert.Single(report.Findings).Message);
    }

    [Fact]
    public void Nested_settings_are_found_by_their_path()
    {
        var (file, report) = Parse("""
            "taskbar": { "search": false, "taskView": true }, "ads": { "lockScreen": false }
            """, NestedSettings);
        Assert.Empty(report.Findings);
        Assert.Equal(
            ["windows-user:taskbar.search", "windows-user:taskbar.taskView", "windows-user:ads.lockScreen"],
            file!.Entries.Select(e => e.Setting.QualifiedKey));
    }

    [Fact]
    public void Unknown_nested_keys_are_named_by_their_path()
    {
        Assert.Equal(
            ["f.json: Unknown key 'taskbar.widgets' for file type windows-user. A newer version of settle may support it."],
            Errors("""
                "taskbar": { "search": false, "widgets": false }
                """, NestedSettings));
    }

    [Theory]
    [InlineData("false")]
    [InlineData("[]")]
    public void A_group_must_be_an_object(string json)
    {
        Assert.Equal([$"f.json: 'taskbar' must be an object, not {json}."], Errors($"\"taskbar\": {json}", NestedSettings));
    }

    [Fact]
    public void An_empty_group_is_valid_and_sets_nothing()
    {
        var (file, report) = Parse("\"taskbar\": {}", NestedSettings);
        Assert.Empty(report.Findings);
        Assert.Empty(file!.Entries);
    }

    [Fact]
    public void Every_problem_in_a_file_is_reported()
    {
        Assert.Equal(
            [
                "f.json: 'taskbar.search' must be true or false, not 1.",
                "f.json: Unknown key 'x' for file type windows-user. A newer version of settle may support it.",
            ],
            Errors("""
                "taskbar": { "search": 1 }, "x": 1
                """, NestedSettings));
    }

    sealed class TestBoolSetting(FileType fileType, string key) : Setting
    {
        public override FileType FileType => fileType;
        public override string Key => key;
        public override SettingType Type => SettingType.Boolean;
        public override bool IsPresent(SettingContext context) => throw new NotSupportedException();
        public override Reading Read(SettingContext context) => throw new NotSupportedException();
        public override void Write(SettingContext context, Value? stored) => throw new NotSupportedException();
    }
}
