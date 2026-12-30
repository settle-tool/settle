using Settle.Windows;

namespace Settle.Settings;

/// <summary>
/// Whether an app's startup entry under Run starts at sign-in. Settings turns an entry off with a value of the same name
/// under StartupApproved\Run, in the same root: 4 bytes of flags, then the time it was turned off.
/// </summary>
internal abstract class StartupEntry : Setting
{
    const int Length = 12;

    /// <summary>The only flag with an effect. Windows keeps the others when it changes this one, so settle does too.</summary>
    const byte TurnedOff = 1;

    /// <summary>Where the entry is: HKLM for every account, HKCU for the signed-in one.</summary>
    protected abstract RegistryRoot Root { get; }

    /// <summary>The entry's name under Run, or null if this PC has no such entry.</summary>
    /// <exception cref="SettingReadException">The entry cannot be told apart from others.</exception>
    protected abstract string? EntryName(SettingContext context);

    /// <summary>Policies that keep the app from starting when they are 1; 0 has no effect.</summary>
    protected abstract IReadOnlyList<RegistryValueName> Policies { get; }

    /// <summary>The policy that ignores the account's startup entries, in either root.</summary>
    protected static IReadOnlyList<RegistryValueName> IgnoreAccountEntries { get; } =
    [
        new(RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer", "DisableCurrentUserRun"),
        new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer", "DisableCurrentUserRun"),
    ];

    protected string RunKey => $@"{Windows}\Run";

    string Windows => $@"{(Root == RegistryRoot.LocalMachine ? "SOFTWARE" : "Software")}\Microsoft\Windows\CurrentVersion";

    public sealed override SettingType Type => SettingType.Boolean;

    public sealed override bool IsPresent(SettingContext context) => EntryName(context) is not null;

    public sealed override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public sealed override Reading Read(SettingContext context)
    {
        if (ReadData(context, Location(context)) is not { } data)
            return new Reading(null, BoolValue.True);
        var value = (data[0] & TurnedOff) == 0 ? BoolValue.True : BoolValue.False;
        return new Reading(value, value);
    }

    public sealed override PolicyReading? ReadPolicy(SettingContext context)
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

    public sealed override void Write(SettingContext context, Value? stored)
    {
        var location = Location(context);
        if (stored is null)
        {
            context.Registry.Delete(location);
            return;
        }
        if (stored is not BoolValue { On: var on })
            throw new ArgumentException($"{QualifiedKey} takes true or false, not {stored}.", nameof(stored));
        var flags = ReadData(context, location)?[..4] ?? new byte[4];
        flags[0] = (byte)(on ? flags[0] & ~TurnedOff : flags[0] | TurnedOff);
        var turnedOffAt = on ? 0 : DateTime.UtcNow.ToFileTimeUtc();
        context.Registry.Write(location, new BinaryData([.. flags, .. BitConverter.GetBytes(turnedOffAt)]));
    }

    RegistryValueName Location(SettingContext context) => new(
        Root,
        $@"{Windows}\Explorer\StartupApproved\Run",
        EntryName(context) ?? throw new InvalidOperationException($"{QualifiedKey} has no startup entry on this PC."));

    static byte[]? ReadData(SettingContext context, RegistryValueName location) => context.Registry.Read(location) switch
    {
        null => null,
        BinaryData { Value: { Length: Length } data } => data,
        var other => throw new SettingReadException($"{location} holds {other}; expected {Length} bytes of REG_BINARY."),
    };
}
