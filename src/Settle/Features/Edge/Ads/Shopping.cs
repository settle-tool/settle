using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Edge;

/// <summary>Whether Edge offers coupons, price comparisons, and cashback on shopping sites.</summary>
internal sealed class Shopping() : ProfileBoolSetting(ChromiumBrowser.Edge)
{
    public override string Key => "profile.ads.shopping";

    protected override Preference Preference { get; } = new("edge_shopping_assistant_enabled");

    protected override bool WhenMissing => true;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override PolicyReading? ReadPolicy(SettingContext context) => Browser.ReadBoolPolicy(context, "EdgeShoppingAssistantEnabled");
}
