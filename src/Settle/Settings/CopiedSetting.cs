using Settle.Windows;

namespace Settle.Settings;

/// <summary>
/// A boolean stored in a registry DWORD that Windows keeps a copy of. Windows uses the copy where the value is missing, and updates
/// it when something next asks for the setting. Without either, the setting is off.
/// </summary>
internal abstract class CopiedSetting : Setting
{
    public sealed override SettingType Type => SettingType.Boolean;

    protected abstract RegistryValueName Location { get; }

    protected abstract RegistryValueName Copy { get; }

    /// <summary>What each number means, in the value and in the copy.</summary>
    protected virtual IReadOnlyDictionary<uint, bool> Meanings { get; } = new Dictionary<uint, bool> { [0] = false, [1] = true };

    public override bool IsPresent(SettingContext context) => true;

    /// <summary>Reads the copy as the stored value where Windows would use it, so that restore brings back what it said.</summary>
    public sealed override Reading Read(SettingContext context)
    {
        var value = Of(context, Location) ?? Of(context, Copy);
        return new Reading(value, value ?? BoolValue.False);
    }

    /// <summary>The copy may hold settle's value by now, so removing the value would not bring back an original "absent".</summary>
    public sealed override Value? Restorable(SettingContext context, Value? original) => original ?? BoolValue.False;

    public override void Write(SettingContext context, Value? stored)
    {
        if (stored is not BoolValue { On: var on })
            throw new ArgumentException($"{QualifiedKey} takes true or false, not {stored?.ToJson() ?? "absent"}.", nameof(stored));
        Write(context, on);
    }

    protected virtual void Write(SettingContext context, bool on) => context.Registry.Write(Location, new DwordData(on ? 1u : 0u));

    BoolValue? Of(SettingContext context, RegistryValueName name) => context.Registry.Read(name) switch
    {
        null => null,
        DwordData { Value: var data } when Meanings.TryGetValue(data, out var on) => on ? BoolValue.True : BoolValue.False,
        var other => throw new SettingReadException($"{name} holds {other}; expected {string.Join(" or ", Meanings.Keys)}."),
    };
}
