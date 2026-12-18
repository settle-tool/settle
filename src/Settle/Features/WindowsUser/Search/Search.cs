using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>What Windows Search includes in its results.</summary>
internal static class Search
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\SearchSettings";

    static readonly RegistryValueName AllowCloudSearch = new(
        RegistryRoot.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "AllowCloudSearch");

    public static IReadOnlyList<Setting> Settings { get; } =
    [
        new RegistryToggle(
            FileType.WindowsUser,
            "search.microsoftAccountContent",
            new(RegistryRoot.CurrentUser, Key, "IsMSACloudSearchEnabled"),
            whenMissing: true,
            RegistryPolicy.When(AllowCloudSearch, 0, BoolValue.False, otherwise: 1)),
        new RegistryToggle(
            FileType.WindowsUser,
            "search.workOrSchoolContent",
            new(RegistryRoot.CurrentUser, Key, "IsAADCloudSearchEnabled"),
            whenMissing: true,
            new RegistryPolicy(AllowCloudSearch, new Dictionary<uint, Value?> { [0] = BoolValue.False, [1] = BoolValue.True })),
        new RegistryToggle(
            FileType.WindowsUser, "search.deviceHistory", new(RegistryRoot.CurrentUser, Key, "IsDeviceSearchHistoryEnabled"), whenMissing: true),
    ];
}
