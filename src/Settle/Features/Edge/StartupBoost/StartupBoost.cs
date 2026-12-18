using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Edge;

/// <summary>Whether Edge starts in the background when Windows starts, and stays running after its last window closes.</summary>
internal sealed class StartupBoost() : BrowserBoolSetting(ChromiumBrowser.Edge)
{
    public override string Key => "browser.startupBoost";

    protected override Preference Preference { get; } = new("startup_boost.enabled");

    protected override bool WhenMissing => true;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override PolicyReading? ReadPolicy(SettingContext context) => Browser.ReadBoolPolicy(context, "StartupBoostEnabled");
}
