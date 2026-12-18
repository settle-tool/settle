using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>What Start shows. Its host notices a change at once.</summary>
internal static class Start
{
    const string ExplorerPolicy = @"Software\Policies\Microsoft\Windows\Explorer";

    public static IReadOnlyList<Setting> Settings { get; } =
    [
        new RegistryToggle(
            FileType.WindowsUser,
            "start.recentlyAddedApps",
            new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Start", "ShowRecentList"),
            whenMissing: true,
            RegistryPolicy.When(new(RegistryRoot.LocalMachine, ExplorerPolicy, "HideRecentlyAddedApps"), 1, BoolValue.False, otherwise: 0),
            RegistryPolicy.When(new(RegistryRoot.CurrentUser, ExplorerPolicy, "HideRecentlyAddedApps"), 1, BoolValue.False, otherwise: 0)),
        new RegistryToggle(
            FileType.WindowsUser,
            "ads.start",
            new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_IrisRecommendations"),
            whenMissing: true),
    ];
}
