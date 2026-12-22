using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Edge;

/// <summary>
/// Whether Edge fills in saved passwords and passkeys. Its switch also sets whether Edge signs in to sites by itself, which has no
/// switch of its own, and Edge does not correct one that differs, so settle writes both.
/// </summary>
internal sealed class AutofillPasswords() : ProfileBoolSetting(ChromiumBrowser.Edge)
{
    public override string Key => "profile.passwords.autofill";

    protected override Preference Preference { get; } = new("credentials_enable_autofill_passwords");

    protected override IReadOnlyList<Preference> Mirrors { get; } = [new("credentials_enable_autosignin")];

    protected override bool WhenMissing => true;

    public override bool Syncs => true;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    /// <summary>The policy's 3 turns autofill off; 0 to 2 only say what to ask for before it.</summary>
    public override PolicyReading? ReadPolicy(SettingContext context) =>
        Browser.ReadNumberPolicy(context, "PrimaryPasswordSetting", [(0, null), (1, null), (2, null), (3, BoolValue.False)]);
}
