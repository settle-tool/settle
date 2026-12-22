using System.Text.Json;
using Settle.Settings;

namespace Settle.Chromium;

/// <summary>A boolean in a profile's Preferences file.</summary>
internal abstract class ProfileBoolSetting(ChromiumBrowser browser) : ProfilePreferenceSetting(browser)
{
    /// <summary>The value that applies when the preference is not stored.</summary>
    protected abstract bool WhenMissing { get; }

    /// <summary>Whether the stored value is the opposite of the setting's, as for a preference that hides something.</summary>
    protected virtual bool Inverted => false;

    public sealed override SettingType Type => SettingType.Boolean;

    protected sealed override Value Missing => Of(WhenMissing);

    protected sealed override Value FromStored(JsonElement stored, string file) =>
        stored.ValueKind is JsonValueKind.True or JsonValueKind.False ? Of(stored.GetBoolean() != Inverted)
        : throw new SettingReadException($"{Preference} in {file} is {stored.GetRawText()}; expected true or false.");

    protected sealed override string ToStored(Value value) =>
        value is BoolValue on ? Of(on.On != Inverted).ToJson() : throw new ArgumentException($"{QualifiedKey} takes true or false, not {value}.", nameof(value));

    static BoolValue Of(bool on) => on ? BoolValue.True : BoolValue.False;
}
