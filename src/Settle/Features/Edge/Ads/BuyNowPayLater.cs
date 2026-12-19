using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Edge;

/// <summary>
/// Whether Edge offers to pay later at checkout. Edge greys out its switch, so while Edge syncs settings, when sync would put back
/// an edit, settle cannot change it at all.
/// </summary>
internal sealed class BuyNowPayLater() : ProfileBoolSetting(ChromiumBrowser.Edge)
{
    public override string Key => "profile.ads.buyNowPayLater";

    protected override Preference Preference { get; } = new("edge_wallet_bnpl_enabled");

    protected override bool WhenMissing => true;

    public override bool Syncs => true;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override string? Unsatisfiable(SettingContext context, Value desired) =>
        SyncUndoesEdits(context)
            ? $"is {Read(context).Effective}, and while Edge syncs settings, sync puts back the account's value and Edge greys out the switch, "
                + $"so {desired} cannot take effect. To change it, turn off \"Settings\" in Edge's sync settings, then run settle again."
            : null;
}
