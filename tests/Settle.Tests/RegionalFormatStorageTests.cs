using Settle.Settings;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>
/// The values Windows derives from a format. Each case is what SetLocaleInfo wrote in build 26100; the fast tier compares
/// more formats with the Windows it runs on.
/// </summary>
public class RegionalFormatStorageTests
{
    [Theory]
    [InlineData("M/d/yyyy", "0", "/")]
    [InlineData("dd/MM/yyyy", "1", "/")]
    [InlineData("yyyy-MM-dd", "2", "-")]
    [InlineData("yyyy. MM. dd.", "2", ". ")]
    [InlineData("d.M.yyyy 'r.'", "1", ".")]
    [InlineData("yyyy'年'M'月'd'日'", "2", "年")]
    [InlineData("'x'dd-MM-yy", "1", "-")]
    [InlineData("MMM d, yyyy", "0", " ")]
    [InlineData("dddd d/M/yyyy", "1", " ")]
    [InlineData("ddd, M/d/yy", "0", ", ")]
    [InlineData("dddd yyyy/MM/dd", "2", " ")]
    [InlineData("dddd", "0", "")]
    [InlineData("yyyy", "0", "")]
    [InlineData("M", "0", "")]
    [InlineData("d", "1", "")]
    [InlineData("yyyy/d/M", "1", "/")]
    [InlineData("M yyyy", "0", " ")]
    [InlineData("dMyyyy", "1", "")]
    [InlineData("d 'de' MMMM", "1", " de ")]
    [InlineData("gg yyyy/MM/dd", "2", "/")]
    [InlineData("g d-M-y", "1", "-")]
    [InlineData("/d-M.y", "1", "-")]
    [InlineData("yy''MM-dd", "2", "")]
    [InlineData("d--M--yyyy", "1", "--")]
    [InlineData("d'/'M-yyyy", "1", "/")]
    [InlineData("y/g/M/d", "2", "/g/")]
    [InlineData("dddd-g-yyyy/M/d", "2", "-g-")]
    [InlineData("d'o''c'M/y", "1", "o'c")]
    public void Short_date(string format, string order, string separator) =>
        Assert.Equal([("iDate", order), ("sDate", separator)], RegionalFormatStorage.Derive(RegionalFormatType.ShortDate, format));

    [Theory]
    [InlineData("h:mm:ss tt", "0", "0", "0", ":")]
    [InlineData("HH:mm:ss", "1", "1", "0", ":")]
    [InlineData("H:mm:ss", "1", "0", "0", ":")]
    [InlineData("hh:mm:ss tt", "0", "1", "0", ":")]
    [InlineData("tt h:mm:ss", "0", "0", "1", ":")]
    [InlineData("tthh:mm:ss", "0", "1", "1", ":")]
    [InlineData("HH'h'mm'm'ss", "1", "1", "0", "h")]
    [InlineData("HH' h 'mm", "1", "1", "0", " h ")]
    [InlineData("mm:ss", "1", "0", "0", ":")]
    [InlineData("ss", "1", "0", "0", "")]
    [InlineData("tt", "1", "0", "1", "")]
    [InlineData("h", "0", "0", "0", "")]
    [InlineData("H", "1", "0", "0", "")]
    [InlineData("h-mm:ss", "0", "0", "0", "-")]
    [InlineData("'x'H:mm", "1", "0", "0", ":")]
    [InlineData("'H'h:mm", "0", "0", "0", ":")]
    [InlineData("mm:HH", "1", "1", "0", ":")]
    [InlineData("tt mm:hh", "0", "1", "1", ":")]
    [InlineData("H' Uhr 'mm", "1", "0", "0", " Uhr ")]
    [InlineData("HHmmss", "1", "1", "0", "")]
    [InlineData("h:mm:ss'tt'", "0", "0", "0", ":")]
    [InlineData("hH:mm", "0", "0", "0", "")]
    [InlineData("Hh:mm", "1", "0", "0", "")]
    [InlineData("ss:mm:HH", "1", "1", "0", ":")]
    [InlineData(":H-mm", "1", "0", "0", "-")]
    [InlineData("HH''mm:ss", "1", "1", "0", "")]
    [InlineData("t HH:mm", "1", "1", "1", ":")]
    [InlineData("mm:ss tt", "1", "0", "0", ":")]
    [InlineData("h tt", "0", "0", "0", "")]
    [InlineData("h tt:mm", "0", "0", "0", " tt:")]
    [InlineData("mm tt hh", "0", "1", "0", " tt ")]
    [InlineData("h'a' t 'b'mm", "0", "0", "0", "a t b")]
    public void Long_time(string format, string clock, string leadingZero, string markerFirst, string separator) =>
        Assert.Equal(
            [("iTime", clock), ("iTLZero", leadingZero), ("iTimePrefix", markerFirst), ("sTime", separator)],
            RegionalFormatStorage.Derive(RegionalFormatType.LongTime, format));

    [Fact]
    public void Nothing_derives_from_the_other_formats()
    {
        Assert.Empty(RegionalFormatStorage.Derive(RegionalFormatType.LongDate, "dddd, d MMMM yyyy"));
        Assert.Empty(RegionalFormatStorage.Derive(RegionalFormatType.ShortTime, "HH:mm"));
    }
}
