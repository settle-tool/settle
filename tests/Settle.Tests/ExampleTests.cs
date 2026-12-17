using Settle.Files;
using Settle.Results;
using Settle.Settings;

namespace Settle.Tests;

/// <summary>
/// docs/examples holds one settings file per file type, setting every key settle implements, so the maintainer can run
/// settle on a real PC as soon as a key exists.
/// </summary>
public class ExampleTests
{
    public static TheoryData<string> FileTypes => [.. FileType.All.Select(t => t.Name)];

    static readonly string Folder = Path.Combine(Repository.Root, "docs", "examples");

    static SettingsFile Load(string fileType)
    {
        var path = Path.Combine(Folder, $"{fileType}.json");
        Assert.True(File.Exists(path), $"docs/examples/{fileType}.json is missing.");
        var report = new Report();
        var file = SettingsFileLoader.Parse($"docs/examples/{fileType}.json", File.ReadAllText(path), report, Catalog.All);
        Assert.Empty(report.Findings.Select(f => f.Message));
        return file!;
    }

    [Fact]
    public void The_examples_are_one_file_per_file_type()
    {
        string[] files = Directory.Exists(Folder) ? Directory.GetFiles(Folder) : [];
        Assert.Equal(
            FileType.All.Select(t => $"{t.Name}.json").Order(StringComparer.Ordinal),
            files.Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Theory]
    [MemberData(nameof(FileTypes))]
    public void An_example_is_a_valid_file_of_its_type(string fileType)
    {
        Assert.Equal(fileType, Load(fileType).Type.Name);
    }

    [Theory]
    [MemberData(nameof(FileTypes))]
    public void An_example_sets_every_key_settle_implements_for_its_type(string fileType)
    {
        var implemented = Catalog.All.Where(s => s.FileType.Name == fileType).Select(s => s.Key).Order(StringComparer.Ordinal);
        var set = Load(fileType).Entries.Select(e => e.Setting.Key).Order(StringComparer.Ordinal);
        Assert.Equal(implemented, set);
    }
}
