using Settle.Windows;

namespace Settle.Settings;

/// <summary>A boolean stored as a registry DWORD of 0 or 1.</summary>
internal abstract class RegistryBoolSetting : Setting
{
    public sealed override SettingType Type => SettingType.Boolean;

    protected abstract RegistryValueName Location { get; }

    /// <summary>Whether a stored 1 means false, as in DisableAutoplay.</summary>
    protected virtual bool Inverted => false;

    /// <summary>The value that applies when the registry value does not exist.</summary>
    protected abstract bool WhenMissing { get; }

    public override Reading Read(SettingContext context)
    {
        switch (context.Registry.Read(Location))
        {
            case null:
                return new Reading(null, Of(WhenMissing));
            case DwordData { Value: 0 or 1 } dword:
                var value = Of((dword.Value == 1) != Inverted);
                return new Reading(value, value);
            case var other:
                throw new SettingReadException($"{Location} holds {other}; expected 0 or 1.");
        }
    }

    public override void Write(SettingContext context, Value? stored)
    {
        if (stored is BoolValue value)
            context.Registry.Write(Location, new DwordData(value.On != Inverted ? 1u : 0u));
        else if (stored is null)
            context.Registry.Delete(Location);
        else
            throw new ArgumentException($"{QualifiedKey} takes true or false, not {stored}.", nameof(stored));
    }

    static BoolValue Of(bool on) => on ? BoolValue.True : BoolValue.False;
}
