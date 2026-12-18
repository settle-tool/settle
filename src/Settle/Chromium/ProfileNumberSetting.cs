using System.Text.Json;
using Settle.Settings;

namespace Settle.Chromium;

/// <summary>A number in a profile's Preferences file that stands for one of a setting's values.</summary>
internal abstract class ProfileNumberSetting(ChromiumBrowser browser) : ProfilePreferenceSetting(browser)
{
    /// <summary>
    /// The numbers the browser stores and the values they mean. Several numbers can mean one value; settle writes the first,
    /// which is what the browser's own page writes.
    /// </summary>
    protected abstract IReadOnlyList<(int Stored, Value Value)> Numbers { get; }

    protected sealed override Value FromStored(JsonElement stored, string file)
    {
        if (stored.ValueKind == JsonValueKind.Number && stored.TryGetInt32(out var number))
        {
            foreach (var (n, value) in Numbers)
            {
                if (n == number)
                    return value;
            }
        }
        var known = Numbers.Select(n => n.Stored.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList();
        var expected = known.Count == 2 ? $"{known[0]} or {known[1]}" : $"{string.Join(", ", known[..^1])}, or {known[^1]}";
        throw new SettingReadException($"{Preference} in {file} is {stored.GetRawText()}; expected {expected}.");
    }

    protected sealed override string ToStored(Value value) =>
        Numbers.First(n => n.Value == value).Stored.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
