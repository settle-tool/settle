using Settle.Files;
using Settle.Windows;

namespace Settle.Settings;

/// <summary>
/// A main notification switch of the Windows Security app. It turns a list of values that disable notifications on or off
/// together. The boxes under it turn them one by one, which a boolean could not restore, so such a mix is unreadable.
/// </summary>
internal sealed class NotificationSwitch(
    FileType fileType, string key, IReadOnlyList<RegistryValueName> disables, params IReadOnlyList<RegistryPolicy> policies)
    : RegistrySetting
{
    /// <summary>The key of the policies, which cover every account.</summary>
    const string Policy = @"SOFTWARE\Policies\Microsoft\Windows Defender Security Center\Notifications";

    /// <summary>The policy that turns off every notification.</summary>
    public static readonly RegistryPolicy None = Off("DisableNotifications");

    /// <summary>The policy that leaves only critical notifications.</summary>
    public static readonly RegistryPolicy OnlyCritical = Off("DisableEnhancedNotifications");

    static RegistryPolicy Off(string name) => RegistryPolicy.When(new(RegistryRoot.LocalMachine, Policy, name), 1, BoolValue.False, otherwise: 0);

    public override FileType FileType => fileType;
    public override string Key => key;
    public override SettingType Type => SettingType.Boolean;

    public override bool IsPresent(SettingContext context) => true;

    protected override IReadOnlyList<RegistryValueName> Locations => disables;

    /// <summary>The forms the switch writes come first. Then nothing is disabled while each value is 0 or absent.</summary>
    protected override IReadOnlyList<Form> Forms { get; } =
    [
        new(BoolValue.True, [.. disables.Select(_ => new DwordData(0))]),
        new(BoolValue.False, [.. disables.Select(_ => new DwordData(1))]),
        .. Enumerable.Range(1, (1 << disables.Count) - 1).Select(stored =>
            new Form(BoolValue.True, [.. disables.Select((_, i) => (stored >> i & 1) == 1 ? new DwordData(0) : null)])),
    ];

    protected override Value WhenMissing => BoolValue.True;

    protected override IReadOnlyList<RegistryPolicy> Policies => policies;
}
