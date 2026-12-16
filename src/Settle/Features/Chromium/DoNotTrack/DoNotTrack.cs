using Settle.Chromium;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.Chromium;

internal sealed class DoNotTrack(ChromiumBrowser browser) : ProfileBoolSetting(browser)
{
    public override string Key => "profile.doNotTrack";

    protected override string Preference => "enable_do_not_track";

    protected override bool WhenMissing => false;

    public override bool Syncs => true;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    /// <summary>
    /// Only Edge has a policy. It forces its value, also in a profile signed in with a Microsoft account, and the
    /// machine's wins over the user's.
    /// </summary>
    public override PolicyReading? ReadPolicy(SettingContext context)
    {
        if (Browser != ChromiumBrowser.Edge)
            return null;
        foreach (var root in (RegistryRoot[])[RegistryRoot.LocalMachine, RegistryRoot.CurrentUser])
        {
            var name = new RegistryValueName(root, Browser.PolicyKey, "ConfigureDoNotTrack");
            switch (context.Registry.Read(name))
            {
                case null:
                    continue;
                case DwordData { Value: 0 or 1 } dword:
                    return new PolicyReading(dword.Value == 1 ? BoolValue.True : BoolValue.False, [], $"{name} is {dword}");
                case var other:
                    throw new SettingReadException($"{name} holds {other}; expected 0 or 1.");
            }
        }
        return null;
    }
}
