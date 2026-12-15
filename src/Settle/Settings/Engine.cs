using Settle.Files;
using Settle.Results;
using Settle.State;

namespace Settle.Settings;

/// <summary>A readable setting's current state against what its file asks for.</summary>
/// <param name="Policy">What policy does to the setting, or null when no policy affects it.</param>
internal sealed record Assessment(SettingEntry Entry, Reading Reading, PolicyReading? Policy)
{
    /// <summary>The value that applies, including policy.</summary>
    public Value Effective => Policy?.Forces ?? Reading.Effective;

    /// <summary>Whether a policy keeps the file's value from taking effect, so writing it would not help.</summary>
    public bool PolicyConflict => Policy is { } policy
        && (policy.Prevents.Contains(Entry.Desired) || (policy.Forces is { } forced && forced != Entry.Desired));

    public bool Satisfied => !PolicyConflict && Effective == Entry.Desired;
}

/// <summary>The read and write passes shared by check and apply.</summary>
internal static class Engine
{
    /// <summary>Reads every setting the files name, reporting what cannot be read, cannot be satisfied, or conflicts with policy.</summary>
    /// <param name="skipPolicyControlled">Whether a policy conflict is skipped (listed with -v) instead of needing action.</param>
    /// <returns>The settings that were read and do not conflict with policy, satisfied or not.</returns>
    public static List<Assessment> ReadPass(
        IReadOnlyList<SettingsFile> files, SettingContext context, bool skipPolicyControlled, Report report)
    {
        var assessments = new List<Assessment>();
        foreach (var entry in files.SelectMany(f => f.Entries))
        {
            var setting = entry.Setting;
            try
            {
                if (!setting.IsPresent(context))
                {
                    if (!setting.AbsenceSatisfies.Contains(entry.Desired))
                    {
                        report.Add(new Finding(
                            FindingKind.ActionNeeded,
                            $"this PC does not have the feature, so {entry.Desired} cannot take effect.",
                            setting.QualifiedKey));
                    }
                    continue;
                }
                var assessment = new Assessment(entry, setting.Read(context), setting.ReadPolicy(context));
                if (assessment.PolicyConflict)
                {
                    var conflict = $"a policy keeps {entry.Desired} from taking effect ({assessment.Policy!.Because}).";
                    report.Add(skipPolicyControlled
                        ? new Finding(FindingKind.Skipped, $"skipped: {conflict}", setting.QualifiedKey)
                        : new Finding(FindingKind.ActionNeeded, conflict, setting.QualifiedKey));
                    continue;
                }
                assessments.Add(assessment);
            }
            catch (Exception e) when (IsStorageError(e))
            {
                report.Add(new Finding(FindingKind.Failure, $"cannot tell the current value: {e.Message}", setting.QualifiedKey));
            }
        }
        return assessments;
    }

    public static void Check(IReadOnlyList<SettingsFile> files, SettingContext context, bool skipPolicyControlled, Report report)
    {
        foreach (var assessment in ReadPass(files, context, skipPolicyControlled, report))
        {
            var (entry, effective) = (assessment.Entry, assessment.Effective);
            report.Add(assessment.Satisfied
                ? new Finding(FindingKind.Satisfied, $"is {entry.Desired}, as the file wants.", entry.Setting.QualifiedKey)
                : new Finding(FindingKind.Drift, $"is {effective}; the file wants {entry.Desired}.", entry.Setting.QualifiedKey));
        }
    }

    /// <summary>
    /// Reads everything first, records originals in one write per state file, then writes each unsatisfied setting.
    /// A failed write does not stop the others. If state cannot be recorded, nothing is written.
    /// </summary>
    public static void Apply(
        IReadOnlyList<SettingsFile> files, SettingContext context, bool skipPolicyControlled, StateStore store, Report report)
    {
        var unsatisfied = ReadPass(files, context, skipPolicyControlled, report).Where(a => !a.Satisfied).ToList();
        if (!Record(unsatisfied, store, report))
            return;
        var writes = unsatisfied.Select(a => new SettingWrite(a.Entry.Setting, a.Entry.Desired)).ToList();
        SettingWrite.AttemptAll(writes, context);
        foreach (var (assessment, write) in unsatisfied.Zip(writes))
        {
            report.Add(write.Error is { } error
                ? new Finding(FindingKind.Failure, $"could not write {write.Stored}: {error.Message}", write.Setting.QualifiedKey)
                : new Finding(FindingKind.Changed, $"{assessment.Effective} -> {write.Stored}", write.Setting.QualifiedKey));
        }
    }

    /// <summary>
    /// Records each write before it happens. A first write that then fails or never happens leaves the setting at its
    /// original, which restore drops silently; a later one leaves a value restore reports as a conflict.
    /// </summary>
    static bool Record(List<Assessment> writes, StateStore store, Report report)
    {
        foreach (var group in writes.GroupBy(a => a.Entry.Setting.FileType))
        {
            if (store.Load(group.Key, report) is not { } state)
                return false;
            foreach (var assessment in group)
                state.Record(assessment.Entry.Setting, assessment.Reading.Stored, assessment.Entry.Desired);
            if (!store.Save(state, report, $"Cannot record original values in {state.Path}, so nothing was changed"))
                return false;
        }
        return true;
    }

    internal static bool IsStorageError(Exception e) =>
        e is SettingReadException or IOException or UnauthorizedAccessException or System.Security.SecurityException;
}
