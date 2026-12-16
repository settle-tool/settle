using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsMachine;

/// <summary>
/// Whether the Windows Security icon starts at sign-in. Its startup entry is in HKLM, and so is the value that turns the
/// entry off: 4 bytes of flags, then the time it was turned off.
/// </summary>
internal sealed class WindowsSecurityNotificationIcon : Setting
{
    const string EntryName = "SecurityHealth";
    const int Length = 12;

    /// <summary>The only flag with an effect. Windows keeps the others when it changes this one, so settle does too.</summary>
    const byte TurnedOff = 1;

    static readonly RegistryValueName Entry = new(
        RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", EntryName);

    static readonly RegistryValueName Location = new(
        RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", EntryName);

    /// <summary>Policies that keep the icon away when they are 1: one hides it, the other ignores every HKLM startup entry.</summary>
    static readonly RegistryValueName[] Policies =
    [
        new(RegistryRoot.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender Security Center\Systray", "HideSystray"),
        new(RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer", "DisableLocalMachineRun"),
    ];

    public override FileType FileType => FileType.WindowsMachine;
    public override string Key => "startupApps.windowsSecurityNotificationIcon";
    public override SettingType Type => SettingType.Boolean;

    public override bool IsPresent(SettingContext context) => context.Registry.Read(Entry) is not null;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override Reading Read(SettingContext context)
    {
        if (ReadData(context) is not { } data)
            return new Reading(null, BoolValue.True);
        var value = (data[0] & TurnedOff) == 0 ? BoolValue.True : BoolValue.False;
        return new Reading(value, value);
    }

    public override PolicyReading? ReadPolicy(SettingContext context)
    {
        var active = new List<RegistryValueName>();
        foreach (var policy in Policies)
        {
            switch (context.Registry.Read(policy))
            {
                case null or DwordData { Value: 0 }:
                    break;
                case DwordData { Value: 1 }:
                    active.Add(policy);
                    break;
                case var other:
                    throw new SettingReadException($"{policy} holds {other}; expected 0 or 1.");
            }
        }
        return active.Count == 0
            ? null
            : new PolicyReading(BoolValue.False, [], string.Join("; ", active.Select(p => $"{p} is 1")));
    }

    public override void Write(SettingContext context, Value? stored)
    {
        if (stored is null)
        {
            context.Registry.Delete(Location);
            return;
        }
        if (stored is not BoolValue { On: var on })
            throw new ArgumentException($"{QualifiedKey} takes true or false, not {stored}.", nameof(stored));
        var flags = ReadData(context)?[..4] ?? new byte[4];
        flags[0] = (byte)(on ? flags[0] & ~TurnedOff : flags[0] | TurnedOff);
        var turnedOffAt = on ? 0 : DateTime.UtcNow.ToFileTimeUtc();
        context.Registry.Write(Location, new BinaryData([.. flags, .. BitConverter.GetBytes(turnedOffAt)]));
    }

    static byte[]? ReadData(SettingContext context) => context.Registry.Read(Location) switch
    {
        null => null,
        BinaryData { Value: { Length: Length } data } => data,
        var other => throw new SettingReadException($"{Location} holds {other}; expected {Length} bytes of REG_BINARY."),
    };
}
