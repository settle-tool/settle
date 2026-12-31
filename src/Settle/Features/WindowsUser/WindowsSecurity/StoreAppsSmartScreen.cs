using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>Whether SmartScreen checks the web content that Microsoft Store apps use.</summary>
internal static class StoreAppsSmartScreen
{
    /// <summary>Windows ignores the value of the same name in HKLM.</summary>
    public static Setting Setting { get; } = new RegistryToggle(
        FileType.WindowsUser,
        "windowsSecurity.smartScreen.storeApps",
        new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\AppHost", "EnableWebContentEvaluation"),
        whenMissing: true);
}
