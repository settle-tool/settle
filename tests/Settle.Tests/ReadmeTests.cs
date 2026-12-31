using System.Text.RegularExpressions;
using Settle.Files;
using Settle.Results;
using Settle.Settings;

namespace Settle.Tests;

public partial class ReadmeTests
{
    [Fact]
    public void The_samples_are_valid_settings_files()
    {
        var samples = JsonBlock().Matches(File.ReadAllText(Path.Combine(Repository.Root, "README.md"))).Select(m => m.Groups[1].Value).ToList();
        Assert.NotEmpty(samples);
        foreach (var sample in samples)
        {
            var report = new Report();
            SettingsFileLoader.Parse("README.md", sample, report, Catalog.All);
            Assert.Empty(report.Findings.Select(f => f.Message));
        }
    }

    [GeneratedRegex(@"^```json\r?\n(.*?)^```", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex JsonBlock();
}
