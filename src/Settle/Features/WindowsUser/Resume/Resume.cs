using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>Whether Windows offers to continue here what the user was doing on another device.</summary>
internal static class Resume
{
    public static IReadOnlyList<Setting> Settings { get; } =
    [
        new RegistryToggle(
            FileType.WindowsUser,
            "resume.enabled",
            new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\CrossDeviceResume\Configuration", "IsResumeAllowed"),
            whenMissing: true)
        {
            Registration = @"SOFTWARE\Microsoft\SystemSettings\SettingId\SystemSettings_Toggle_Resume",
        },
        new OneDriveResume(),
    ];
}
