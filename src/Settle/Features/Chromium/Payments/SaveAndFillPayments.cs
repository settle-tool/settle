using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Chromium;

internal sealed class SaveAndFillPayments(ChromiumBrowser browser) : ProfileBoolSetting(browser)
{
    public override string Key => "profile.payments.saveAndFill";

    protected override Preference Preference { get; } = new("autofill.credit_card_enabled");

    protected override bool WhenMissing => true;

    public override bool Syncs => true;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    /// <summary>
    /// The policy only ever turns it off. In Chrome, the policy that came before it, which turns off payment methods and addresses
    /// together, counts where neither of the two that replaced it is set.
    /// </summary>
    public override PolicyReading? ReadPolicy(SettingContext context) =>
        Browser == ChromiumBrowser.Chrome && !Browser.HasPolicy(context, "AutofillCreditCardEnabled") && !Browser.HasPolicy(context, "AutofillAddressEnabled")
            ? Browser.ReadBoolPolicy(context, "AutoFillEnabled", onlyForcesOff: true)
            : Browser.ReadBoolPolicy(context, "AutofillCreditCardEnabled", onlyForcesOff: true);
}
