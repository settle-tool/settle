using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>
/// Whether Windows offers XBOX mode, a full screen for playing with a controller. Windows stores which app is its home, and
/// Settings offers only the Xbox app or none. Any other app's ID is unreadable, because a boolean could not restore it.
/// </summary>
internal sealed class XboxMode : RegistrySetting
{
    const string Package = "Microsoft.GamingApp_8wekyb3d8bbwe";
    const string Registration = @"SOFTWARE\Microsoft\SystemSettings\SettingId\SystemSettings_Gaming_GamingPosture_EnableFullScreenExperienceToggle_Old";

    public override FileType FileType => FileType.WindowsUser;
    public override string Key => "xboxMode";
    public override SettingType Type => SettingType.Boolean;

    /// <summary>Without the app, Settings greys the switch out, off.</summary>
    public override bool IsPresent(SettingContext context) =>
        context.Env.PackageInstalled(Package) && context.Registry.KeyExists(RegistryRoot.LocalMachine, Registration);

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    protected override IReadOnlyList<RegistryValueName> Locations { get; } =
        [new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GamingConfiguration", "GamingHomeApp")];

    protected override IReadOnlyList<Form> Forms { get; } =
        [new(BoolValue.True, new StringData($"{Package}!Microsoft.Xbox.App")), new(BoolValue.False, new StringData(""))];

    protected override Value WhenMissing => BoolValue.True;
}
