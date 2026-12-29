using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>Whether Windows Security shows notifications about protecting the account.</summary>
internal static class AccountProtectionNotifications
{
    const string AccountProtection = @"Software\Microsoft\Windows Defender Security Center\Account protection";

    public static Setting Setting { get; } = new NotificationSwitch(
        FileType.WindowsUser,
        "windowsSecurity.accountProtectionNotifications",
        [
            new(RegistryRoot.CurrentUser, AccountProtection, "DisableNotifications"),
            new(RegistryRoot.CurrentUser, AccountProtection, "DisableWindowsHelloNotifications"),
            new(RegistryRoot.CurrentUser, AccountProtection, "DisableDynamiclockNotifications"),
        ],
        NotificationSwitch.None);
}
