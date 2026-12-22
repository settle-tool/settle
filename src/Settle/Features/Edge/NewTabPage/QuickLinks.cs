using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Edge;

/// <summary>Whether Edge's new tab page shows links to sites under its search box, and how many rows of them.</summary>
internal sealed class QuickLinks() : ProfileNumberSetting(ChromiumBrowser.Edge)
{
    static readonly TextValue OneRow = new("oneRow");
    static readonly TextValue TwoRows = new("twoRows");

    public override string Key => "profile.newTabPage.quickLinks";

    public override SettingType Type { get; } = SettingType.Choice("a number of rows", orFalse: true, "oneRow", "twoRows");

    protected override Preference Preference { get; } = new("ntp.quick_links_options");

    protected override Value Missing => OneRow;

    protected override IReadOnlyList<(int Stored, Value Value)> Numbers { get; } = [(0, BoolValue.False), (1, OneRow), (2, TwoRows)];

    public override bool Syncs => true;

    protected override bool HasSettingsSwitch => false;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override PolicyReading? ReadPolicy(SettingContext context) =>
        Browser.ReadBoolPolicy(context, "NewTabPageQuickLinksEnabled", onlyForcesOff: true);
}
