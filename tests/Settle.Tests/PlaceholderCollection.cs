using System.Text;
using Settle.Windows;

namespace Settle.Tests;

/// <summary>
/// Builds Start's placeholder collection as CloudStore stores it, from scratch: a 20-byte header, then a Bond compact binary
/// struct whose field 0 maps each placeholder's tile ID to its details. The details mirror the fields Windows writes; the apps
/// are made up.
/// </summary>
internal static class PlaceholderCollection
{
    public const string Cache = @"Software\Microsoft\Windows\CurrentVersion\CloudStore\Store\Cache\DefaultAccount";
    public const string Device = "$de${3f2504e0-4f89-41d3-9a0c-0305e82c3301}";

    /// <summary>Where Windows keeps the collection, under a prefix that differs between PCs.</summary>
    public static RegistryValueName Data(string device = Device) =>
        new(RegistryRoot.CurrentUser, $@"{Cache}\{device}$$windows.data.placeholdertilecollection\Current", "Data");

    /// <summary>The copy Start derives for the apps it names that are installed, which settle leaves alone.</summary>
    public static RegistryValueName LocalData(string device = Device) =>
        new(RegistryRoot.CurrentUser, $@"{Cache}\{device}$$windows.data.placeholdertilecollectionlocal\Current", "Data");

    /// <summary>What Windows leaves in place of a deleted collection, and what a new account starts with: an empty struct.</summary>
    public static BinaryData Empty => new([.. Header(), 0]);

    /// <summary>Whether data is an empty collection, written at any time.</summary>
    public static bool IsEmpty(RegistryData? data) =>
        data is BinaryData { Value: { Length: 21 } value } && value.AsSpan(0, 4).SequenceEqual(Empty.Value.AsSpan(0, 4)) && value.AsSpan(12).SequenceEqual(Empty.Value.AsSpan(12));

    /// <param name="apps">The app user model IDs of packaged apps to name, such as <c>Contoso.App_abcd!App</c>.</param>
    public static BinaryData With(params string[] apps)
    {
        var data = new List<byte>(Header());
        Field(data, 0, Map);
        data.AddRange([WString, Struct]);
        VarUInt(data, (ulong)apps.Length);
        foreach (var app in apps)
        {
            var family = app[..app.IndexOf('!', StringComparison.Ordinal)];
            WideString(data, $"P~{app}");
            Text(data, 0, $"P~{app}");
            Text(data, 10, family.Split('.', '_')[1]);
            Text(data, 110, "9NZZZZZZZZZZ");
            Text(data, 120, "0010");
            Text(data, 125, "msft_1");
            Text(data, 140, family);
            Int(data, 150, 0);
            Field(data, 160, Bool);
            data.Add(0);
            Int(data, 180, 1);
            Int(data, 184, 1);
            Field(data, 200, Struct);
            Text(data, 0, $"{{{Guid.NewGuid().ToString().ToUpperInvariant()}}}");
            data.Add(Stop);
            Field(data, 300, Set);
            data.Add(WString);
            VarUInt(data, 1);
            WideString(data, "AllApps");
            data.Add(Stop);
        }
        data.Add(Stop);
        return new([.. data]);
    }

    const byte Stop = 0, Bool = 2, Int32 = 16, Struct = 10, Set = 12, Map = 13, WString = 18;

    /// <summary>A version, the time written, four zero bytes, and "CB" for compact binary, version 1.</summary>
    static byte[] Header() =>
        [2, 0, 0, 0, .. BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()), 0, 0, 0, 0, (byte)'C', (byte)'B', 1, 0];

    static void Field(List<byte> data, int id, byte type)
    {
        if (id <= 5)
        {
            data.Add((byte)(id << 5 | type));
        }
        else if (id <= 0xFF)
        {
            data.Add((byte)(6 << 5 | type));
            data.Add((byte)id);
        }
        else
        {
            data.Add((byte)(7 << 5 | type));
            data.AddRange(BitConverter.GetBytes((ushort)id));
        }
    }

    static void Text(List<byte> data, int id, string text)
    {
        Field(data, id, WString);
        WideString(data, text);
    }

    static void Int(List<byte> data, int id, int value)
    {
        Field(data, id, Int32);
        VarUInt(data, (uint)(value << 1 ^ value >> 31));
    }

    static void WideString(List<byte> data, string text)
    {
        VarUInt(data, (ulong)text.Length);
        data.AddRange(Encoding.Unicode.GetBytes(text));
    }

    static void VarUInt(List<byte> data, ulong value)
    {
        do
        {
            var b = (byte)(value & 0x7F);
            value >>= 7;
            data.Add(value == 0 ? b : (byte)(b | 0x80));
        }
        while (value != 0);
    }
}
