using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Edge;

/// <summary>Whether Edge shares your browsing data with Windows features such as Search.</summary>
internal sealed class ShareBrowsingData() : ProfileBoolSetting(ChromiumBrowser.Edge)
{
    public override string Key => "profile.windowsIntegration.shareBrowsingData";

    protected override Preference Preference { get; } = new("local_browser_data_share.enabled");

    protected override bool WhenMissing => true;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override PolicyReading? ReadPolicy(SettingContext context) => Browser.ReadBoolPolicy(context, "LocalBrowserDataShareEnabled");
}
