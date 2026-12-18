using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Chrome;

internal sealed class BreachWarnings() : ProfileBoolSetting(ChromiumBrowser.Chrome)
{
    public override string Key => "profile.passwords.breachWarnings";

    protected override Preference Preference { get; } = new("profile.password_manager_leak_detection");

    protected override bool WhenMissing => true;

    public override bool Syncs => true;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override PolicyReading? ReadPolicy(SettingContext context) => Browser.ReadBoolPolicy(context, "PasswordLeakDetectionEnabled");
}
