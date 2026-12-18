using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Edge;

/// <summary>Whether Edge suggests groups for your tabs, which sends their titles and addresses to Microsoft.</summary>
internal sealed class TabOrganization() : ProfileBoolSetting(ChromiumBrowser.Edge)
{
    public override string Key => "profile.tabOrganization";

    protected override Preference Preference { get; } = new("edge_tab_services_enabled");

    protected override bool WhenMissing => true;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override PolicyReading? ReadPolicy(SettingContext context) => Browser.ReadBoolPolicy(context, "TabServicesEnabled");
}
