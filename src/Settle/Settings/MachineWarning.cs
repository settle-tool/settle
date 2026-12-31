using Settle.Windows;

namespace Settle.Settings;

/// <summary>
/// Whether Windows Security shows a warning that Windows keeps for the whole PC. A 0 named after the warning says that it was
/// dismissed. Windows keeps that in memory and writes it when it shuts down, over anything written meanwhile, so settle can read
/// it, though it may be out of date, but not change it.
/// </summary>
internal abstract class MachineWarning : Setting
{
    protected const string State = @"SOFTWARE\Microsoft\Windows Security Health\State";

    public sealed override SettingType Type => SettingType.Boolean;

    /// <summary>A warning exists before its cause arises, so it needs no presence probe.</summary>
    public sealed override bool IsPresent(SettingContext context) => true;

    protected abstract RegistryValueName Location(SettingContext context);

    /// <summary>Whether a way to bring the warning back once it is dismissed has been seen to work.</summary>
    protected virtual bool CanComeBack => false;

    public sealed override Reading Read(SettingContext context)
    {
        var location = Location(context);
        var value = context.Registry.Read(location) switch
        {
            null => BoolValue.True,
            DwordData { Value: 0 } => BoolValue.False,
            var other => throw new SettingReadException($"{location} holds {other}; expected 0 or no value."),
        };
        return new Reading(value, value);
    }

    public sealed override string? Unsatisfiable(SettingContext context, Value desired) =>
        desired == BoolValue.True && !CanComeBack
            ? "is false, and no way to bring this warning back is known, so true cannot take effect."
            : null;

    public sealed override WritePath WritePathTo(SettingContext context, Value? stored) => WritePath.Manual;

    public sealed override void Write(SettingContext context, Value? stored) => throw new NotSupportedException($"settle cannot change {QualifiedKey}.");
}
