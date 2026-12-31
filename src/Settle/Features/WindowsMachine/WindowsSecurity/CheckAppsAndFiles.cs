using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsMachine;

/// <summary>
/// Whether SmartScreen checks downloaded programs and files before they open. Windows takes any text but Off as on, but text that
/// the switch does not store is unreadable here, because Block also changes what the user may do, and restore could not put it back.
/// </summary>
internal sealed class CheckAppsAndFiles : RegistrySetting
{
    const string DevicePolicy = @"SOFTWARE\Microsoft\PolicyManager\current\device\SmartScreen";

    /// <summary>Whether device management set its policy. Windows ignores the policy without this value.</summary>
    static readonly RegistryValueName DeviceSet = new(RegistryRoot.LocalMachine, DevicePolicy, "EnableSmartScreenInShell_ProviderSet");

    /// <summary>Windows ignores a 2.</summary>
    static readonly RegistryPolicy Group = Policy(@"SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen", new() { [2] = null });

    static readonly RegistryPolicy Device = Policy(DevicePolicy, "EnableSmartScreenInShell", []);

    public override FileType FileType => FileType.WindowsMachine;
    public override string Key => "windowsSecurity.smartScreen.appsAndFiles";
    public override SettingType Type => SettingType.Boolean;

    protected override IReadOnlyList<RegistryValueName> Locations { get; } =
        [new(RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled")];

    protected override IReadOnlyList<Form> Forms { get; } =
        [new(BoolValue.True, new StringData("Warn")), new(BoolValue.False, new StringData("Off"))];

    protected override Value WhenMissing => BoolValue.True;

    public override bool IsPresent(SettingContext context) => true;

    public override PolicyReading? ReadPolicy(SettingContext context) => context.Registry.Read(DeviceSet) switch
    {
        null => RegistryPolicy.Read(context, [Group]),
        DwordData { Value: 1 } => RegistryPolicy.Read(context, [Group, Device]),
        var other => throw new SettingReadException($"{DeviceSet} holds {other}; expected 1."),
    };

    /// <summary>A policy that forces the switch off with 0 and on with 1.</summary>
    static RegistryPolicy Policy(string key, string name, Dictionary<uint, Value?> others) =>
        new(new(RegistryRoot.LocalMachine, key, name), new Dictionary<uint, Value?>(others) { [0] = BoolValue.False, [1] = BoolValue.True });
}
