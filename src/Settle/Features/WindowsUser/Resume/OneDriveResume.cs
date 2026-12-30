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
    const string Entry = @"Software\Microsoft\Windows\CurrentVersion\CrossDeviceResume\Configuration\DynamicAppListing\onedrive";

    public override FileType FileType => FileType.WindowsUser;
    public override string Key => "resume.apps.oneDrive";

    protected override RegistryValueName Location { get; } = new(RegistryRoot.CurrentUser, Entry, "IsEnabled");

    protected override bool WhenMissing => true;

    /// <summary>Settings skips an entry without a name. A value settle wrote alone would not make one.</summary>
    public override bool IsPresent(SettingContext context) => context.Registry.Read(new(RegistryRoot.CurrentUser, Entry, "AppName")) is not null;
}
