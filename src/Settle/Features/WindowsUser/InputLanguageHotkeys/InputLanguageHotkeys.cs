using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>The account's hotkeys for switching input languages and keyboard layouts.</summary>
internal sealed class InputLanguageHotkeys : InputLanguageHotkeyBatch
{
    public static IReadOnlyList<Setting> All { get; } = new InputLanguageHotkeys().Settings;

    public override FileType FileType => FileType.WindowsUser;
    public override string Group => "inputLanguageHotkeys";

    protected override IReadOnlyList<ToggleKey> Keys { get; } = [new(RegistryRoot.CurrentUser, Toggle, null, "your account")];
}
