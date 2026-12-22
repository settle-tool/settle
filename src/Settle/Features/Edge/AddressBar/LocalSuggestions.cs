using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Edge;

/// <summary>Whether the address bar suggests pages from your history, favorites, and other data in the profile.</summary>
internal sealed class LocalSuggestions() : ProfileBoolSetting(ChromiumBrowser.Edge)
{
    public override string Key => "profile.addressBar.localSuggestions";

    protected override Preference Preference { get; } = new("localsuggest.enabled");

    protected override bool WhenMissing => true;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override PolicyReading? ReadPolicy(SettingContext context) => Browser.ReadBoolPolicy(context, "LocalProvidersEnabled");
}
