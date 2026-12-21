using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsMachine;

/// <summary>
/// A Microsoft Defender Antivirus setting that any account can read in the registry but only Defender can write, so settle
/// asks Defender to. Values that Windows Security has no choice for are unreadable, because restore could not put them back.
/// </summary>
/// <param name="preference">What Defender calls the setting.</param>
/// <param name="name">The registry value under Spynet that holds it.</param>
internal abstract class DefenderPreference(string preference, string name) : RegistrySetting
{
    protected const string GroupPolicy = @"SOFTWARE\Policies\Microsoft\Windows Defender\Spynet";
    protected const string DevicePolicy = @"SOFTWARE\Policies\Microsoft\Windows Defender\Policy Manager";

    public override FileType FileType => FileType.WindowsMachine;
    public override SettingType Type => SettingType.Boolean;

    protected override IReadOnlyList<RegistryValueName> Locations { get; } =
        [Machine(@"SOFTWARE\Microsoft\Windows Defender\Spynet", name)];

    /// <summary>The policy that Group Policy sets, which wins over the one that device management sets.</summary>
    protected abstract RegistryPolicy Group { get; }

    protected abstract RegistryPolicy Device { get; }

    /// <summary>A PC has Defender if it has its service, running or not. Windows Server can remove it.</summary>
    public override bool IsPresent(SettingContext context) =>
        context.Registry.KeyExists(RegistryRoot.LocalMachine, @"SYSTEM\CurrentControlSet\Services\WinDefend");

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override PolicyReading? ReadPolicy(SettingContext context) =>
        RegistryPolicy.Read(context, [context.Registry.Read(Group.Name) is null ? Device : Group]);

    /// <summary>Defender can report success for a change it does not make, so only the stored value shows whether it did.</summary>
    public override void Write(SettingContext context, Value? stored)
    {
        byte? value = stored is null ? null
            : Forms.FirstOrDefault(f => f.Value == stored)?.Data[0] is DwordData data ? (byte)data.Value
            : throw new ArgumentException($"{QualifiedKey} takes true or false, not {stored}.", nameof(stored));
        var error = "";
        try
        {
            context.Defender.Set(preference, value);
            if (context.Registry.Read(Locations[0]) == (value is { } v ? new DwordData(v) : null))
                return;
        }
        catch (IOException e)
        {
            error = $" ({e.Message})";
        }
        var why = $"Microsoft Defender Antivirus did not make the change{error}, as when it is not running or Tamper Protection blocks it";
        throw stored is null ? new IOException(why) : new ByHandException(why); // no steps lead to an absent value
    }

    protected static RegistryValueName Machine(string key, string name) => new(RegistryRoot.LocalMachine, key, name);

    /// <summary>A policy, and the value each data it can hold forces.</summary>
    protected static RegistryPolicy Policy(string key, string name, params (uint Data, bool Forces)[] forces) =>
        new(Machine(key, name), forces.ToDictionary(f => f.Data, Value? ((uint Data, bool Forces) f) => f.Forces ? BoolValue.True : BoolValue.False));
}
