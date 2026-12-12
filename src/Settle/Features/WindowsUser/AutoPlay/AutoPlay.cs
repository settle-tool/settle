using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

internal sealed class AutoPlay : RegistryBoolSetting
{
    public override FileType FileType => FileType.WindowsUser;
    public override string Key => "autoPlay";

    protected override RegistryValueName Location { get; } = new(
        RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\AutoplayHandlers", "DisableAutoplay");

    protected override bool Inverted => true; // stored 1 = AutoPlay off

    protected override bool WhenMissing => true;

    /// <summary>The Shell Hardware Detection service runs AutoPlay.</summary>
    public override bool IsPresent(SettingContext context) =>
        context.Registry.KeyExists(RegistryRoot.LocalMachine, @"SYSTEM\CurrentControlSet\Services\ShellHWDetection");

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];
}
