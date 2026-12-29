using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>
/// Whether apps may communicate with devices that are not paired. Windows' permission service records its choice in the value but
/// ignores what other programs write there, so settle turns the switch in Settings.
/// </summary>
internal sealed class UnpairedDevices : SettingsToggle
{
    static readonly RegistryPolicy Policy = new(
        new(RegistryRoot.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsSyncWithDevices"),
        new Dictionary<uint, Value?> { [0] = null, [1] = BoolValue.True, [2] = BoolValue.False });

    public override FileType FileType => FileType.WindowsUser;
    public override string Key => "appPermissions.unpairedDevices";

    public override bool IsPresent(SettingContext context) => true;

    protected override RegistryValueName Location(SettingContext context) => new(
        RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\bluetoothSync", "Value");

    protected override RegistryData On { get; } = new StringData("Allow");
    protected override RegistryData Off { get; } = new StringData("Deny");
    protected override BoolValue WhenMissing => BoolValue.True;

    public override PolicyReading? ReadPolicy(SettingContext context) => RegistryPolicy.Read(context, [Policy]);
}
