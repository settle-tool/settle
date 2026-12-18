using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Chromium;

internal sealed class AllowSitesToCheckPayments(ChromiumBrowser browser) : ProfileBoolSetting(browser)
{
    public override string Key => "profile.payments.allowSitesToCheck";

    protected override Preference Preference { get; } = new("payments.can_make_payment_enabled");

    protected override bool WhenMissing => true;

    public override bool Syncs => true;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override PolicyReading? ReadPolicy(SettingContext context) => Browser.ReadBoolPolicy(context, "PaymentMethodQueryEnabled");
}
