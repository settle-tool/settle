using Settle.Chromium;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.Edge;

/// <summary>Whether Microsoft Defender SmartScreen checks the sites you visit and the files you download in Edge.</summary>
internal sealed class SmartScreen() : BrowserBoolSetting(ChromiumBrowser.Edge)
{
    public override string Key => "browser.smartScreen";

    protected override Preference Preference { get; } = new("smartscreen.enabled");

    /// <summary>The key's default value, a DWORD.</summary>
    protected override RegistryValueName? RegistryCopy { get; } = new(RegistryRoot.CurrentUser, @"Software\Microsoft\Edge\SmartScreenEnabled", "");

    protected override bool WhenMissing => true;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override PolicyReading? ReadPolicy(SettingContext context) => Browser.ReadBoolPolicy(context, "SmartScreenEnabled");
}
