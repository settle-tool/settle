using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Edge;

/// <summary>
/// Whether sites may use identifiers for protected content, as Edge's content setting for them. Its switch writes 1 when turned on
/// and 0 when turned off, and shows 2 (block) as off.
/// </summary>
internal sealed class ProtectedContentIds() : ProfileNumberSetting(ChromiumBrowser.Edge)
{
    public override string Key => "profile.siteSettings.protectedContentIds";

    public override SettingType Type => SettingType.Boolean;

    protected override Preference Preference { get; } = new("profile.default_content_setting_values.protected_media_identifier");

    protected override Value Missing => BoolValue.True;

    protected override IReadOnlyList<(int Stored, Value Value)> Numbers { get; } = [(1, BoolValue.True), (0, BoolValue.False), (2, BoolValue.False)];

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override PolicyReading? ReadPolicy(SettingContext context) => Browser.ReadBoolPolicy(context, "ProtectedContentIdentifiersAllowed");
}
