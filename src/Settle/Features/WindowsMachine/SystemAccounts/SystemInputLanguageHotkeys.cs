using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsMachine;

/// <summary>
/// The input language hotkeys of the welcome screen and system accounts, which Control Panel's Copy settings treats as one.
/// Stock, their hives have no Toggle key, which holds the same as an empty one.
/// </summary>
internal sealed class SystemInputLanguageHotkeys : InputLanguageHotkeyBatch
{
    public static IReadOnlyList<Setting> All { get; } = new SystemInputLanguageHotkeys().Settings;

    public override FileType FileType => FileType.WindowsMachine;
    public override string Group => "systemAccounts.inputLanguageHotkeys";

    /// <summary>The welcome screen runs as LocalSystem.</summary>
    protected override IReadOnlyList<ToggleKey> Keys { get; } =
    [
        new(RegistryRoot.Users, $@".DEFAULT\{Toggle}", ".DEFAULT", "the welcome screen"),
        new(RegistryRoot.Users, $@"S-1-5-19\{Toggle}", "S-1-5-19", "LocalService"),
        new(RegistryRoot.Users, $@"S-1-5-20\{Toggle}", "S-1-5-20", "NetworkService"),
    ];
}
