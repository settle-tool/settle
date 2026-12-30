using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>What the taskbar shows, besides Widgets. Explorer notices a change to any of them at once.</summary>
internal static class Taskbar
{
    const string ExplorerPolicy = @"Software\Policies\Microsoft\Windows\Explorer";

    public static IReadOnlyList<Setting> Settings { get; } =
    [
        new TaskbarSearch(),
        new RegistryToggle(
            FileType.WindowsUser,
            "taskbar.taskView",
            new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowTaskViewButton"),
            whenMissing: true,
            RegistryPolicy.When(new(RegistryRoot.LocalMachine, ExplorerPolicy, "HideTaskViewButton"), 1, BoolValue.False, otherwise: 0),
            RegistryPolicy.When(new(RegistryRoot.CurrentUser, ExplorerPolicy, "HideTaskViewButton"), 1, BoolValue.False, otherwise: 0)),
        new RegistryToggle(
            FileType.WindowsUser,
            "taskbar.resume",
            // The value's name is Windows' own, however general.
            new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "IsEnabled"),
            whenMissing: true)
        {
            Registration = @"SOFTWARE\Microsoft\SystemSettings\SettingId\SystemSettings_DesktopTaskbar_XdrNotification",
        },
    ];

    sealed class TaskbarSearch : RegistrySetting
    {
        const string SearchPolicy = @"SOFTWARE\Policies\Microsoft\Windows\Windows Search";

        static readonly TextValue IconOnly = new("iconOnly");
        static readonly TextValue IconAndLabel = new("iconAndLabel");
        static readonly TextValue Box = new("box");

        public override FileType FileType => FileType.WindowsUser;
        public override string Key => "taskbar.search";
        public override SettingType Type { get; } = SettingType.Choice("a way to show Search", orFalse: true, "iconOnly", "iconAndLabel", "box");

        public override bool IsPresent(SettingContext context) => true;

        protected override IReadOnlyList<RegistryValueName> Locations { get; } =
            [new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "SearchboxTaskbarMode")];

        protected override IReadOnlyList<Form> Forms { get; } =
        [
            new(BoolValue.False, new DwordData(0)),
            new(IconOnly, new DwordData(1)),
            new(Box, new DwordData(2)),
            new(IconAndLabel, new DwordData(3)),
        ];

        protected override Value WhenMissing => Box;

        /// <summary>The policy numbers the choices in another order than the setting does.</summary>
        protected override IReadOnlyList<RegistryPolicy> Policies { get; } =
        [
            new(
                new(RegistryRoot.LocalMachine, SearchPolicy, "SearchOnTaskbarMode"),
                new Dictionary<uint, Value?> { [0] = BoolValue.False, [1] = IconOnly, [2] = IconAndLabel, [3] = Box }),
            RegistryPolicy.When(new(RegistryRoot.LocalMachine, SearchPolicy, "DisableSearch"), 1, BoolValue.False, otherwise: 0),
        ];
    }
}
