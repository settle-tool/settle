using System.Text.RegularExpressions;
using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>
/// The account's date and time formats. They are a batch so that running apps are told once, after the last one. A future
/// locale setting joins it and goes first, because changing the locale resets every format.
/// </summary>
internal sealed partial class RegionalFormat : SettingBatch
{
    /// <summary>What Windows stores, not counting the terminating null.</summary>
    const int MaxLength = 79;

    static readonly SettingType DateFormat = SettingType.Text(
        DatePattern(), MaxLength, "a date format", "built from d, M, y, g, punctuation, and text in 'single quotes', such as \"yyyy-MM-dd\"");

    static readonly SettingType TimeFormat = SettingType.Text(
        TimePattern(), MaxLength, "a time format", "built from h, H, m, s, t, punctuation, and text in 'single quotes', such as \"HH:mm\"");

    static readonly RegionalFormat Batch = new();

    public static IReadOnlyList<Setting> Settings { get; } =
    [
        new Format("shortDate", RegionalFormatType.ShortDate, DateFormat, "sShortDate", ["iDate", "sDate"]),
        new Format("longDate", RegionalFormatType.LongDate, DateFormat, "sLongDate", []),
        new Format("shortTime", RegionalFormatType.ShortTime, TimeFormat, "sShortTime", []),
        new Format("longTime", RegionalFormatType.LongTime, TimeFormat, "sTimeFormat", ["iTime", "iTimePrefix", "iTLZero", "sTime"]),
    ];

    public override void Write(SettingContext context, IReadOnlyList<SettingWrite> writes)
    {
        foreach (var write in writes)
            write.Attempt(context);
        if (writes.Any(w => w.Error is null))
            context.RegionalFormats.NotifyChanged();
    }

    // Windows accepts even "banana" as a time format, so settle checks formats itself, which also catches slips such as
    // YYYY-MM-DD. At least one picture is required, as Windows requires for dates. The default formats of all 928 locales in
    // build 26300 match, so settle can record and restore them.
    [GeneratedRegex("^(?:g|'[^']*'|[^A-Za-z'])*[dMy](?:[dMyg]|'[^']*'|[^A-Za-z'])*$")]
    private static partial Regex DatePattern();

    [GeneratedRegex("^(?:'[^']*'|[^A-Za-z'])*[hHmst](?:[hHmst]|'[^']*'|[^A-Za-z'])*$")]
    private static partial Regex TimePattern();

    /// <param name="name">The registry value that holds the format.</param>
    /// <param name="derived">The registry values Windows derives from the format and writes with it.</param>
    sealed class Format(string key, RegionalFormatType format, SettingType type, string name, string[] derived) : Setting
    {
        const string PolicyKey = @"Software\Policies\Microsoft\Control Panel\International";

        readonly RegistryValueName location = new(RegistryRoot.CurrentUser, @"Control Panel\International", name);

        public override FileType FileType => FileType.WindowsUser;
        public override string Key => $"regionalFormat.{key}";
        public override SettingType Type => type;
        public override SettingBatch Batch => RegionalFormat.Batch;

        /// <summary>Every Windows account has regional formats.</summary>
        public override bool IsPresent(SettingContext context) => true;

        /// <summary>An account that stores no format, as a new one does not, uses its locale's.</summary>
        public override Reading Read(SettingContext context)
        {
            switch (context.Registry.Read(location))
            {
                case null:
                    return new Reading(null, new TextValue(context.RegionalFormats.LocaleDefault(format)));
                case StringData { Value: var text } when type.Accepts(text):
                    return new Reading(new TextValue(text), new TextValue(text));
                case var other:
                    throw new SettingReadException($"{location} holds {other}; expected {type.Description}.");
            }
        }

        /// <summary>
        /// The policy against user overrides freezes the formats as they are: Windows refuses to change them. A direct
        /// registry write would still take effect, which is why settle never makes one.
        /// </summary>
        public override PolicyReading? ReadPolicy(SettingContext context)
        {
            var freezing = new List<RegistryValueName>();
            foreach (var root in (RegistryRoot[])[RegistryRoot.LocalMachine, RegistryRoot.CurrentUser])
            {
                var policy = new RegistryValueName(root, PolicyKey, "PreventUserOverrides");
                switch (context.Registry.Read(policy))
                {
                    case null:
                        break;
                    case DwordData dword:
                        if (dword.Value == 1)
                            freezing.Add(policy);
                        break;
                    case var other:
                        throw new SettingReadException($"{policy} holds {other}; expected a DWORD.");
                }
            }
            return freezing.Count == 0
                ? null
                : new PolicyReading(Read(context).Effective, [], string.Join("; ", freezing.Select(p => $"{p} is 1")));
        }

        /// <summary>
        /// Removing a format first sets the locale's own, so that a policy can refuse the change, then deletes what
        /// Windows stored.
        /// </summary>
        public override void Write(SettingContext context, Value? stored)
        {
            if (stored is TextValue value)
            {
                context.RegionalFormats.Set(format, value.Text);
                return;
            }
            if (stored is not null)
                throw new ArgumentException($"{QualifiedKey} takes text, not {stored}.", nameof(stored));
            context.RegionalFormats.Set(format, context.RegionalFormats.LocaleDefault(format));
            context.Registry.Delete(location);
            foreach (var derivedName in derived)
                context.Registry.Delete(location with { Name = derivedName });
        }
    }
}
