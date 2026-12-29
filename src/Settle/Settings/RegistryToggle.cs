using Settle.Files;
using Settle.Windows;

namespace Settle.Settings;

/// <summary>A boolean that Windows stores as a DWORD of 1 or 0, and that every Windows 11 PC has unless it names a registration.</summary>
/// <param name="whenMissing">The value that applies when the DWORD is absent.</param>
internal sealed class RegistryToggle(
    FileType fileType, string key, RegistryValueName location, bool whenMissing, params IReadOnlyList<RegistryPolicy> policies)
    : RegistrySetting
{
    public override FileType FileType => fileType;
    public override string Key => key;
    public override SettingType Type => SettingType.Boolean;

    /// <summary>The HKLM key where the builds that have the switch register it for the Settings app, or null if all have it.</summary>
    public string? Registration { get; init; }

    protected override IReadOnlyList<RegistryValueName> Locations { get; } = [location];
    protected override IReadOnlyList<Form> Forms { get; } = Bool(on: 1, off: 0);
    protected override Value WhenMissing => whenMissing ? BoolValue.True : BoolValue.False;
    protected override IReadOnlyList<RegistryPolicy> Policies => policies;

    public override bool IsPresent(SettingContext context) =>
        Registration is null || context.Registry.KeyExists(RegistryRoot.LocalMachine, Registration);
}
