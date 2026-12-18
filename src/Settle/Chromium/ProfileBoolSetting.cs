using System.Text.Json;
using Settle.Settings;

namespace Settle.Chromium;

/// <summary>A boolean in a profile's Preferences file.</summary>
internal abstract class ProfileBoolSetting(ChromiumBrowser browser) : ProfilePreferenceSetting(browser)
{
    /// <summary>The value that applies when the preference is not stored.</summary>
    protected abstract bool WhenMissing { get; }

    public sealed override SettingType Type => SettingType.Boolean;

    protected sealed override Value Missing => WhenMissing ? BoolValue.True : BoolValue.False;

    protected sealed override Value FromStored(JsonElement stored, string file) =>
        stored.ValueKind is JsonValueKind.True or JsonValueKind.False ? (stored.GetBoolean() ? BoolValue.True : BoolValue.False)
        : throw new SettingReadException($"{Preference} in {file} is {stored.GetRawText()}; expected true or false.");

    protected sealed override string ToStored(Value value) =>
        value is BoolValue ? value.ToJson() : throw new ArgumentException($"{QualifiedKey} takes true or false, not {value}.", nameof(value));
}
