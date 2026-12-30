using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>
/// Which notifications the lock screen shows, and which senders may show any. Settings turns each on by deleting the value that
/// turns it off.
/// </summary>
internal static class Notifications
{
    const string SettingsKey = @"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings";
    const string PolicyKey = @"Software\Policies\Microsoft\Windows\CurrentVersion\PushNotifications";

    /// <summary>The policy that turns off every notification, so none appears on the lock screen either.</summary>
    static readonly RegistryPolicy NoNotifications =
        RegistryPolicy.When(new(RegistryRoot.CurrentUser, PolicyKey, "NoToastApplicationNotification"), 1, BoolValue.False, otherwise: 0);

    public static IReadOnlyList<Setting> Settings { get; } =
    [
        new OnLockScreen(),
        new RemindersAndVoipCalls(),
        new Sender("oneDrive", "Microsoft.SkyDrive.Desktop"),
        new Sender("phoneLinkSetup", "Microsoft.YourPhone_8wekyb3d8bbwe!YourPhoneSetup"),
    ];

    /// <summary>Settings shows the first value and writes both.</summary>
    sealed class OnLockScreen : RegistrySetting
    {
        public override FileType FileType => FileType.WindowsUser;
        public override string Key => "notifications.onLockScreen";
        public override SettingType Type => SettingType.Boolean;

        public override bool IsPresent(SettingContext context) => true;

        protected override IReadOnlyList<RegistryValueName> Locations { get; } =
        [
            new(RegistryRoot.CurrentUser, SettingsKey, "NOC_GLOBAL_SETTING_ALLOW_TOASTS_ABOVE_LOCK"),
            new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\PushNotifications", "LockScreenToastEnabled"),
        ];

        protected override IReadOnlyList<Form> Forms { get; } =
            [new(BoolValue.True, null, new DwordData(1)), new(BoolValue.False, new DwordData(0), new DwordData(0))];

        protected override Value WhenMissing => BoolValue.True;

        protected override IReadOnlyList<RegistryPolicy> Policies { get; } =
        [
            RegistryPolicy.When(new(RegistryRoot.LocalMachine, PolicyKey, "NoToastApplicationNotificationOnLockScreen"), 1, BoolValue.False, otherwise: 0),
            RegistryPolicy.When(new(RegistryRoot.CurrentUser, PolicyKey, "NoToastApplicationNotificationOnLockScreen"), 1, BoolValue.False, otherwise: 0),
            NoNotifications,
        ];
    }

    sealed class RemindersAndVoipCalls : RegistrySetting
    {
        public override FileType FileType => FileType.WindowsUser;
        public override string Key => "notifications.remindersAndVoipCallsOnLockScreen";
        public override SettingType Type => SettingType.Boolean;

        public override bool IsPresent(SettingContext context) => true;

        protected override IReadOnlyList<RegistryValueName> Locations { get; } =
            [new(RegistryRoot.CurrentUser, SettingsKey, "NOC_GLOBAL_SETTING_ALLOW_CRITICAL_TOASTS_ABOVE_LOCK")];

        protected override IReadOnlyList<Form> Forms { get; } = [new(BoolValue.True, [null]), new(BoolValue.False, new DwordData(0))];

        protected override Value WhenMissing => BoolValue.True;

        protected override IReadOnlyList<RegistryPolicy> Policies { get; } = [NoNotifications];
    }

    /// <summary>
    /// Whether one sender may show notifications. The switch exists before the sender does, so it needs no presence probe.
    /// Windows follows a value that turns a sender off, even one written before the sender's first notification. But then it
    /// keeps the sender off, whatever another program writes, until Settings turns it on.
    /// </summary>
    /// <param name="app">The sender's app user model ID.</param>
    sealed class Sender(string id, string app) : RegistrySetting
    {
        public override FileType FileType => FileType.WindowsUser;
        public override string Key => $"notifications.apps.{id}";
        public override SettingType Type => SettingType.Boolean;

        public override bool IsPresent(SettingContext context) => true;

        /// <summary>The switch's automation ID ends in a number that changes, and its name is localized, so settle cannot find it.</summary>
        public override WritePath WritePathTo(SettingContext context, Value? stored) =>
            stored == BoolValue.False ? WritePath.Direct : WritePath.Manual;

        protected override IReadOnlyList<RegistryValueName> Locations { get; } =
            [new(RegistryRoot.CurrentUser, $@"{SettingsKey}\{app}", "Enabled")];

        protected override IReadOnlyList<Form> Forms { get; } =
            [new(BoolValue.True, [null]), new(BoolValue.True, new DwordData(1)), new(BoolValue.False, new DwordData(0))];

        protected override Value WhenMissing => BoolValue.True;

        protected override IReadOnlyList<RegistryPolicy> Policies { get; } = [NoNotifications];
    }
}
