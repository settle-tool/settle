using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsMachine;

/// <summary>
/// Whether the PC has location services. Windows' permission service records the choice in a value that settle can read, but
/// ignores what other programs write there, and Settings changes it only after a dialog and an administrator's consent.
/// </summary>
internal sealed class LocationServices : Setting
{
    const string Policies = @"SOFTWARE\Policies\Microsoft\Windows\";

    static readonly RegistryValueName Consent = new(
        RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location", "Value");

    static readonly RegistryPolicy Off = RegistryPolicy.When(
        new(RegistryRoot.LocalMachine, $"{Policies}LocationAndSensors", "DisableLocation"), 1, BoolValue.False, otherwise: 0);

    /// <summary>The policy decides for apps, not for the PC, but Settings greys this switch out too. The values it "forces" are unused.</summary>
    static readonly RegistryPolicy Locks = new(
        new(RegistryRoot.LocalMachine, $"{Policies}AppPrivacy", "LetAppsAccessLocation"),
        new Dictionary<uint, Value?> { [0] = null, [1] = BoolValue.True, [2] = BoolValue.False });

    public override FileType FileType => FileType.WindowsMachine;
    public override string Key => "locationServices";
    public override SettingType Type => SettingType.Boolean;

    public override bool IsPresent(SettingContext context) => true;

    public override Reading Read(SettingContext context)
    {
        var value = context.Registry.Read(Consent) switch
        {
            StringData { Value: "Allow" } => BoolValue.True,
            StringData { Value: "Deny" } => BoolValue.False,
            var other => throw new SettingReadException($"{Consent} holds {other?.ToString() ?? "nothing"}; expected \"Allow\" or \"Deny\"."),
        };
        return new Reading(value, value);
    }

    public override PolicyReading? ReadPolicy(SettingContext context) =>
        RegistryPolicy.Read(context, [Off])
        ?? (RegistryPolicy.Read(context, [Locks]) is { } locked ? new PolicyReading(Read(context).Effective, [], locked.Because) : null);

    public override WritePath WritePathTo(SettingContext context, Value? stored) => WritePath.Manual;

    public override void Write(SettingContext context, Value? stored) => throw new NotSupportedException($"settle cannot change {QualifiedKey}.");
}
