namespace Settle.Windows;

/// <summary>The date and time formats an account can override. The values are the LCTYPE constants Windows uses.</summary>
internal enum RegionalFormatType : uint
{
    ShortDate = 0x1F, // LOCALE_SSHORTDATE
    LongDate = 0x20, // LOCALE_SLONGDATE
    ShortTime = 0x79, // LOCALE_SSHORTTIME
    LongTime = 0x1003, // LOCALE_STIMEFORMAT
}

/// <summary>The signed-in account's regional formats, so tests can supply in-memory ones.</summary>
internal interface IRegionalFormats
{
    /// <summary>The format the account's locale uses when the account does not override it.</summary>
    string LocaleDefault(RegionalFormatType type);

    /// <summary>The format a locale uses.</summary>
    /// <param name="locale">The locale's name, for example en-US, or <see cref="SystemLocale"/>.</param>
    string LocaleDefault(RegionalFormatType type, string locale);

    /// <summary>Names the PC's own locale, which accounts without one use.</summary>
    const string SystemLocale = "!x-sys-default-locale";

    /// <summary>Overrides a format. Windows also updates the values it derives from it, such as iDate and sDate.</summary>
    /// <exception cref="UnauthorizedAccessException">A policy prevents overrides.</exception>
    /// <exception cref="IOException">Windows rejected the format.</exception>
    void Set(RegionalFormatType type, string format);

    /// <summary>Tells running apps that formats changed, as Settings does after each change.</summary>
    void NotifyChanged();
}
