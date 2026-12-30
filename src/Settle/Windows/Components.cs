namespace Settle.Windows;

/// <summary>The two kinds of Windows component, which DISM adds and removes through different calls.</summary>
internal enum ComponentKind
{
    /// <summary>An optional feature, which Windows features (optionalfeatures.exe) turns on and off. Its files stay when it is off.</summary>
    Feature,

    /// <summary>A capability, also called a feature on demand, which Settings adds and removes. Adding one may download it.</summary>
    Capability,
}

/// <summary>A component's state, as DISM reports it (DismPackageFeatureState).</summary>
internal enum ComponentState
{
    NotPresent = 0,
    UninstallPending = 1,
    Staged = 2,
    Removed = 3,
    Installed = 4,
    InstallPending = 5,
    Superseded = 6,
    PartiallyInstalled = 7,
}

/// <summary>Windows components through DISM, so tests can supply in-memory ones. Every call needs elevation.</summary>
internal interface IComponents
{
    /// <summary>A feature's state, or null if this PC does not know the feature. Reading one is much faster than listing them all.</summary>
    /// <exception cref="IOException">DISM failed.</exception>
    ComponentState? Feature(string name);

    /// <summary>Every capability that this PC knows, by its full name, with its state.</summary>
    /// <exception cref="IOException">DISM failed.</exception>
    IReadOnlyDictionary<string, ComponentState> Capabilities();

    /// <summary>Adds a capability, downloading it if needed, or turns a feature on, without its parents.</summary>
    /// <returns>Whether Windows must restart to finish.</returns>
    /// <exception cref="IOException">DISM failed, for example because a download failed.</exception>
    bool Add(ComponentKind kind, string name);

    /// <summary>Removes a capability, or turns a feature off and keeps its files, so that turning it on needs no download.</summary>
    /// <returns>Whether Windows must restart to finish.</returns>
    /// <exception cref="IOException">DISM failed.</exception>
    bool Remove(ComponentKind kind, string name);

    /// <summary>Ends the session with DISM that the first call opened. A later call opens another.</summary>
    void Close();
}
