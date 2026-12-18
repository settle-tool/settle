using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Chrome;

internal sealed class ImproveSearchSuggestions() : ProfileBoolSetting(ChromiumBrowser.Chrome)
{
    public override string Key => "profile.addressBar.improveSearchSuggestions";

    protected override Preference Preference { get; } = new("search.suggest_enabled");

    protected override bool WhenMissing => true;

    public override bool Syncs => true;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override PolicyReading? ReadPolicy(SettingContext context) => Browser.ReadBoolPolicy(context, "SearchSuggestEnabled");
}
