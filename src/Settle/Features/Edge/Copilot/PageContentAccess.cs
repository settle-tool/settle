using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Edge;

/// <summary>Whether Copilot in Edge may read the pages you visit. Edge stores nothing until you choose, which means it may not.</summary>
internal sealed class PageContentAccess() : ProfileNumberSetting(ChromiumBrowser.Edge)
{
    public override string Key => "profile.copilot.pageContentAccess";

    public override SettingType Type => SettingType.Boolean;

    protected override Preference Preference { get; } = new("browser.underside_chat_consent");

    protected override Value Missing => BoolValue.False;

    protected override IReadOnlyList<(int Stored, Value Value)> Numbers { get; } = [(1, BoolValue.True), (2, BoolValue.False), (0, BoolValue.False)];

    public override bool Syncs => true;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    protected override ProfilePreferenceSetting GreyedOutBy => Catalog.All.OfType<CopilotButton>().Single();

    /// <summary>Microsoft documents both policies for profiles signed in with a work or school account only; settle counts them in any.</summary>
    public override PolicyReading? ReadPolicy(SettingContext context) =>
        Browser.ReadBoolPolicy(context, "EdgeEntraCopilotPageContext") ?? Browser.ReadBoolPolicy(context, "CopilotPageContext") ?? ReadButtonPolicy(context);

    /// <summary>A policy that hides the button freezes this setting while only its switch can change it.</summary>
    PolicyReading? ReadButtonPolicy(SettingContext context) =>
        SyncUndoesEdits(context) && GreyedOutBy.ReadPolicy(context) is { } policy && policy.Forces == BoolValue.False
            ? new PolicyReading(
                Read(context).Effective, [], $"{policy.Because}, which hides Edge's Copilot button, and Edge greys out this switch without it")
            : null;

    /// <summary>Restore does not read policies, but it cannot turn a greyed out switch either.</summary>
    public override string? Unsatisfiable(SettingContext context, Value desired) =>
        ReadButtonPolicy(context) is { } policy && policy.Forces != desired
            ? $"a policy keeps {desired} from taking effect ({policy.Because})."
            : null;
}
