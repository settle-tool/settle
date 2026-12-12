using Settle.Files;
using Settle.Results;

namespace Settle.Settings;

/// <summary>A setting whose effective value differs from what its file asks for.</summary>
internal sealed record Unsatisfied(SettingEntry Entry, Reading Reading);

/// <summary>The read and write passes shared by check and apply.</summary>
internal static class Engine
{
    /// <summary>Reads every setting the files name, reporting what cannot be read or satisfied.</summary>
    /// <returns>The settings that are not in the files' state.</returns>
    public static List<Unsatisfied> ReadPass(IReadOnlyList<SettingsFile> files, SettingContext context, Report report)
    {
        var unsatisfied = new List<Unsatisfied>();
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
                var reading = setting.Read(context);
                if (reading.Effective != entry.Desired)
                    unsatisfied.Add(new Unsatisfied(entry, reading));
            }
            catch (Exception e) when (e is SettingReadException or IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                report.Add(new Finding(FindingKind.Failure, $"cannot tell the current value: {e.Message}", setting.QualifiedKey));
            }
        }
        return unsatisfied;
    }

    public static void Check(IReadOnlyList<SettingsFile> files, SettingContext context, Report report)
    {
        foreach (var (entry, reading) in ReadPass(files, context, report))
        {
            report.Add(new Finding(
                FindingKind.Drift,
                $"is {reading.Effective}; the file wants {entry.Desired}.",
                entry.Setting.QualifiedKey));
        }
    }
}
