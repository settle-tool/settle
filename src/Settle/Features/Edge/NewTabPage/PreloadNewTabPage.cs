using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Edge;

/// <summary>Whether Edge loads the new tab page in the background before you open it.</summary>
internal sealed class PreloadNewTabPage() : ProfileBoolSetting(ChromiumBrowser.Edge)
{
    public override string Key => "profile.newTabPage.preload";

    protected override Preference Preference { get; } = new("ntp.enable_prerender");

    protected override bool WhenMissing => true;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override PolicyReading? ReadPolicy(SettingContext context) => Browser.ReadBoolPolicy(context, "NewTabPagePrerenderEnabled");
}
