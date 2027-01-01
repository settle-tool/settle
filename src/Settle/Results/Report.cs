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

    /// <summary>settle changed a setting. Shown only with -v.</summary>
    Changed,

    /// <summary>A setting already has the file's value. Shown only with -v.</summary>
    Satisfied,

    /// <summary>What the run configures when the file does not say, such as a browser profile. Shown only with -v.</summary>
    Target,

    /// <summary>--skip-policy-controlled skipped a setting a policy controls. Shown only with -v.</summary>
    Skipped,

    /// <summary>
    /// A change takes effect only once Windows restarts, the user signs out, Explorer restarts, or a browser starts. Shown
    /// without -v, but leaves the exit code alone, because running settle again first would change nothing.
    /// </summary>
    RestartNeeded,
}

/// <param name="Key">The qualified key the finding is about, if any.</param>
internal sealed record Finding(FindingKind Kind, string Message, string? Key = null)
{
    /// <summary>Whether the finding only informs, so it is shown only with -v and leaves the exit code alone.</summary>
    public bool IsInformational => Kind is FindingKind.Changed or FindingKind.Satisfied or FindingKind.Skipped or FindingKind.Target;

    public override string ToString() => Key is null ? Message : $"{Key}: {Message}";
}

/// <summary>
/// The structured result of a run. Output formats (text, -v, and later --json) are serializers over it.
/// </summary>
internal sealed class Report
{
    readonly List<Finding> findings = [];

    public IReadOnlyList<Finding> Findings => findings;

    public void Add(Finding finding) => findings.Add(finding);

    /// <summary>Adds a finding about something several settings share, unless it is already reported.</summary>
    public void AddOnce(Finding finding)
    {
        if (!findings.Contains(finding))
            findings.Add(finding);
    }

    public int ExitCode =>
        findings.Any(f => f.Kind is FindingKind.InvalidFile or FindingKind.Failure) ? ExitCodes.Error
        : findings.Any(f => !f.IsInformational && f.Kind != FindingKind.RestartNeeded) ? ExitCodes.Incomplete
        : ExitCodes.Success;
}
