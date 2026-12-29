using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>What Windows Search includes in its results.</summary>
internal static class Search
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\SearchSettings";
    const string Policy = @"SOFTWARE\Policies\Microsoft\Windows\Windows Search";
    const string Registrations = @"SOFTWARE\Microsoft\SystemSettings\SettingId";

    static readonly RegistryValueName AllowCloudSearch = new(RegistryRoot.LocalMachine, Policy, "AllowCloudSearch");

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
        new RegistryToggle(
            FileType.WindowsUser,
            "search.web",
            new(RegistryRoot.CurrentUser, Key, "IsWebSuggestionsEnabled"),
            whenMissing: true,
            RegistryPolicy.When(new(RegistryRoot.LocalMachine, Policy, "ConnectedSearchUseWeb"), 0, BoolValue.False, otherwise: 1))
        {
            Registration = $@"{Registrations}\SystemSettings_Search_WebSuggestions",
        },
        new RegistryToggle(
            FileType.WindowsUser,
            "search.microsoftStore",
            new(RegistryRoot.CurrentUser, Key, "IsStoreSuggestionsEnabled"),
            whenMissing: true)
        {
            Registration = $@"{Registrations}\SystemSettings_Search_StoreSuggestions",
        },
    ];
}
