namespace Settle.Results;

internal static class TextReporter
{
    /// <summary>
    /// Writes what needs the user's attention to stderr; a successful run writes nothing there.
    /// With -v, informational findings (changes, satisfied settings) go to stdout.
    /// </summary>
    public static void Write(Report report, bool verbose, TextWriter stdout, TextWriter stderr)
    {
        foreach (var finding in report.Findings)
        {
            if (!finding.IsInformational)
                stderr.WriteLine(finding);
            else if (verbose)
                stdout.WriteLine(finding);
        }
    }
}
