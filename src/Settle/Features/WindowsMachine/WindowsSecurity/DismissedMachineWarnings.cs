using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsMachine;

/// <summary>Whether Windows Security shows a warning, to every account, while its cause lasts.</summary>
internal static class DismissedMachineWarnings
{
    public static IReadOnlyList<Setting> Settings { get; } =
    [
        new Warning("cloudDeliveredProtection", "Defender_CloudProtectionDisabled"),
        new Warning("automaticSampleSubmission", "Defender_AutoSampleSubmissionDisabled"),
        new Warning("appsAndFilesSmartScreen", "AppAndBrowser_AppRepSmartScreenOff", canComeBack: true),
    ];

    /// <param name="name">Windows Security's own name for the warning.</param>
    sealed class Warning(string id, string name, bool canComeBack = false) : MachineWarning
    {
        public override FileType FileType => FileType.WindowsMachine;
        public override string Key => $"windowsSecurity.warnings.{id}";

        protected override bool CanComeBack => canComeBack;

        protected override RegistryValueName Location(SettingContext context) => new(RegistryRoot.LocalMachine, State, name);
    }
}
