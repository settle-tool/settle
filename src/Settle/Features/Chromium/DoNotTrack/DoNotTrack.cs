using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Chromium;

internal sealed class DoNotTrack(ChromiumBrowser browser) : ProfileBoolSetting(browser)
{
    public override string Key => "profile.doNotTrack";

    protected override Preference Preference { get; } = new("enable_do_not_track");

    protected override bool WhenMissing => false;

    public override bool Syncs => true;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    /// <summary>
    /// Only Edge has a policy. It forces its value, also in a profile signed in with a Microsoft account, and the
    /// machine's wins over the user's.
    /// </summary>
    public override PolicyReading? ReadPolicy(SettingContext context) =>
        Browser == ChromiumBrowser.Edge ? Browser.ReadBoolPolicy(context, "ConfigureDoNotTrack") : null;
}
