namespace Settle.Results;

internal enum FindingKind
{
    /// <summary>A file, or the set of files, is invalid. Nothing was changed.</summary>
    InvalidFile,

    /// <summary>Something failed unexpectedly.</summary>
    Failure,

    /// <summary>check found a setting that differs from the file.</summary>
    Drift,

    /// <summary>The user must act: a sign-out, manual steps, a policy conflict, and so on.</summary>
    ActionNeeded,
}

/// <param name="Key">The qualified key the finding is about, if any.</param>
internal sealed record Finding(FindingKind Kind, string Message, string? Key = null);

/// <summary>
/// The structured result of a run. Output formats (text, -v, and later --json) are serializers over it.
/// </summary>
internal sealed class Report
{
    readonly List<Finding> findings = [];

    public IReadOnlyList<Finding> Findings => findings;

    public void Add(Finding finding) => findings.Add(finding);

    public int ExitCode =>
        findings.Any(f => f.Kind is FindingKind.InvalidFile or FindingKind.Failure) ? ExitCodes.Error
        : findings.Count > 0 ? ExitCodes.Incomplete
        : ExitCodes.Success;
}
