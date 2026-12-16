using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsMachine;

/// <summary>
/// One date or time format of the welcome screen and system accounts, which Control Panel's Copy settings treats as one.
/// The API that sets the signed-in account's formats cannot reach them, so settle writes their hives, as Copy settings does.
/// Nothing is told about the change, so this is not a batch: programs read their account's formats when they start.
/// </summary>
internal sealed class SystemRegionalFormat(RegionalFormatStorage storage) : Setting
{
    /// <summary>Where each account's hive is. The welcome screen runs as LocalSystem.</summary>
    static readonly (string Hive, string Account)[] Accounts =
    [
        (".DEFAULT", "the welcome screen"),
        ("S-1-5-19", "LocalService"),
        ("S-1-5-20", "NetworkService"),
    ];

    public static IReadOnlyList<Setting> Settings { get; } = [.. RegionalFormatStorage.All.Select(s => new SystemRegionalFormat(s))];

    public override FileType FileType => FileType.WindowsMachine;
    public override string Key => $"systemAccounts.regionalFormat.{storage.Key}";
    public override SettingType Type => storage.Type;

    /// <summary>Every PC has these accounts.</summary>
    public override bool IsPresent(SettingContext context) => true;

    /// <summary>The value they share. State holds one original for them, so if they differ, settle could not restore them.</summary>
    public override Reading Read(SettingContext context)
    {
        var readings = Accounts.Select(a => Read(context, a.Hive)).ToList();
        if (readings.Distinct().Count() == 1)
            return readings[0];
        var each = Accounts.Zip(readings, (a, r) => $"{a.Account} has {r.Stored?.ToJson() ?? "none of its own"}").ToList();
        throw new SettingReadException(
            $"the system accounts' formats differ ({string.Join(", ", each[..^1])}, and {each[^1]}), and settle could restore only one. "
            + "Make them the same with 'Copy settings...' on the Administrative tab of the Region control panel, then run settle again.");
    }

    /// <summary>An account that stores no format uses its locale's, and without a locale, the PC's.</summary>
    Reading Read(SettingContext context, string hive)
    {
        var location = Location(hive, storage.Name);
        if (!context.Registry.KeyExists(location.Root, location.Key))
            throw new SettingReadException($@"{RegistryValueName.RootName(location.Root)}\{location.Key} does not exist.");
        switch (context.Registry.Read(location))
        {
            case null:
                return new Reading(null, new TextValue(context.RegionalFormats.LocaleDefault(storage.Format, Locale(context, hive))));
            case StringData { Value: var text } when Type.Accepts(text):
                return new Reading(new TextValue(text), new TextValue(text));
            case var other:
                throw new SettingReadException($"{location} holds {other}; expected {Type.Description}.");
        }
    }

    static string Locale(SettingContext context, string hive)
    {
        var location = Location(hive, "LocaleName");
        return context.Registry.Read(location) switch
        {
            null => IRegionalFormats.SystemLocale,
            StringData { Value: var name } => name,
            var other => throw new SettingReadException($"{location} holds {other}; expected a locale name."),
        };
    }

    public override void Write(SettingContext context, Value? stored)
    {
        if (stored is not (null or TextValue))
            throw new ArgumentException($"{QualifiedKey} takes text, not {stored}.", nameof(stored));
        foreach (var (hive, _) in Accounts)
        {
            if (stored is TextValue { Text: var text })
            {
                foreach (var (name, value) in (IEnumerable<(string, string)>)[(storage.Name, text), .. RegionalFormatStorage.Derive(storage.Format, text)])
                    context.Registry.Write(Location(hive, name), new StringData(value));
            }
            else
            {
                foreach (var name in (IEnumerable<string>)[storage.Name, .. storage.DerivedNames])
                    context.Registry.Delete(Location(hive, name));
            }
        }
    }

    static RegistryValueName Location(string hive, string name) => new(RegistryRoot.Users, $@"{hive}\{RegionalFormatStorage.RegistryKey}", name);
}
