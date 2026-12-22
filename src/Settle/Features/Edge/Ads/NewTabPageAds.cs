using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Edge;

/// <summary>Whether Edge's new tab page shows sponsored links among its quick links. Edge stores whether to hide them.</summary>
internal sealed class NewTabPageAds() : ProfileBoolSetting(ChromiumBrowser.Edge)
{
    public override string Key => "profile.ads.newTabPage";

    protected override Preference Preference { get; } = new("ntp.hide_default_top_sites");

    protected override bool Inverted => true;

    protected override bool WhenMissing => true;

    public override bool Syncs => true;

    protected override bool HasSettingsSwitch => false;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override PolicyReading? ReadPolicy(SettingContext context) => Browser.ReadBoolPolicy(context, "NewTabPageHideDefaultTopSites", on: false);
}
