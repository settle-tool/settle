using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>
/// Whether the user's phone and this PC may share content through Windows. The Cross Device app does it, and watches the value.
/// </summary>
internal sealed class MobileDeviceAccess : RegistrySetting
{
    const string App = "MicrosoftWindows.CrossDevice_cw5n1h2txyewy";
    const string Registration = @"SOFTWARE\Microsoft\SystemSettings\SettingId\SystemSettings_Device_Phone_CrossDeviceEnabled_NonDialogToggle";

    public override FileType FileType => FileType.WindowsUser;
    public override string Key => "mobileDevices.access";
    public override SettingType Type => SettingType.Boolean;

    public override bool IsPresent(SettingContext context) => context.Registry.KeyExists(RegistryRoot.LocalMachine, Registration);

    protected override IReadOnlyList<RegistryValueName> Locations { get; } =
        [new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Mobility", "CrossDeviceEnabled")];

    protected override IReadOnlyList<Form> Forms { get; } = Bool(on: 1, off: 0);
    protected override Value WhenMissing => BoolValue.False;

    protected override IReadOnlyList<RegistryPolicy> Policies { get; } =
        [RegistryPolicy.When(new(RegistryRoot.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableMmx"), 0, BoolValue.False, otherwise: 1)];

    public override string? Unsatisfiable(SettingContext context, Value desired) =>
        desired == BoolValue.True && !context.Env.PackageInstalled(App)
            ? "needs the Cross Device app, which is not installed; turn the switch on in Settings once, which installs it."
            : null;
}
