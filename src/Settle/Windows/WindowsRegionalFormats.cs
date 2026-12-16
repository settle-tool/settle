using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Settle.Windows;

[SupportedOSPlatform("windows")]
internal sealed partial class WindowsRegionalFormats : IRegionalFormats
{
    const uint UserDefaultLocale = 0x400;
    const uint NoUserOverride = 0x80000000;
    const int MaxLength = 80; // including the terminating null
    const int ErrorAccessDisabledByPolicy = 1260;

    const nint BroadcastWindow = 0xFFFF;
    const uint SettingChange = 0x001A;
    const uint AbortIfHung = 0x0002;
    const uint TimeoutMilliseconds = 1000; // for each window

    public string LocaleDefault(RegionalFormatType type) => Default(type, null);

    public string LocaleDefault(RegionalFormatType type, string locale) => Default(type, locale);

    /// <param name="locale">The locale's name, or null for the signed-in account's.</param>
    static string Default(RegionalFormatType type, string? locale)
    {
        var buffer = new char[MaxLength];
        var length = GetLocaleInfoEx(locale, (uint)type | NoUserOverride, buffer, buffer.Length);
        if (length == 0)
            throw new IOException($"Windows did not report the locale's format: {LastError().Message}");
        return new string(buffer, 0, length - 1);
    }

    public void Set(RegionalFormatType type, string format)
    {
        if (SetLocaleInfoW(UserDefaultLocale, (uint)type, format))
            return;
        var error = LastError();
        if (error.NativeErrorCode == ErrorAccessDisabledByPolicy)
            throw new UnauthorizedAccessException("A policy prevents changing regional formats.");
        throw new IOException(error.Message);
    }

    /// <summary>Best effort: an app that does not respond sees the new formats when it restarts.</summary>
    public void NotifyChanged() =>
        SendMessageTimeoutW(BroadcastWindow, SettingChange, 0, "intl", AbortIfHung, TimeoutMilliseconds, out _);

    static Win32Exception LastError() => new(Marshal.GetLastPInvokeError());

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial int GetLocaleInfoEx(string? locale, uint type, [Out] char[] data, int length);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetLocaleInfoW(uint locale, uint type, string data);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial nint SendMessageTimeoutW(
        nint window, uint message, nint wParam, string lParam, uint flags, uint timeout, out nint result);
}
