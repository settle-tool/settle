using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsMachine;

/// <summary>
/// Whether Windows sends optional diagnostic data besides what it requires. It stores a level, and only the highest, 3, includes
/// optional data. The key's name says Policies, but Settings writes it; the real policy is elsewhere.
/// </summary>
internal sealed class OptionalDiagnosticData : CopiedSetting
{
    const string Collection = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection";

    /// <summary>Policies, set by an administrator or by device management, that force optional data off by capping the level.</summary>
    public static IReadOnlyList<RegistryPolicy> Policies { get; } = [Cap("AllowTelemetry"), Cap("AllowTelemetry_PolicyManager")];

    static readonly RegistryValueName Maximum = new(RegistryRoot.LocalMachine, Collection, "MaxTelemetryAllowed");

    static RegistryPolicy Cap(string name) => new(
        new(RegistryRoot.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", name),
        new Dictionary<uint, Value?> { [0] = BoolValue.False, [1] = BoolValue.False, [2] = BoolValue.False, [3] = null });

    public override FileType FileType => FileType.WindowsMachine;
    public override string Key => "diagnosticData.optional";

    protected override RegistryValueName Location { get; } = new(RegistryRoot.LocalMachine, Collection, "AllowTelemetry");
    protected override RegistryValueName Copy { get; } = new(
        RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\CPSS\Store\AllowTelemetry", "Value");

    protected override IReadOnlyDictionary<uint, bool> Meanings { get; } =
        new Dictionary<uint, bool> { [0] = false, [1] = false, [2] = false, [3] = true };

    public override PolicyReading? ReadPolicy(SettingContext context) => RegistryPolicy.Read(context, Policies);

    /// <summary>Writes the maximum too, as Settings does, though it did not change the level Windows reports.</summary>
    protected override void Write(SettingContext context, bool on)
    {
        var level = new DwordData(on ? 3u : 1u);
        context.Registry.Write(Location, level);
        context.Registry.Write(Maximum, level);
    }
}
