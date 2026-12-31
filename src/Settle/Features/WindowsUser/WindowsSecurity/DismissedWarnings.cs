using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>
/// Whether Windows Security shows a warning while its cause lasts. Dismiss stores a 0 named after the warning, and Windows
/// Security shows the warning again once that is gone. It keeps the machine-wide warnings elsewhere, in memory.
/// </summary>
internal static class DismissedWarnings
{
    public static IReadOnlyList<Setting> Settings { get; } =
    [
        new Warning("microsoftAccount", "AccountProtection_MicrosoftAccount_Disconnected"),
        new Warning("edgeSmartScreen", "AppAndBrowser_EdgeSmartScreenOff"),
        new Warning("storeAppsSmartScreen", "AppAndBrowser_StoreAppsSmartScreenOff"),
    ];

    /// <param name="name">Windows Security's own name for the warning.</param>
    sealed class Warning(string id, string name) : RegistrySetting
    {
        public override FileType FileType => FileType.WindowsUser;
        public override string Key => $"windowsSecurity.warnings.{id}";
        public override SettingType Type => SettingType.Boolean;

        /// <summary>A warning can be dismissed before its cause arises, so it needs no presence probe.</summary>
        public override bool IsPresent(SettingContext context) => true;

        protected override IReadOnlyList<RegistryValueName> Locations { get; } =
            [new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows Security Health\State", name)];

        protected override IReadOnlyList<Form> Forms { get; } = [new(BoolValue.True, [null]), new(BoolValue.False, new DwordData(0))];

        protected override Value WhenMissing => BoolValue.True;
    }
}
