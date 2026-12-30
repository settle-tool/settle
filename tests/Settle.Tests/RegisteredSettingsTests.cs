using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Settle.Settings;

namespace Settle.Tests;

/// <summary>
/// The developer script that compares the settings a PC's Windows registers with the list in the repository. These tests give it
/// made-up settings, so they do not depend on the PC. The script only reads, so they need no disposable environment.
/// </summary>
public sealed class CompareRegisteredSettingsTests : IDisposable
{
    const string Header = "# Settings Windows registers.\n# Last updated on build 26300.10\n\n";

    readonly string folder = Directory.CreateTempSubdirectory("settle-registered-").FullName;

    string ListPath => Path.Combine(folder, "list.txt");

    public void Dispose() => Directory.Delete(folder, recursive: true);

    /// <param name="registered">Lines of ID, type, and whether its library is named, unnamed, or missing.</param>
    (int ExitCode, string[] Output, string Error) Run(string list, string[] registered, string build = "26300.20", bool update = false)
    {
        var csv = Path.Combine(folder, "registered.csv");
        File.WriteAllLines(csv, ["Id,Type,Library", .. registered]);
        File.WriteAllText(ListPath, list);
        return Compare(["-List", ListPath, "-Registered", csv, "-Build", build, .. update ? ["-Update"] : Array.Empty<string>()]);
    }

    static (int ExitCode, string[] Output, string Error) Compare(string[] arguments)
    {
        var script = Path.Combine(Repository.Root, "tools", "registered-settings", "Compare-RegisteredSettings.ps1");
        var start = new ProcessStartInfo("powershell.exe",
            ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script, .. arguments])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        process.WaitForExit();
        return (process.ExitCode, output, error.Result);
    }

    [Fact]
    public void Nothing_is_reported_when_the_list_matches()
    {
        var list = Header + "SystemSettings_A_One = not wanted\nSystemSettings_A_Two (unnamed)\nSystemSettings_A_Three (gone)\nSystemSettings_A_Four (gone)\n";
        var (exitCode, output, error) = Run(list,
            ["SystemSettings_A_One,Boolean,named", "SystemSettings_A_Two,Boolean,unnamed", "SystemSettings_A_Three,Boolean,unnamed"]);

        Assert.Equal("", error);
        Assert.Equal(0, exitCode);
        Assert.Equal(["Build 26300.20: nothing new, nothing dropped"], output);
    }

    [Fact]
    public void New_settings_are_all_named_and_the_likely_ones_come_first()
    {
        var (exitCode, output, _) = Run(Header + "SystemSettings_A_One\n",
        [
            "SystemSettings_A_One,Boolean,named",
            "SystemSettings_Made_Link,Action,named",
            "SystemSettings_Made_Up_Text,LabeledString,named",
            "SystemSettings_Other_Kind,SomethingNew,named",
            "SystemSettings_Made_List,SettingCollection,named",
            "SystemSettings_Made_Quiet,Boolean,unnamed",
            "SystemSettings_Made_Lost,Range,missing",
            "SystemSettings_Made_Space ,List,named", // Windows registers one ID that ends in a space
        ]);

        Assert.Equal(0, exitCode);
        Assert.Equal(
        [
            "Build 26300.20: 7 new, 0 dropped",
            "New switches, choices, sliders, and lists (5)",
            "  Collection SystemSettings_Made_List",
            "  Range      SystemSettings_Made_Lost  its library is missing, so perhaps a leftover",
            "  Boolean    SystemSettings_Made_Quiet  its library does not name it, so perhaps a leftover",
            "  List       SystemSettings_Made_Space",
            "  SomethingNew SystemSettings_Other_Kind",
            "New buttons, links, and text (2)",
            "  Made (2): Link, Up_Text",
        ], output);
    }

    [Fact]
    public void Dropped_settings_show_their_status()
    {
        var (_, output, _) = Run(
            Header + "SystemSettings_A_Missing = supported: windows-user:autoPlay\nSystemSettings_A_Quiet (unnamed)\nSystemSettings_A_Removed\nSystemSettings_A_Unnamed\n",
            ["SystemSettings_A_Missing,Boolean,missing", "SystemSettings_A_Unnamed,Boolean,unnamed"]);

        Assert.Equal(
        [
            "Build 26300.20: 0 new, 4 dropped",
            "Dropped (4)",
            "  SystemSettings_A_Missing  supported: windows-user:autoPlay; its library is missing",
            "  SystemSettings_A_Quiet  not yet reviewed; no longer registered",
            "  SystemSettings_A_Removed  not yet reviewed; no longer registered",
            "  SystemSettings_A_Unnamed  not yet reviewed; its library no longer names it",
        ], output);
    }

    [Fact]
    public void Update_writes_the_differences_and_keeps_comments_and_statuses()
    {
        string[] registered =
        [
            "SystemSettings_B_New,Boolean,named",
            "SystemSettings_B_Quiet,Boolean,unnamed",
            "SystemSettings_A_Back,Boolean,named",
            "SystemSettings_A_Named,Boolean,named",
            "SystemSettings_A_Unnamed,Boolean,unnamed",
        ];
        var list = Header + "SystemSettings_A_Back (gone) = not wanted: an old page\nSystemSettings_A_Named (unnamed)\nSystemSettings_A_Unnamed\nSystemSettings_C_Removed = wanted\n";

        var (exitCode, output, error) = Run(list, registered, update: true);

        Assert.Equal("", error);
        Assert.Equal(0, exitCode);
        Assert.Contains("  Boolean    SystemSettings_A_Back  back again", output);
        Assert.Equal(
        [
            "# Settings Windows registers.",
            "# Last updated on build 26300.20",
            "",
            "SystemSettings_A_Back = not wanted: an old page",
            "SystemSettings_A_Named",
            "SystemSettings_A_Unnamed (unnamed)",
            "SystemSettings_B_New",
            "SystemSettings_B_Quiet (unnamed)",
            "SystemSettings_C_Removed (gone) = wanted",
        ], File.ReadAllLines(ListPath));

        Assert.Equal(["Build 26300.20: nothing new, nothing dropped"], Run(File.ReadAllText(ListPath), registered).Output);
    }

    [Fact]
    public void Without_update_the_list_stays_as_it_is()
    {
        var list = Header + "SystemSettings_A_One\n";
        Assert.Equal(0, Run(list, ["SystemSettings_A_Two,Boolean,named"]).ExitCode);
        Assert.Equal(list, File.ReadAllText(ListPath));
    }

    [Fact]
    public void An_older_build_may_not_update_the_list()
    {
        var list = Header + "SystemSettings_A_One\n";
        var (exitCode, _, error) = Run(list, ["SystemSettings_A_Two,Boolean,named"], build: "26100.99", update: true);

        Assert.NotEqual(0, exitCode);
        Assert.Contains("older", error, StringComparison.Ordinal);
        Assert.Equal(list, File.ReadAllText(ListPath));
    }

    [Theory]
    [InlineData("SystemSettings_A_One supported\n", "line 4")]
    [InlineData("SystemSettings_A_One\nSystemSettings_A_One = wanted\n", "line 5")]
    public void A_line_the_script_cannot_read_is_an_error(string lines, string expected)
    {
        var (exitCode, _, error) = Run(Header + lines, ["SystemSettings_A_One,Boolean,named"]);
        Assert.NotEqual(0, exitCode);
        Assert.Contains(expected, error, StringComparison.Ordinal);
    }

    [Fact]
    public void It_reads_what_this_pc_registers()
    {
        // Without -Registered: the registry, the settings libraries, and Windows' own catalogue of labels.
        File.WriteAllText(ListPath, "# Last updated on build 0.0\n"); // older than any PC, so the output has no notice about that
        var (exitCode, output, error) = Compare(["-List", ListPath]);

        Assert.Equal("", error);
        Assert.Equal(0, exitCode);
        Assert.Matches(@"^Build \d+\.\d+: \d{3,} new, 0 dropped$", output[0]);
        var autoPlay = Assert.Single(output, l => l.Contains(" SystemSettings_Autoplay_IsEnabled", StringComparison.Ordinal));
        Assert.DoesNotContain("leftover", autoPlay, StringComparison.Ordinal);
    }
}

/// <summary>The list itself, so that it stays right as settings are added.</summary>
public partial class RegisteredSettingsListTests
{
    const string ListName = "tools/registered-settings/registered-settings.txt";

    static readonly string[] Statuses = ["supported", "wanted", "not wanted", "unsupported"];

    sealed record Entry(string Id, string Status, string Note);

    [GeneratedRegex(@"^(?<id>\S+)(?: \((?:gone|unnamed)\))?(?: = (?<status>[a-z ]+)(?:: (?<note>\S.*))?)?$")]
    private static partial Regex Line { get; }

    [GeneratedRegex("_(ToggleSwitch|CheckBox|ComboBox)$")]
    private static partial Regex ControlSuffix { get; }

    static List<Entry> Load() =>
    [
        .. File.ReadAllLines(Path.Combine(Repository.Root, ListName))
            .Where(l => l.Length > 0 && l[0] != '#')
            .Select(l => Line.Match(l) is { Success: true } m
                ? new Entry(m.Groups["id"].Value, m.Groups["status"].Value, m.Groups["note"].Value)
                : throw new InvalidDataException($"{ListName}: cannot read '{l}'.")),
    ];

    static string[] Keys(Entry entry) => entry.Status == "supported" ? entry.Note.Split(", ") : [];

    [Fact]
    public void The_list_is_sorted_without_duplicates()
    {
        var ids = Load().Select(e => e.Id).ToList();
        Assert.NotEmpty(ids);
        Assert.Equal(ids.Distinct().Order(StringComparer.Ordinal), ids);
    }

    [Fact]
    public void Every_status_is_known_and_unsupported_ones_say_why()
    {
        var entries = Load().Where(e => e.Status.Length > 0).ToList();
        Assert.DoesNotContain(entries, e => !Statuses.Contains(e.Status));
        Assert.DoesNotContain(entries, e => e.Status is "supported" or "unsupported" && e.Note.Length == 0);
    }

    [Fact]
    public void Supported_settings_name_keys_that_exist()
    {
        var known = Catalog.All.Select(s => s.QualifiedKey).ToHashSet();
        Assert.DoesNotContain(Load().SelectMany(Keys), k => !known.Contains(k));
    }

    [Fact]
    public void A_setting_whose_control_is_a_registered_setting_is_marked_supported()
    {
        var entries = Load().ToDictionary(e => e.Id);
        var missing = (
            from schema in SchemaAssembler.AssembleAll(Repository.Root)
            from leaf in SchemaAssembler.Leaves(schema.Value)
            let key = $"{schema.Key}:{leaf.Key}"
            from automationId in AutomationIds(leaf.Value["x-settle"]!)
            where automationId.StartsWith("SystemSettings_", StringComparison.Ordinal)
            let id = ControlSuffix.Replace(automationId, "")
            where !entries.TryGetValue(id, out var entry) || !Keys(entry).Contains(key)
            select $"{id} = supported: {key}").ToList();
        Assert.True(missing.Count == 0, $"{ListName} needs these statuses:\n{string.Join("\n", missing)}"); // Assert.Empty would cut them off
    }

    static IEnumerable<string> AutomationIds(JsonNode node) => node switch
    {
        JsonObject o => o.SelectMany(p => p.Key == "automationId" ? [(string)p.Value!] : p.Value is null ? [] : AutomationIds(p.Value)),
        _ => [],
    };
}
