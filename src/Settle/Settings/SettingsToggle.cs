using Settle.Windows;

namespace Settle.Settings;

/// <summary>
/// A boolean that settle reads from the registry but turns in the Settings app, because it may not write the value or because
/// Windows ignores one that another program writes.
/// </summary>
internal abstract class SettingsToggle : Setting
{
    public sealed override SettingType Type => SettingType.Boolean;

    protected abstract RegistryValueName Location(SettingContext context);

    protected abstract RegistryData On { get; }
    protected abstract RegistryData Off { get; }

    /// <summary>The value that applies when the registry value does not exist.</summary>
    protected abstract BoolValue WhenMissing { get; }

    public override Reading Read(SettingContext context)
    {
        var location = Location(context);
        var data = context.Registry.Read(location);
        if (data is null)
            return new Reading(null, WhenMissing);
        var stored = data == On ? BoolValue.True
            : data == Off ? BoolValue.False
            : throw new SettingReadException($"{location} holds {data}; expected {On} or {Off}.");
        return new Reading(stored, stored);
    }

    public sealed override WritePath WritePathTo(SettingContext context, Value? stored) => WritePath.Uia;

    /// <summary>The switch cannot remove the value, so an original "absent" becomes the value it means.</summary>
    public sealed override Value? Restorable(SettingContext context, Value? original) => original ?? WhenMissing;

    public sealed override void Write(SettingContext context, Value? stored)
    {
        if (stored is not BoolValue { On: var on })
            throw new ArgumentException($"{QualifiedKey} takes true or false, not {stored?.ToJson() ?? "absent"}.", nameof(stored));
        var toggle = ManualSteps.For(this, stored);
        context.SettingsApp.Flip(toggle.Uri!, toggle.AutomationId!, on, () => Read(context).Stored == stored);
    }
}
