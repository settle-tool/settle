using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsMachine;

/// <summary>The optional features that Windows features (optionalfeatures.exe) turns on and off.</summary>
internal static class WindowsFeatures
{
    public static IReadOnlyList<Setting> Settings { get; } =
    [
        Feature("netFramework4AdvancedServices", "NetFx4-AdvSrvs"),
        Feature("mediaFeatures", "MediaPlayback"),
        Feature("internetPrintingClient", "Printing-Foundation-InternetPrinting-Client", parent: "Printing-Foundation-Features"),
        Feature("workFoldersClient", "WorkFolders-Client"),
    ];

    static ComponentSetting Feature(string key, string name, string? parent = null) =>
        new($"windowsFeatures.{key}", ComponentKind.Feature, name, parent);
}
