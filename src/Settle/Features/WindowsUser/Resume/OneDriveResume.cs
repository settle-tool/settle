using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>
/// Whether Resume may offer files from OneDrive. Windows keeps an entry for each app on Settings' Resume page and adds OneDrive's
/// itself. The switch applies while Resume is on, and Settings greys it out, showing its own value, while Resume is off.
/// </summary>
internal sealed class OneDriveResume : RegistryBoolSetting
{
    const string Configuration = @"Software\Microsoft\Windows\CurrentVersion\CrossDeviceResume\Configuration";
    const string Entry = $@"{Configuration}\DynamicAppListing\onedrive";

    /// <summary>Where an earlier switch kept its value. Windows copies it over the current one at sign-in, and Settings leaves it alone.</summary>
    static readonly RegistryValueName Earlier = new(RegistryRoot.CurrentUser, Configuration, "IsOneDriveResumeAllowed");

    public override FileType FileType => FileType.WindowsUser;
    public override string Key => "resume.apps.oneDrive";

    protected override RegistryValueName Location { get; } = new(RegistryRoot.CurrentUser, Entry, "IsEnabled");

    protected override bool WhenMissing => true;

    /// <summary>Settings skips an entry without a name. A value settle wrote alone would not make one.</summary>
    public override bool IsPresent(SettingContext context) => context.Registry.Read(new(RegistryRoot.CurrentUser, Entry, "AppName")) is not null;

    /// <summary>Writes the earlier switch's value too, or the change would last only until the next sign-in.</summary>
    public override void Write(SettingContext context, Value? stored)
    {
        base.Write(context, stored);
        if (stored is BoolValue value)
            context.Registry.Write(Earlier, new DwordData(value.On ? 1u : 0u));
        else
            context.Registry.Delete(Earlier);
    }
}
