using System.Text.RegularExpressions;
using Settle.Windows;

namespace Settle.Settings;

/// <summary>
/// How an account's hive stores one of its date and time formats, which is the same for users and for the system accounts.
/// </summary>
/// <param name="Key">The format's key inside its group, for example "shortDate".</param>
/// <param name="Name">The registry value that holds the format.</param>
/// <param name="DerivedNames">The registry values Windows derives from the format and writes with it.</param>
internal sealed partial record RegionalFormatStorage(
    string Key, RegionalFormatType Format, SettingType Type, string Name, IReadOnlyList<string> DerivedNames)
{
    /// <summary>The key in an account's hive that holds its formats.</summary>
    public const string RegistryKey = @"Control Panel\International";

    /// <summary>What Windows stores, not counting the terminating null.</summary>
    const int MaxLength = 79;

    static readonly SettingType DateFormat = SettingType.Text(
        DatePattern(), MaxLength, "a date format", "built from d, M, y, g, punctuation, and text in 'single quotes', such as \"yyyy-MM-dd\"");

    static readonly SettingType TimeFormat = SettingType.Text(
        TimePattern(), MaxLength, "a time format", "built from h, H, m, s, t, punctuation, and text in 'single quotes', such as \"HH:mm\"");

    /// <summary>Reads the format from an account's hive. An account that stores none uses its locale's, and without a locale, the PC's.</summary>
    /// <param name="hive">The hive's key under HKU.</param>
    public Reading ReadFrom(SettingContext context, string hive)
    {
        var location = Location(hive, Name);
        switch (context.Registry.Read(location))
        {
            case null:
                return new Reading(null, new TextValue(context.RegionalFormats.LocaleDefault(Format, Locale(context, hive))));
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

    /// <summary>
    /// Writes the format to an account's hive, with the values Windows derives from it, for accounts that the API cannot
    /// change. Null deletes them.
    /// </summary>
    public void WriteTo(SettingContext context, string hive, Value? stored)
    {
        if (stored is TextValue { Text: var text })
        {
            foreach (var (name, value) in (IEnumerable<(string, string)>)[(Name, text), .. Derive(Format, text)])
                context.Registry.Write(Location(hive, name), new StringData(value));
        }
        else
        {
            foreach (var name in (IEnumerable<string>)[Name, .. DerivedNames])
                context.Registry.Delete(Location(hive, name));
        }
    }

    public static RegistryValueName Location(string hive, string name) => new(RegistryRoot.Users, $@"{hive}\{RegistryKey}", name);

    public static IReadOnlyList<RegionalFormatStorage> All { get; } =
    [
        new("shortDate", RegionalFormatType.ShortDate, DateFormat, "sShortDate", ["iDate", "sDate"]),
        new("longDate", RegionalFormatType.LongDate, DateFormat, "sLongDate", []),
        new("shortTime", RegionalFormatType.ShortTime, TimeFormat, "sShortTime", []),
        new("longTime", RegionalFormatType.LongTime, TimeFormat, "sTimeFormat", ["iTime", "iTimePrefix", "iTLZero", "sTime"]),
    ];

    /// <summary>
    /// The derived values, as SetLocaleInfo computes them, for accounts that API cannot change. Windows ignores the stored
    /// ones, so they matter only to programs that read the registry themselves.
    /// </summary>
    public static IReadOnlyList<(string Name, string Value)> Derive(RegionalFormatType format, string text) => format switch
    {
        RegionalFormatType.ShortDate => DeriveDate(Pictures(text, "dMy")),
        RegionalFormatType.LongTime => DeriveTime(Pictures(text, "hHmst"), FirstSeparator(Pictures(text, "hHms"))),
        _ => [],
    };

    /// <summary>iDate is the order: 0 for month first, 1 for day first, and 2 for year first. sDate is the separator.</summary>
    static (string, string)[] DeriveDate(List<Picture> pictures)
    {
        // ddd and dddd are the day of the week, which has no place in the order.
        var order = string.Concat(pictures.Where(p => !(p.Letter == 'd' && p.Length > 2)).Select(p => p.Letter));
        var iDate = order.StartsWith('d') || order.StartsWith("yd", StringComparison.Ordinal) ? "1"
            : order.StartsWith("yM", StringComparison.Ordinal) ? "2"
            : "0";
        return [("iDate", iDate), ("sDate", FirstSeparator(pictures))];
    }

    /// <summary>
    /// iTime is 1 for a 24-hour clock, iTLZero is 1 for a leading zero on the hour, iTimePrefix is 1 when AM or PM comes
    /// first, and sTime is the separator.
    /// </summary>
    /// <param name="separator">The separator, for which t counts as text.</param>
    static (string, string)[] DeriveTime(List<Picture> pictures, string separator)
    {
        var hour = pictures.FindIndex(p => p.Letter is 'h' or 'H');
        return
        [
            ("iTime", Flag(hour < 0 || pictures[hour].Letter == 'H')),
            ("iTLZero", Flag(hour >= 0 && pictures[hour].Length > 1)),
            ("iTimePrefix", Flag(pictures.Count > 0 && pictures[0].Letter == 't')),
            ("sTime", separator),
        ];

        static string Flag(bool on) => on ? "1" : "0";
    }

    /// <summary>The text between the first two pictures.</summary>
    static string FirstSeparator(List<Picture> pictures) => pictures.Count > 1 ? pictures[1].Before : "";

    /// <param name="Letter">What the picture shows, for example y for the year.</param>
    /// <param name="Before">The text since the previous picture, without quotes.</param>
    readonly record struct Picture(char Letter, int Length, string Before);

    /// <param name="letters">The letters that are pictures. Any other, such as the era g, counts as text.</param>
    static List<Picture> Pictures(string format, string letters)
    {
        var pictures = new List<Picture>();
        var before = "";
        foreach (Match part in Parts().Matches(format))
        {
            if (letters.Contains(part.Value[0], StringComparison.Ordinal))
            {
                pictures.Add(new Picture(part.Value[0], part.Length, before));
                before = "";
            }
            else
            {
                before += part.Value[0] == '\'' ? part.Value[1..^1].Replace("''", "'", StringComparison.Ordinal) : part.Value;
            }
        }
        return pictures;
    }

    // Windows accepts even "banana" as a time format, so settle checks formats itself, which also catches slips such as
    // YYYY-MM-DD. At least one picture is required, as Windows requires for dates. The default formats of all 928 locales in
    // build 26300 match, so settle can record and restore them.
    [GeneratedRegex("^(?:g|'[^']*'|[^A-Za-z'])*[dMy](?:[dMyg]|'[^']*'|[^A-Za-z'])*$")]
    private static partial Regex DatePattern();

    [GeneratedRegex("^(?:'[^']*'|[^A-Za-z'])*[hHmst](?:[hHmst]|'[^']*'|[^A-Za-z'])*$")]
    private static partial Regex TimePattern();

    /// <summary>One picture (a run of one letter), quoted text, or a run of other characters.</summary>
    [GeneratedRegex(@"([A-Za-z])\1*|'(?:[^']|'')*'|[^A-Za-z']+")]
    private static partial Regex Parts();
}
