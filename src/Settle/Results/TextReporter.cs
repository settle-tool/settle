namespace Settle.Results;

internal static class TextReporter
{
    /// <summary>Writes actionable findings to stderr. A successful run writes nothing.</summary>
    public static void Write(Report report, TextWriter stderr)
    {
        foreach (var finding in report.Findings)
            stderr.WriteLine(finding.Key is null ? finding.Message : $"{finding.Key}: {finding.Message}");
    }
}
