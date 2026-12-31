using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>Whether Windows Security asks the account to set up OneDrive. Windows keeps each account's dismissal with the PC's.</summary>
internal sealed class WindowsSecurityAds : MachineWarning
{
    /// <summary>The provider of the backup, which is OneDrive.</summary>
    const string Provider = "{00000000-0000-0000-0000-000000000000}";

    public override FileType FileType => FileType.WindowsUser;
    public override string Key => "ads.windowsSecurity";

    protected override RegistryValueName Location(SettingContext context) => new(
        RegistryRoot.LocalMachine, $@"{State}\Dynamic", $"{context.Env.GetUserSid()}!DataProtection_CloudBackupProviderSetupRequired!{Provider}");
}
