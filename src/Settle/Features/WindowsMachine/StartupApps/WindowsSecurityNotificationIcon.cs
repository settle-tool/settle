using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsMachine;

/// <summary>Whether the Windows Security icon starts at sign-in. Its startup entry is in HKLM, so it covers every account.</summary>
internal sealed class WindowsSecurityNotificationIcon : StartupEntry
{
    const string Name = "SecurityHealth";

    public override FileType FileType => FileType.WindowsMachine;
    public override string Key => "startupApps.windowsSecurityNotificationIcon";

    protected override RegistryRoot Root => RegistryRoot.LocalMachine;

    protected override string? EntryName(SettingContext context) =>
        context.Registry.Read(new(Root, RunKey, Name)) is null ? null : Name;

    /// <summary>One hides the icon, the other ignores every HKLM startup entry.</summary>
    protected override IReadOnlyList<RegistryValueName> Policies { get; } =
    [
        new(RegistryRoot.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender Security Center\Systray", "HideSystray"),
        new(RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer", "DisableLocalMachineRun"),
    ];
}
