using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Edge;

/// <summary>
/// Whether the address bar sends what you type to your search engine for suggestions. Edge keeps the choice in Local State, under a
/// name that speaks of telemetry; it ignores Chromium's search.suggest_enabled in the profile.
/// </summary>
internal sealed class SearchAndSiteSuggestions() : BrowserBoolSetting(ChromiumBrowser.Edge)
{
    public override string Key => "browser.addressBar.searchAndSiteSuggestions";

    protected override Preference Preference { get; } = new("user_experience_metrics.reporting_keystrokes_omnibox_telemetry_enabled");

    protected override bool WhenMissing => true;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override PolicyReading? ReadPolicy(SettingContext context) => Browser.ReadBoolPolicy(context, "SearchSuggestEnabled");
}
