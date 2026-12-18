using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Edge;

/// <summary>Whether Edge warns you when you go to a site whose address looks like a typo of a popular one.</summary>
internal sealed class TypoProtection() : BrowserBoolSetting(ChromiumBrowser.Edge)
{
    public override string Key => "browser.typoProtection";

    protected override Preference Preference { get; } = new("typosquatting.enabled");

    protected override bool WhenMissing => true;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override PolicyReading? ReadPolicy(SettingContext context) => Browser.ReadBoolPolicy(context, "TyposquattingCheckerEnabled");
}
