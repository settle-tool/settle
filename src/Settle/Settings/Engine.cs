using Settle.Files;
using Settle.Results;

namespace Settle.Settings;

/// <summary>A readable setting's current state against what its file asks for.</summary>
internal sealed record Assessment(SettingEntry Entry, Reading Reading)
{
    public bool Satisfied => Reading.Effective == Entry.Desired;
}

/// <summary>The read and write passes shared by check and apply.</summary>
internal static class Engine
{
    /// <summary>Reads every setting the files name, reporting what cannot be read or satisfied.</summary>
    /// <returns>The settings that were read, satisfied or not.</returns>
    public static List<Assessment> ReadPass(IReadOnlyList<SettingsFile> files, SettingContext context, Report report)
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
                assessments.Add(new Assessment(entry, setting.Read(context)));
            }
            catch (Exception e) when (IsStorageError(e))
            {
                report.Add(new Finding(FindingKind.Failure, $"cannot tell the current value: {e.Message}", setting.QualifiedKey));
            }
        }
        return assessments;
    }

    public static void Check(IReadOnlyList<SettingsFile> files, SettingContext context, Report report)
    {
        foreach (var (entry, reading) in ReadPass(files, context, report))
        {
            report.Add(reading.Effective == entry.Desired
                ? new Finding(FindingKind.Satisfied, $"is {entry.Desired}, as the file wants.", entry.Setting.QualifiedKey)
                : new Finding(FindingKind.Drift, $"is {reading.Effective}; the file wants {entry.Desired}.", entry.Setting.QualifiedKey));
        }
    }

    /// <summary>Reads everything first, then writes each unsatisfied setting. A failed write does not stop the others.</summary>
    public static void Apply(IReadOnlyList<SettingsFile> files, SettingContext context, Report report)
    {
        var unsatisfied = ReadPass(files, context, report).Where(a => !a.Satisfied).ToList();
        foreach (var (entry, reading) in unsatisfied)
        {
            var setting = entry.Setting;
            try
            {
                setting.Write(context, entry.Desired);
                report.Add(new Finding(FindingKind.Changed, $"{reading.Effective} -> {entry.Desired}", setting.QualifiedKey));
            }
            catch (Exception e) when (IsStorageError(e))
            {
                report.Add(new Finding(FindingKind.Failure, $"could not write {entry.Desired}: {e.Message}", setting.QualifiedKey));
            }
        }
    }

    static bool IsStorageError(Exception e) =>
        e is SettingReadException or IOException or UnauthorizedAccessException or System.Security.SecurityException;
}
