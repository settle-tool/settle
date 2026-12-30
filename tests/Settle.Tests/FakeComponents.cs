using Settle.Windows;

namespace Settle.Tests;

/// <summary>In-memory Windows components. Changes take effect at once, or wait for a restart when <see cref="NeedRestart"/> is set.</summary>
internal sealed class FakeComponents : IComponents
{
    public Dictionary<string, ComponentState> Features { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, ComponentState> Capabilities { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Each feature's parent, which must be on before the feature can be.</summary>
    public Dictionary<string, string> Parents { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every add and remove, in order.</summary>
    public List<string> Changes { get; } = [];

    /// <summary>Makes changes wait for a restart, as DISM's pending states do.</summary>
    public bool NeedRestart { get; set; }

    /// <summary>Makes adding anything that needs a download fail, as it does without a network.</summary>
    public bool Offline { get; set; }

    /// <summary>Makes reading fail, as DISM does without elevation.</summary>
    public bool FailReads { get; set; }

    /// <summary>What was read, without repeats: each feature by its name, and "every capability".</summary>
    public HashSet<string> Reads { get; } = [];

    /// <summary>Whether something was read or changed and nothing has closed the session since.</summary>
    public bool IsOpen { get; private set; }

    public ComponentState? Feature(string name) => Read(name, Features).TryGetValue(name, out var state) ? state : null;

    IReadOnlyDictionary<string, ComponentState> IComponents.Capabilities() => Read("every capability", Capabilities);

    Dictionary<string, ComponentState> Read(string what, Dictionary<string, ComponentState> components)
    {
        IsOpen = true;
        Reads.Add(what);
        return FailReads ? throw new IOException("DISM failed (0x80070005): Access is denied.") : components;
    }

    public void Close() => IsOpen = false;

    public bool Add(ComponentKind kind, string name)
    {
        IsOpen = true;
        var components = Of(kind);
        var state = components[name];
        if (Offline && (kind == ComponentKind.Capability || state == ComponentState.Removed) && state != ComponentState.UninstallPending)
            throw new IOException($"DISM could not add {name} (0x800F0954): the source files could not be downloaded");
        if (Parents.TryGetValue(name, out var parent) && Features[parent] != ComponentState.Installed)
            throw new IOException($"DISM could not add {name} (0x800F0828): a parent feature is off.");
        Changes.Add($"add {name}");
        return Set(components, name, state == ComponentState.UninstallPending ? ComponentState.Installed : ComponentState.InstallPending);
    }

    public bool Remove(ComponentKind kind, string name)
    {
        IsOpen = true;
        var components = Of(kind);
        Changes.Add($"remove {name}");
        var off = kind == ComponentKind.Feature ? ComponentState.Staged : ComponentState.NotPresent;
        return Set(components, name, components[name] == ComponentState.InstallPending ? off : ComponentState.UninstallPending);
    }

    /// <summary>Moves to a pending state if changes wait for a restart, or else straight to where it ends.</summary>
    bool Set(Dictionary<string, ComponentState> components, string name, ComponentState pending)
    {
        var final = pending switch
        {
            ComponentState.InstallPending => ComponentState.Installed,
            ComponentState.UninstallPending => components == Features ? ComponentState.Staged : ComponentState.NotPresent,
            var settled => settled,
        };
        var restart = NeedRestart && pending != final;
        components[name] = restart ? pending : final;
        return restart;
    }

    /// <summary>Finishes every pending change, as a restart does.</summary>
    public void Restart()
    {
        foreach (var components in (Dictionary<string, ComponentState>[])[Features, Capabilities])
        {
            foreach (var (name, state) in components.ToList())
            {
                components[name] = state switch
                {
                    ComponentState.InstallPending => ComponentState.Installed,
                    ComponentState.UninstallPending => components == Features ? ComponentState.Staged : ComponentState.NotPresent,
                    _ => state,
                };
            }
        }
    }

    Dictionary<string, ComponentState> Of(ComponentKind kind) => kind == ComponentKind.Feature ? Features : Capabilities;
}
