using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Edge;

/// <summary>Whether the address bar offers filters, such as history or favorites, for its suggestions.</summary>
internal sealed class SearchFilters() : ProfileBoolSetting(ChromiumBrowser.Edge)
{
    public override string Key => "profile.addressBar.searchFilters";

    protected override Preference Preference { get; } = new("omnibox.scope_search_enabled");

    protected override bool WhenMissing => true;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override PolicyReading? ReadPolicy(SettingContext context) => Browser.ReadBoolPolicy(context, "SearchFiltersEnabled");
}
