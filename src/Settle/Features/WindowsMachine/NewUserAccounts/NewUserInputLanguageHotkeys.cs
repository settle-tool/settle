using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsMachine;

/// <summary>
/// The input language hotkeys that new accounts start with, which Control Panel's Copy settings copies there too. They are in
/// the Default profile's hive. Accounts that exist already keep their own.
/// </summary>
internal sealed class NewUserInputLanguageHotkeys : InputLanguageHotkeyBatch
{
    public static IReadOnlyList<Setting> All { get; } = new NewUserInputLanguageHotkeys().Settings;

    public override FileType FileType => FileType.WindowsMachine;
    public override string Group => "newUserAccounts.inputLanguageHotkeys";

    /// <summary>The key names no hive to look for, because loading it fails if it is missing.</summary>
    protected override IReadOnlyList<ToggleKey> Keys { get; } =
        [new(RegistryRoot.Users, $@"{DefaultProfileHive.Mount}\{Toggle}", null, "new accounts")];

    protected override IDisposable LoadHive(SettingContext context) => DefaultProfileHive.Load(context);
}
