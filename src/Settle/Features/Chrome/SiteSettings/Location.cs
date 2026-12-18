using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Chrome;

/// <summary>Whether sites may ask for your location, as Chrome's content setting for geolocation.</summary>
internal sealed class Location() : ProfileNumberSetting(ChromiumBrowser.Chrome)
{
    static readonly TextValue Ask = new("ask");
    static readonly TextValue Block = new("block");

    public override string Key => "profile.siteSettings.location";

    public override SettingType Type { get; } = SettingType.Choice("a location choice", orFalse: false, "ask", "block");

    protected override Preference Preference { get; } = new("profile.default_content_setting_values.geolocation");

    protected override Value Missing => Ask;

    protected override IReadOnlyList<(int Stored, Value Value)> Numbers { get; } = [(2, Block), (3, Ask)];

    /// <summary>Without Chrome, no site can see the location.</summary>
    public override IReadOnlyCollection<Value> AbsenceSatisfies => [Block];

    /// <summary>The policy keeps its own preference, which wins over the user's. It can also allow every site, which Chrome's page cannot.</summary>
    public override PolicyReading? ReadPolicy(SettingContext context) =>
        Browser.ReadNumberPolicy(context, "DefaultGeolocationSetting", [(1, new TextValue("allow")), (2, Block), (3, Ask)]);
}
