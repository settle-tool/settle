using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Edge;

/// <summary>Whether Edge suggests similar sites when it cannot find one.</summary>
internal sealed class SuggestSimilarSites() : ProfileBoolSetting(ChromiumBrowser.Edge)
{
    public override string Key => "profile.navigationErrors.suggestSimilarSites";

    protected override Preference Preference { get; } = new("alternate_error_pages.enabled");

    protected override bool WhenMissing => true;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override PolicyReading? ReadPolicy(SettingContext context) => Browser.ReadBoolPolicy(context, "AlternateErrorPagesEnabled");
}
