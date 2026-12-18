using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Chromium;

internal sealed class OfferToSavePasswords(ChromiumBrowser browser) : ProfileBoolSetting(browser)
{
    public override string Key => "profile.passwords.offerToSave";

    protected override Preference Preference { get; } = new("credentials_enable_service");

    protected override bool WhenMissing => true;

    public override bool Syncs => true;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override PolicyReading? ReadPolicy(SettingContext context) => Browser.ReadBoolPolicy(context, "PasswordManagerEnabled");
}
