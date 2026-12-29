using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>Whether the Xbox button on a controller opens Game Bar.</summary>
internal sealed class OpenGameBarWithController : RegistryBoolSetting
{
    const string Package = "Microsoft.XboxGamingOverlay_8wekyb3d8bbwe";

    public override FileType FileType => FileType.WindowsUser;
    public override string Key => "gameBar.openWithController";

    protected override RegistryValueName Location { get; } = new(RegistryRoot.CurrentUser, @"Software\Microsoft\GameBar", "UseNexusForGameBarEnabled");

    protected override bool WhenMissing => true;

    public override bool IsPresent(SettingContext context) => context.Env.PackageInstalled(Package);

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];
}
