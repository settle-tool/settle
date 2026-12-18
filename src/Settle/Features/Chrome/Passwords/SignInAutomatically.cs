using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Chrome;

internal sealed class SignInAutomatically() : ProfileBoolSetting(ChromiumBrowser.Chrome)
{
    public override string Key => "profile.passwords.signInAutomatically";

    protected override Preference Preference { get; } = new("credentials_enable_autosignin");

    protected override bool WhenMissing => true;

    public override bool Syncs => true;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];
}
