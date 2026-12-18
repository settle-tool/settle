using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Chromium;

internal sealed class BackgroundApps(ChromiumBrowser browser) : BrowserBoolSetting(browser)
{
    public override string Key => "browser.backgroundApps";

    protected override Preference Preference { get; } = new("background_mode.enabled");

    protected override bool WhenMissing => true;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override PolicyReading? ReadPolicy(SettingContext context) => Browser.ReadBoolPolicy(context, "BackgroundModeEnabled");
}
