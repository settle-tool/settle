using Settle.Files;
using Settle.Windows;

namespace Settle.Settings;

/// <summary>
/// Whether this PC has a Windows component: a capability added, or a feature turned on. Turning a feature off keeps its
/// files, so only adding a capability downloads anything. settle never restarts Windows; a change that waits for a restart
/// counts as made, and each run says that a restart is needed. Reading asks the registry first and DISM only when that does not
/// say, because DISM takes seconds to answer its first question. Changes always go through DISM.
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

    /// <summary>A component that the registry shows as off counts as present. Whether this PC offers it at all matters only for true.</summary>
    public override bool IsPresent(SettingContext context) => Recorded(context) is not null || Find(context) is not null;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    /// <summary>The registry does not list components that this PC could add, so before adding one, DISM must know it.</summary>
    public override string? Unsatisfiable(SettingContext context, Value desired) =>
        desired == BoolValue.True && Find(context) is null ? Engine.Absent(desired) : null;

    public override Reading Read(SettingContext context)
    {
        if (Recorded(context) is { } recorded)
        {
            var settled = recorded ? BoolValue.True : BoolValue.False;
            return new Reading(settled, settled);
        }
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
        return new Reading(value, value, pending || WaitsForRestart(context.Registry));
    }

    /// <summary>A feature whose parent is off is turned on by hand, because settle would have to turn on the parent too.</summary>
    public override WritePath WritePathTo(SettingContext context, Value? stored) =>
        stored == BoolValue.True && parent is not null
            && context.Components.Feature(parent) is not (ComponentState.Installed or ComponentState.InstallPending)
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

    /// <summary>
    /// Whether the registry shows this feature among the changes that wait for a restart. DISM reports a feature as settled
    /// when its change waits only because its files are in use. The registry lists every feature of a waiting package, so one
    /// that did not change counts too when another in its package did. Packages that wait for an update do not count.
    /// </summary>
    bool WaitsForRestart(IRegistry registry)
    {
        const string Waiting = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\PackagesPending";
        const string Dism = "DISM Package Manager Provider";
        return kind == ComponentKind.Feature && registry.SubKeyNames(RegistryRoot.LocalMachine, Waiting).Any(package =>
        {
            var packageKey = $@"{Waiting}\{package}";
            return registry.Read(new(RegistryRoot.LocalMachine, packageKey, "PendingPackageClientID")) == new StringData(Dism)
                && registry.Read(new(RegistryRoot.LocalMachine, packageKey, name)) is not null;
        });
    }

    bool? Recorded(SettingContext context) => ComponentRecords.IsOn(context.Registry, kind, name, parent);

    (string Name, ComponentState State)? Find(SettingContext context)
    {
        if (kind == ComponentKind.Feature)
            return context.Components.Feature(name) is { } state ? (name, state) : null;
        var matches = context.Components.Capabilities().Where(c => c.Key.StartsWith(name, StringComparison.OrdinalIgnoreCase)).ToList();
        return matches.Count switch
        {
            0 => null,
            1 => (matches[0].Key, matches[0].Value),
            _ => throw new SettingReadException($"several capabilities match: {string.Join(", ", matches.Select(m => m.Key))}."),
        };
    }
}
