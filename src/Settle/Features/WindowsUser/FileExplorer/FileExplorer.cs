using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>Where File Explorer opens, and what its Home page shows. Explorer reads these again for each window.</summary>
internal static class FileExplorer
{
    const string ExplorerKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer";

    public static IReadOnlyList<Setting> Settings { get; } =
    [
        new OpenTo(),
        new RegistryToggle(FileType.WindowsUser, "fileExplorer.recentFiles", new(RegistryRoot.CurrentUser, ExplorerKey, "ShowRecent"), whenMissing: true),
        new RegistryToggle(FileType.WindowsUser, "fileExplorer.frequentFolders", new(RegistryRoot.CurrentUser, ExplorerKey, "ShowFrequent"), whenMissing: true),
        new RegistryToggle(
            FileType.WindowsUser, "fileExplorer.accountFiles", new(RegistryRoot.CurrentUser, ExplorerKey, "ShowCloudFilesInQuickAccess"), whenMissing: true,
            RegistryPolicy.When(
                new(RegistryRoot.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Explorer", "DisableGraphRecentItems"), 1, BoolValue.False, otherwise: 0)),
    ];

    sealed class OpenTo : RegistrySetting
    {
        static readonly TextValue Home = new("home");
        static readonly TextValue ThisPc = new("thisPc");

        public override FileType FileType => FileType.WindowsUser;
        public override string Key => "fileExplorer.openTo";
        public override SettingType Type { get; } = SettingType.Choice("a place to open", orFalse: false, "home", "thisPc");

        public override bool IsPresent(SettingContext context) => true;

        protected override IReadOnlyList<RegistryValueName> Locations { get; } =
            [new(RegistryRoot.CurrentUser, $@"{ExplorerKey}\Advanced", "LaunchTo")];

        protected override IReadOnlyList<Form> Forms { get; } = [new(ThisPc, new DwordData(1)), new(Home, new DwordData(2))];

        protected override Value WhenMissing => Home;
    }
}
