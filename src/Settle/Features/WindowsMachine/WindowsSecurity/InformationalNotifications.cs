using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsMachine;

/// <summary>Whether Windows Security shows notifications that need no action.</summary>
internal static class InformationalNotifications
{
    const string Center = @"SOFTWARE\Microsoft\Windows Defender Security Center";
    const string VirusProtection = Center + @"\Virus and threat protection";

    public static Setting Setting { get; } = new NotificationSwitch(
        FileType.WindowsMachine,
        "windowsSecurity.informationalNotifications",
        [
            new(RegistryRoot.LocalMachine, Center + @"\Notifications", "DisableEnhancedNotifications"),
            new(RegistryRoot.LocalMachine, VirusProtection, "SummaryNotificationDisabled"),
            new(RegistryRoot.LocalMachine, VirusProtection, "NoActionNotificationDisabled"),
            new(RegistryRoot.LocalMachine, VirusProtection, "FilesBlockedNotificationDisabled"),
        ],
        NotificationSwitch.None,
        NotificationSwitch.OnlyCritical);
}
