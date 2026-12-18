using Settle.Files;
using Settle.Windows;

namespace Settle.Settings;

/// <summary>
/// Whether this PC has a Windows component: a capability added, or a feature turned on. Turning a feature off keeps its
/// files, so only adding a capability downloads anything. settle never restarts Windows; a change that waits for a restart
/// counts as made, and each run says that a restart is needed.
/// </summary>
/// <param name="name">
/// A feature's name, or the start of a capability's, which is followed by a version (and, for some, a build number) that
/// settle does not pin. Exactly one capability may match.
/// </param>
/// <param name="parent">The feature that must be on before this one can be, which settle never turns on itself.</param>
internal sealed class ComponentSetting(string key, ComponentKind kind, string name, string? parent = null) : Setting
{
    public override FileType FileType => FileType.WindowsMachine;
    public override string Key => key;
    public override SettingType Type => SettingType.Boolean;

    public override bool IsPresent(SettingContext context) => Find(context) is not null;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override Reading Read(SettingContext context)
    {
        var (full, state) = Find(context) ?? throw new SettingReadException($"DISM no longer lists {name}.");
        var (on, pending) = state switch
        {
            ComponentState.Installed => (true, false),
            ComponentState.InstallPending => (true, true),
            ComponentState.NotPresent or ComponentState.Staged or ComponentState.Removed => (false, false),
            ComponentState.UninstallPending => (false, true),
            _ => throw new SettingReadException($"DISM reports {full} as {state}."),
        };
        var value = on ? BoolValue.True : BoolValue.False;
        return new Reading(value, value, pending);
    }

    /// <summary>A feature whose parent is off is turned on by hand, because settle would have to turn on the parent too.</summary>
    public override WritePath WritePathTo(SettingContext context, Value? stored) =>
        stored == BoolValue.True && parent is not null
            && context.Components.List(ComponentKind.Feature).GetValueOrDefault(parent) is not (ComponentState.Installed or ComponentState.InstallPending)
            ? WritePath.Manual
            : WritePath.Direct;

    public override void Write(SettingContext context, Value? stored)
    {
        if (stored is not BoolValue { On: var on })
            throw new ArgumentException($"{QualifiedKey} takes true or false, not {stored?.ToJson() ?? "absent"}.", nameof(stored));
        var (full, _) = Find(context) ?? throw new SettingReadException($"DISM no longer lists {name}.");
        bool restart;
        if (on)
        {
            try
            {
                restart = context.Components.Add(kind, full);
            }
            catch (IOException e)
            {
                throw new ByHandException(e.Message); // a download may have failed, and the user can add it elsewhere
            }
        }
        else
        {
            restart = context.Components.Remove(kind, full);
        }
        if (restart)
            context.RestartNeeded.Add(this);
    }

    (string Name, ComponentState State)? Find(SettingContext context)
    {
        var components = context.Components.List(kind);
        if (kind == ComponentKind.Feature)
            return components.TryGetValue(name, out var state) ? (name, state) : null;
        var matches = components.Where(c => c.Key.StartsWith(name, StringComparison.OrdinalIgnoreCase)).ToList();
        return matches.Count switch
        {
            0 => null,
            1 => (matches[0].Key, matches[0].Value),
            _ => throw new SettingReadException($"several capabilities match: {string.Join(", ", matches.Select(m => m.Key))}."),
        };
    }
}
