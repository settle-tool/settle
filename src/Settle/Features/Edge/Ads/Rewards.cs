using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Edge;

/// <summary>Whether Edge shows Microsoft Rewards offers and earns points.</summary>
internal sealed class Rewards() : ProfileBoolSetting(ChromiumBrowser.Edge)
{
    public override string Key => "profile.ads.rewards";

    protected override Preference Preference { get; } = new("edge_rewards.show");

    protected override bool WhenMissing => true;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override PolicyReading? ReadPolicy(SettingContext context) => Browser.ReadBoolPolicy(context, "ShowMicrosoftRewards");
}
