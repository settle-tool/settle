using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsMachine;

/// <summary>Whether Defender checks suspicious files with Microsoft's cloud service (MAPS, formerly SpyNet).</summary>
internal sealed class CloudDeliveredProtection() : DefenderPreference("MAPSReporting", "SpyNetReporting")
{
    /// <summary>A policy with which an administrator lets the PC's own value win over Group Policy's.</summary>
    static readonly RegistryValueName LocalOverride = Machine(GroupPolicy, "LocalSettingOverrideSpynetReporting");

    public override string Key => "windowsSecurity.cloudDeliveredProtection";

    /// <summary>2 is advanced membership, and 1 basic membership, which Windows 10 and later treat as advanced.</summary>
    protected override IReadOnlyList<Form> Forms { get; } =
    [
        new(BoolValue.True, new DwordData(2)),
        new(BoolValue.False, new DwordData(0)),
        new(BoolValue.True, new DwordData(1)),
    ];

    protected override Value WhenMissing => BoolValue.True;

    protected override RegistryPolicy Group { get; } = Policy(GroupPolicy, "SpynetReporting", (0, false), (1, true), (2, true));

    protected override RegistryPolicy Device { get; } = Policy(DevicePolicy, "AllowCloudProtection", (0, false), (1, true));

    /// <summary>The override needs a value on the PC to win; without one, Group Policy's applies.</summary>
    public override PolicyReading? ReadPolicy(SettingContext context) => context.Registry.Read(LocalOverride) switch
    {
        null or DwordData { Value: 0 } => base.ReadPolicy(context),
        DwordData { Value: 1 } => context.Registry.Read(Locations[0]) is null ? base.ReadPolicy(context) : null,
        var other => throw new SettingReadException($"{LocalOverride} holds {other}; expected 0 or 1."),
    };
}
