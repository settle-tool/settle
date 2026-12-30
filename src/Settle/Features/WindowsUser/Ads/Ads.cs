using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>Promotions outside Start, most of which Windows' content delivery manager fetches by the number of their kind.</summary>
internal static class Ads
{
    const string ContentDelivery = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
    const string Policy = @"Software\Policies\Microsoft\Windows\CloudContent";

    /// <summary>Turns off every kind of Windows spotlight content for the account.</summary>
    static readonly RegistryPolicy NoSpotlight = Off(RegistryRoot.CurrentUser, "DisableWindowsSpotlightFeatures");

    public static IReadOnlyList<Setting> Settings { get; } =
    [
        new SettingsApp(),
        new RegistryToggle(
            FileType.WindowsUser, "ads.tips", Content(338389), whenMissing: true, NoSpotlight, Off(RegistryRoot.LocalMachine, "DisableSoftLanding")),
        new RegistryToggle(
            FileType.WindowsUser,
            "ads.finishSetup",
            new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\UserProfileEngagement", "ScoobeSystemSettingEnabled"),
            whenMissing: true),
        new RegistryToggle(
            FileType.WindowsUser,
            "ads.share",
            new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\CDP", "EnablePromotionalAppsForShare"),
            whenMissing: true,
            RegistryPolicy.When(
                new(RegistryRoot.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\ShareSheet", "DisableShareAppPromotions"),
                1,
                BoolValue.False,
                otherwise: 0))
        {
            Registration = @"SOFTWARE\Microsoft\SystemSettings\SettingId\SystemSettings_SharedExperiences_SharePromotionalApps",
        },
        new RegistryToggle(
            FileType.WindowsUser,
            "ads.settingsNotifications",
            new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\SystemSettings\AccountNotifications", "EnableAccountNotifications"),
            whenMissing: true)
        {
            Registration = @"SOFTWARE\Microsoft\SystemSettings\SettingId\SystemSettings_Privacy_EnableAccountNotificationsInSettings",
        },
        new RegistryToggle(
            FileType.WindowsUser,
            "ads.mobileDevices",
            new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Mobility", "OptedIn"),
            whenMissing: false)
        {
            Registration = @"SOFTWARE\Microsoft\SystemSettings\SettingId\SystemSettings_Device_Phone_MobileOptInToggle",
        },
    ];

    static RegistryValueName Content(int kind) => new(RegistryRoot.CurrentUser, ContentDelivery, $"SubscribedContent-{kind}Enabled");

    static RegistryPolicy Off(RegistryRoot root, string name) => RegistryPolicy.When(new(root, Policy, name), 1, BoolValue.False, otherwise: 0);

    /// <summary>The switch writes three values, and shows Off only while all three hold 0.</summary>
    sealed class SettingsApp : RegistrySetting
    {
        static readonly RegistryData?[] States = [new DwordData(1), new DwordData(0), null];

        public override FileType FileType => FileType.WindowsUser;
        public override string Key => "ads.settingsApp";
        public override SettingType Type => SettingType.Boolean;

        public override bool IsPresent(SettingContext context) => true;

        protected override IReadOnlyList<RegistryValueName> Locations { get; } = [Content(338393), Content(353694), Content(353696)];

        /// <summary>The two forms Settings writes come first. All absent is left out, so that restore can bring it back.</summary>
        protected override IReadOnlyList<Form> Forms { get; } =
        [
            new(BoolValue.True, new DwordData(1), new DwordData(1), new DwordData(1)),
            new(BoolValue.False, new DwordData(0), new DwordData(0), new DwordData(0)),
            .. from a in States
               from b in States
               from c in States
               where (a ?? b ?? c) is not null
               select new Form(BoolValue.True, a, b, c),
        ];

        protected override Value WhenMissing => BoolValue.True;

        protected override IReadOnlyList<RegistryPolicy> Policies { get; } =
            [NoSpotlight, Off(RegistryRoot.CurrentUser, "DisableWindowsSpotlightOnSettings")];
    }
}
