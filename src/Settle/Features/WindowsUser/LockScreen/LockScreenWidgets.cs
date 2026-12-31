using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>Whether the lock screen shows widgets. A package draws them, and without it Settings greys the switch out, off.</summary>
internal sealed class LockScreenWidgets : RegistrySetting
{
    public const string Platform = "Microsoft.WidgetsPlatformRuntime_8wekyb3d8bbwe";
    const string Registration = @"SOFTWARE\Microsoft\SystemSettings\SettingId\SystemSettings_Personalize_LockScreenWidgetsEnabled";

    public static readonly RegistryData On = new DwordData(1);
    public static readonly RegistryData Off = new DwordData(0);

    public static readonly RegistryValueName Enabled = new(
        RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Lock Screen", "LockScreenWidgetsEnabled");

    /// <summary>Despite its name, the first policy turns widgets off with 0, as its definition says.</summary>
    public static readonly IReadOnlyList<RegistryPolicy> AgainstWidgets = [OffAtZero("DisableWidgetsOnLockScreen"), OffAtZero("AllowNewsAndInterests")];

    /// <summary>Whether this build's Settings has the switch for widgets on the lock screen.</summary>
    public static bool HasSwitch(SettingContext context) => context.Registry.KeyExists(RegistryRoot.LocalMachine, Registration);

    public override FileType FileType => FileType.WindowsUser;
    public override string Key => "lockScreen.widgets.enabled";
    public override SettingType Type => SettingType.Boolean;

    public override bool IsPresent(SettingContext context) => context.Env.PackageInstalled(Platform);

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    protected override IReadOnlyList<RegistryValueName> Locations => [Enabled];

    protected override IReadOnlyList<Form> Forms { get; } = [new(BoolValue.True, On), new(BoolValue.False, Off)];
    protected override Value WhenMissing => BoolValue.True;

    protected override IReadOnlyList<RegistryPolicy> Policies => AgainstWidgets;

    static RegistryPolicy OffAtZero(string name) =>
        RegistryPolicy.When(new(RegistryRoot.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", name), 0, BoolValue.False, otherwise: 1);

    /// <summary>The package also serves the taskbar, so an earlier build may have it and show widgets with no switch to stop it.</summary>
    public override string? Unsatisfiable(SettingContext context, Value desired) =>
        HasSwitch(context) ? null : "this version of Windows has no switch for widgets on the lock screen.";
}
