using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Edge;

/// <summary>
/// Whether Edge shows its Copilot button in the toolbar. The button and the switch go by the first preference, and Edge sets the
/// second to match it, as the switch sets both, so settle writes both.
/// </summary>
internal sealed class CopilotButton() : ProfileBoolSetting(ChromiumBrowser.Edge)
{
    public override string Key => "profile.copilot.showButton";

    protected override Preference Preference { get; } = new("browser.show_discover_toolbar_button");

    protected override IReadOnlyList<Preference> Mirrors { get; } = [new("browser.show_toolbar_edge_generic_sidebar_button")];

    protected override bool WhenMissing => true;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    /// <summary>Microsoft documents the policy for profiles signed in with a work or school account only; settle counts it in any.</summary>
    public override PolicyReading? ReadPolicy(SettingContext context) => Browser.ReadBoolPolicy(context, "Microsoft365CopilotChatIconEnabled");
}
