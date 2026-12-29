using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>Whether the sign-in screen shows the lock screen's background too. Only Windows may write the value, which anyone may read.</summary>
internal sealed class BackgroundOnSignInScreen : SettingsToggle
{
    static readonly RegistryPolicy NoBackground = RegistryPolicy.When(
        new(RegistryRoot.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "DisableLogonBackgroundImage"), 1, BoolValue.False, otherwise: 0);

    static readonly RegistryPolicy NoChanging = LockScreen.Machine("NoChangingLockScreen", BoolValue.False);

    public override FileType FileType => FileType.WindowsUser;
    public override string Key => "lockScreen.backgroundOnSignInScreen";

    public override bool IsPresent(SettingContext context) => true;

    protected override RegistryValueName Location(SettingContext context) => new(
        RegistryRoot.LocalMachine,
        $@"SOFTWARE\Microsoft\Windows\CurrentVersion\SystemProtectedUserData\{context.Env.GetUserSid()}\AnyoneRead\LockScreen",
        "HideLogonBackgroundImage");

    protected override RegistryData On { get; } = new DwordData(0);
    protected override RegistryData Off { get; } = new DwordData(1);
    protected override BoolValue WhenMissing => BoolValue.True;

    /// <summary>One policy turns the background off. The other hides the switch, so the user's current choice stays.</summary>
    public override PolicyReading? ReadPolicy(SettingContext context) =>
        RegistryPolicy.Read(context, [NoBackground])
        ?? (RegistryPolicy.Read(context, [NoChanging]) is { } frozen ? new PolicyReading(Read(context).Effective, [], frozen.Because) : null);
}
