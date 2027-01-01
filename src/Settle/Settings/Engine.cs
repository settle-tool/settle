using Settle.Files;
using Settle.Results;
using Settle.State;
using Settle.Windows;

namespace Settle.Settings;

/// <summary>A readable setting's current state against what its file asks for.</summary>
/// <param name="Target">Which state file holds the setting's original.</param>
/// <param name="Policy">What policy does to the setting, or null when no policy affects it.</param>
internal sealed record Assessment(SettingEntry Entry, Reading Reading, StateTarget Target, PolicyReading? Policy)
{
    /// <summary>The value that applies, including policy.</summary>
    public Value Effective => Policy?.Forces ?? Reading.Effective;

    /// <summary>Whether a policy keeps the file's value from taking effect, so writing it would not help.</summary>
    public bool PolicyConflict => Policy is { } policy
        && (policy.Prevents.Contains(Entry.Desired) || (policy.Forces is { } forced && forced != Entry.Desired));

    public bool Satisfied => !PolicyConflict && Effective == Entry.Desired;
}

/// <summary>The changes with side effects that the user allowed.</summary>
/// <param name="Uia">Changes through the UI.</param>
/// <param name="Sync">Changes to settings that sync to other devices.</param>
/// <param name="BrowserClose">Ending a browser that runs in the background, so that its files can be changed.</param>
internal sealed record Permissions(bool Uia, bool Sync, bool BrowserClose);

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
                            Absent(entry.Desired),
                            setting.QualifiedKey));
                    }
                    continue;
                }
                var assessment = new Assessment(entry, setting.Read(context), setting.Target(context), setting.ReadPolicy(context));
                if (assessment.PolicyConflict)
                {
                    var conflict = $"a policy keeps {entry.Desired} from taking effect ({assessment.Policy!.Because}).";
                    report.Add(skipPolicyControlled
                        ? new Finding(FindingKind.Skipped, $"skipped: {conflict}", setting.QualifiedKey)
                        : new Finding(FindingKind.ActionNeeded, conflict, setting.QualifiedKey));
                    continue;
                }
                if (!assessment.Satisfied && setting.Unsatisfiable(context, entry.Desired) is { } why)
                {
                    report.Add(new Finding(FindingKind.ActionNeeded, why, setting.QualifiedKey));
                    continue;
                }
                if (assessment.Satisfied && assessment.Reading.RestartPending)
                    report.AddOnce(RestartNeeded(setting, entry.Desired));
                assessments.Add(assessment);
            }
            catch (Exception e) when (IsStorageError(e))
            {
                ReportUnreadable(setting, e, report);
            }
        }
        return assessments;
    }

    public static void Check(IReadOnlyList<SettingsFile> files, SettingContext context, bool skipPolicyControlled, Report report)
    {
        var assessments = ReadPass(files, context, skipPolicyControlled, report);
        ReportTargets(assessments.Select(a => a.Entry.Setting), context, report);
        foreach (var assessment in assessments)
        {
            var (entry, effective) = (assessment.Entry, assessment.Effective);
            report.Add(assessment.Satisfied
                ? new Finding(FindingKind.Satisfied, $"is {entry.Desired}, as the file wants.", entry.Setting.QualifiedKey)
                : new Finding(FindingKind.Drift, $"is {effective}; the file wants {entry.Desired}.", entry.Setting.QualifiedKey));
        }
    }

    /// <summary>
    /// Reads everything first, records originals in one write per state file, then writes each unsatisfied setting.
    /// A failed write does not stop the others. If state cannot be recorded, or a precondition does not hold, nothing is
    /// written.
    /// </summary>
    public static void Apply(
        IReadOnlyList<SettingsFile> files, SettingContext context, bool skipPolicyControlled, Permissions allowed, StateStore store, Report report)
    {
        var unsatisfied = new List<Assessment>();
        var writes = new List<SettingWrite>();
        foreach (var assessment in ReadPass(files, context, skipPolicyControlled, report).Where(a => !a.Satisfied))
        {
            if (Plan(assessment.Entry.Setting, assessment.Entry.Desired, context, allowed, report) is not { } write)
                continue;
            unsatisfied.Add(assessment);
            writes.Add(write);
        }
        using var held = WritePrecondition.HoldAll(writes.Select(w => w.Setting), context, allowed, report);
        if (held is null)
            return;
        if (Record(unsatisfied, writes, context, store, report) is not { } brief)
            return;
        ReportTargets(writes.Select(w => w.Setting), context, report);
        SettingWrite.AttemptAll(writes, held, context);
        foreach (var (assessment, write) in unsatisfied.Zip(writes).Where(p => !context.LeftOn.ContainsKey(p.Second.Setting)))
        {
            report.Add(write.Error is { } error
                ? WriteFailure(write, error, "write")
                : new Finding(FindingKind.Changed, $"{assessment.Effective} -> {write.Stored}", write.Setting.QualifiedKey));
        }
        ReportRestarts(writes, context, report);
        FinishBrief(brief, context, report);
        foreach (var state in brief.Select(b => b.State).Distinct())
            store.Save(state, report, $"Cannot update {state.Path}");
    }

    /// <summary>
    /// Records the settings that the writes may turn on for a moment, so that restore can turn them off if this run is stopped
    /// meanwhile. A key already tracked keeps its entry: it leads back to the value from before settle.
    /// </summary>
    /// <param name="state">The state file of the settings that are written. What they turn on is in the same one.</param>
    /// <returns>What was recorded, for <see cref="FinishBrief"/>.</returns>
    internal static List<(StateFile State, Setting Setting)> RecordBrief(StateFile state, IEnumerable<SettingWrite> writes, SettingContext context)
    {
        var brief = writes.Where(w => w.Path == WritePath.Uia).Select(w => w.Setting.TurnsOnBriefly(context)).OfType<Setting>()
            .Distinct().Where(s => !state.Applied.ContainsKey(s)).ToList();
        foreach (var setting in brief)
            state.Record(setting, BoolValue.False, BoolValue.True);
        return [.. brief.Select(s => (state, s))];
    }

    /// <summary>Stops tracking what was on for a moment and is off again, and reports what is still on.</summary>
    internal static void FinishBrief(IEnumerable<(StateFile State, Setting Setting)> brief, SettingContext context, Report report)
    {
        foreach (var (state, setting) in brief.Where(b => !context.LeftOn.ContainsKey(b.Setting)))
            state.Drop(setting);
        foreach (var (setting, error) in context.LeftOn)
        {
            report.Add(new Finding(
                FindingKind.ActionNeeded,
                $"settle turned this on for a moment to change another setting, and could not turn it off again ({error.Message}). "
                + $"Do it by hand{In(setting.DescribeTarget(context))}: {ManualSteps.For(setting, BoolValue.False)}.",
                setting.QualifiedKey));
        }
    }

    /// <summary>Says which successful writes need a restart of Windows, or something else from the user, to finish.</summary>
    internal static void ReportRestarts(IEnumerable<SettingWrite> writes, SettingContext context, Report report)
    {
        foreach (var write in writes.Where(w => w.Error is null && context.RestartNeeded.Contains(w.Setting)))
            report.AddOnce(RestartNeeded(write.Setting, write.Stored));
        foreach (var write in writes.Where(w => w.Error is null))
        {
            if (write.Setting.ToFinish(context, write.Stored) is { } step)
                report.Add(new Finding(FindingKind.RestartNeeded, step, write.Setting.QualifiedKey));
        }
    }

    /// <summary>Why a value cannot take effect on a PC without the feature.</summary>
    internal static string Absent(Value desired) => $"this PC does not have the feature, so {desired} cannot take effect.";

    internal static Finding RestartNeeded(Setting setting, Value? value) =>
        new(FindingKind.RestartNeeded, $"restart Windows to finish changing this to {value?.ToJson() ?? "absent"}.", setting.QualifiedKey);

    /// <summary>What to report about a failed write. If the UI failed, the user can still do it by hand.</summary>
    /// <param name="verb">What settle was doing with the value, for example "restore".</param>
    internal static Finding WriteFailure(SettingWrite write, Exception error, string verb) => error is ByHandException
        ? new Finding(
            FindingKind.ActionNeeded,
            $"settle could not change this to {write.Stored}, because {error.Message}. Do it by hand{In(write.Target)}: {ManualSteps.For(write.Setting, write.Stored!)}.",
            write.Setting.QualifiedKey)
        : new Finding(FindingKind.Failure, $"could not {verb} {write.Stored?.ToJson() ?? "absent"}: {error.Message}", write.Setting.QualifiedKey);

    /// <summary>Where manual steps must be followed, if their setting's file does not say.</summary>
    static string In(string? target) => target is null ? "" : $", in {target}";

    /// <summary>
    /// Records each write before it happens. A first write that then fails or never happens leaves the setting at its
    /// original, which restore drops silently; a later one leaves a value restore reports as a conflict.
    /// </summary>
    /// <returns>What the writes may turn on for a moment, or null if recording failed.</returns>
    static List<(StateFile State, Setting Setting)>? Record(
        List<Assessment> unsatisfied, List<SettingWrite> writes, SettingContext context, StateStore store, Report report)
    {
        var brief = new List<(StateFile, Setting)>();
        foreach (var group in unsatisfied.Zip(writes).GroupBy(p => p.First.Target))
        {
            if (store.Load(group.Key, report) is not { } state)
                return null;
            foreach (var (assessment, _) in group)
                state.Record(assessment.Entry.Setting, assessment.Reading.Stored, assessment.Entry.Desired);
            brief.AddRange(RecordBrief(state, group.Select(p => p.Second), context));
            if (!store.Save(state, report, $"Cannot record original values in {state.Path}, so nothing was changed"))
                return null;
        }
        return brief;
    }

    /// <summary>
    /// The write that gives a setting a value, if settle can and may make it. Otherwise reports why not, and what the user can
    /// do, naming every flag the write needs.
    /// </summary>
    /// <param name="stored">The stored value to write, or null to remove the storage.</param>
    internal static SettingWrite? Plan(Setting setting, Value? stored, SettingContext context, Permissions allowed, Report report)
    {
        try
        {
            var path = setting.WritePathTo(context, stored);
            var needsUia = path == WritePath.Uia && !allowed.Uia;
            var needsSync = setting.WouldSync(context) && !allowed.Sync;
            if (path == WritePath.Manual || needsUia)
            {
                var why = path == WritePath.Manual ? $"settle cannot change this to {stored}, so do it by hand"
                    : needsSync ? $"settle can change this to {stored} only through the UI, and it may change on your other devices too, because it syncs. "
                        + "Add --allow-uia and --allow-sync to allow that, or do it by hand"
                    : $"settle can change this to {stored} only through the UI. Add --allow-uia to allow that, or do it by hand";
                report.Add(new Finding(FindingKind.ActionNeeded, $"{why}{In(setting.DescribeTarget(context))}: {ManualSteps.For(setting, stored!)}.", setting.QualifiedKey));
                return null;
            }
            if (needsSync)
            {
                report.Add(new Finding(
                    FindingKind.ActionNeeded,
                    "this setting syncs, so changing it may change it on your other devices too. Add --allow-sync to allow that.",
                    setting.QualifiedKey));
                return null;
            }
            return new SettingWrite(setting, stored, path);
        }
        catch (Exception e) when (IsStorageError(e))
        {
            ReportUnreadable(setting, e, report);
        }
        return null;
    }

    internal static void ReportUnreadable(Setting setting, Exception error, Report report)
    {
        if (error is SettingNotReadyException)
            report.AddOnce(new Finding(FindingKind.ActionNeeded, error.Message));
        else
            report.Add(new Finding(FindingKind.Failure, $"cannot tell the current value: {error.Message}", setting.QualifiedKey));
    }

    /// <summary>Says what the settings configure where their file does not, for -v.</summary>
    internal static void ReportTargets(IEnumerable<Setting> settings, SettingContext context, Report report)
    {
        foreach (var setting in settings)
        {
            if (setting.DescribeTarget(context) is { } target)
                report.AddOnce(new Finding(FindingKind.Target, $"configures {target}.", setting.FileType.Name));
        }
    }

    internal static bool IsStorageError(Exception e) =>
        e is SettingReadException or IOException or UnauthorizedAccessException or System.Security.SecurityException;
}
