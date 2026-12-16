using Settle.Windows;

namespace Settle.Tests;

/// <summary>
/// Regional formats over the in-memory registry, for an account whose locale is en-US. Writes land in the values Windows
/// uses, and fail when the registry's do.
/// </summary>
internal sealed class FakeRegionalFormats(FakeRegistry registry) : IRegionalFormats
{
    /// <summary>How many times running apps were told that formats changed.</summary>
    public int Notifications { get; private set; }

    /// <summary>A format that Windows rejects.</summary>
    public string? Rejected { get; set; }

    public static RegistryValueName Location(RegionalFormatType type) => new(
        RegistryRoot.CurrentUser,
        @"Control Panel\International",
        type switch
        {
            RegionalFormatType.ShortDate => "sShortDate",
            RegionalFormatType.LongDate => "sLongDate",
            RegionalFormatType.ShortTime => "sShortTime",
            _ => "sTimeFormat",
        });

    public string LocaleDefault(RegionalFormatType type) => type switch
    {
        RegionalFormatType.ShortDate => "M/d/yyyy",
        RegionalFormatType.LongDate => "dddd, MMMM d, yyyy",
        RegionalFormatType.ShortTime => "h:mm tt",
        _ => "h:mm:ss tt",
    };

    public string LocaleDefault(RegionalFormatType type, string locale) => (locale, type) switch
    {
        ("en-US" or IRegionalFormats.SystemLocale, _) => LocaleDefault(type),
        ("de-DE", RegionalFormatType.ShortDate) => "dd.MM.yyyy",
        ("de-DE", RegionalFormatType.LongDate) => "dddd, d. MMMM yyyy",
        ("de-DE", RegionalFormatType.ShortTime) => "HH:mm",
        ("de-DE", _) => "HH:mm:ss",
        _ => throw new IOException("The parameter is incorrect."),
    };

    public void Set(RegionalFormatType type, string format)
    {
        if (format == Rejected)
            throw new IOException("The parameter is incorrect.");
        registry.Write(Location(type), new StringData(format));
    }

    public void NotifyChanged() => Notifications++;
}
