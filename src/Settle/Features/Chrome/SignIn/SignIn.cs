using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Chrome;

/// <summary>
/// Whether Chrome lets you sign in to it with a Google account. Chrome reads the choice at its next start, from the preference
/// and from a cache of it that it goes by for one more start when the two differ, so settle writes both.
/// </summary>
internal sealed class SignIn() : ProfileBoolSetting(ChromiumBrowser.Chrome)
{
    public override string Key => "profile.signIn";

    protected override Preference Preference { get; } = new("signin.allowed_on_next_startup");

    protected override IReadOnlyList<Preference> Mirrors { get; } = [new("signin.allowed_on_next_startup_cache")];

    protected override bool WhenMissing => true;

    /// <summary>Without Chrome, nobody can sign in to it.</summary>
    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    /// <summary>
    /// Turning sign-in off while someone is signed in signs them out at the next start, which settle leaves to the user, who sees
    /// what it costs on Chrome's page.
    /// </summary>
    public override WritePath WritePathTo(SettingContext context, Value? stored) =>
        stored == BoolValue.False && ChromiumBrowser.IsSignedIn(ChromiumBrowser.ReadObject(Browser.PreferencesPath(context), context))
            ? WritePath.Manual
            : base.WritePathTo(context, stored);

    /// <summary>The newer policy wins wherever it is set: its 0 turns sign-in off, and its 1 and 2 allow and force it.</summary>
    public override PolicyReading? ReadPolicy(SettingContext context) =>
        Browser.ReadNumberPolicy(context, "BrowserSignin", [(0, BoolValue.False), (1, BoolValue.True), (2, BoolValue.True)])
        ?? Browser.ReadBoolPolicy(context, "SigninAllowed");
}
