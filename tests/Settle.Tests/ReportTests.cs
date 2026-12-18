using Settle.Results;

namespace Settle.Tests;

public class ReportTests
{
    [Fact]
    public void An_empty_report_succeeds() => Assert.Equal(ExitCodes.Success, new Report().ExitCode);

    [Theory]
    [InlineData(nameof(FindingKind.Drift), ExitCodes.Incomplete)]
    [InlineData(nameof(FindingKind.ActionNeeded), ExitCodes.Incomplete)]
    [InlineData(nameof(FindingKind.InvalidFile), ExitCodes.Error)]
    [InlineData(nameof(FindingKind.Failure), ExitCodes.Error)]
    [InlineData(nameof(FindingKind.Changed), ExitCodes.Success)]
    [InlineData(nameof(FindingKind.Satisfied), ExitCodes.Success)]
    [InlineData(nameof(FindingKind.RestartNeeded), ExitCodes.Success)]
    public void Each_finding_kind_maps_to_its_exit_code(string kind, int exitCode)
    {
        var report = new Report();
        report.Add(new Finding(Enum.Parse<FindingKind>(kind), "m"));
        Assert.Equal(exitCode, report.ExitCode);
    }

    [Fact]
    public void Errors_outrank_incomplete_runs()
    {
        var report = new Report();
        report.Add(new Finding(FindingKind.Drift, "m"));
        report.Add(new Finding(FindingKind.Failure, "m"));
        Assert.Equal(ExitCodes.Error, report.ExitCode);
    }

    [Fact]
    public void A_shared_finding_is_reported_once()
    {
        var report = new Report();
        report.AddOnce(new Finding(FindingKind.ActionNeeded, "advice"));
        report.Add(new Finding(FindingKind.ActionNeeded, "problem", "edge:a"));
        report.AddOnce(new Finding(FindingKind.ActionNeeded, "advice"));

        Assert.Equal(["advice", "edge:a: problem"], report.Findings.Select(f => f.ToString()));
    }
}
