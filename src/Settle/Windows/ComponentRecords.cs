namespace Settle.Windows;

/// <summary>
/// What Windows' servicing records about its components in the registry. Reading it takes milliseconds, where DISM takes seconds
/// to open a session. The records are not documented and do not cover everything, so anything unclear is left to DISM.
/// </summary>
internal static class ComponentRecords
{
    const string Servicing = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing";

    // Settled states of a package. In any other, it is on its way to one of these.
    const uint Staged = 64;
    const uint Superseded = 80;
    const uint Installed = 112;

    /// <summary>Whether this PC has a component, or null if the records do not say, so that DISM must.</summary>
    /// <param name="name">A feature's name, or the start of a capability's, as in <see cref="Settle.Settings.ComponentSetting"/>.</param>
    /// <param name="parent">The feature that must be on for this one to be.</param>
    public static bool? IsOn(IRegistry registry, ComponentKind kind, string name, string? parent)
    {
        if (registry.SubKeyNames(RegistryRoot.LocalMachine, $@"{Servicing}\PackagesPending").Count > 0)
            return null; // DISM tells a change that waits for a restart from a settled one
        return kind == ComponentKind.Feature ? Feature(registry, name, parent) : Capability(registry, name);
    }

    /// <summary>A feature has a record once anything has turned it on or off. Until then its package's default applies.</summary>
    static bool? Feature(IRegistry registry, string name, string? parent) => Selection(registry, name) switch
    {
        0 => false,
        1 when parent is null || Selection(registry, parent) != 0 => true,
        _ => null,
    };

    static uint? Selection(IRegistry registry, string feature) =>
        Number(registry, $@"{Servicing}\Notifications\OptionalFeatures\{feature}", "Selection");

    /// <summary>The index lists the packages of each capability that has any, by the capability's name without its version.</summary>
    static bool? Capability(IRegistry registry, string name)
    {
        const string Index = $@"{Servicing}\CapabilityIndex";
        var listed = registry.SubKeyNames(RegistryRoot.LocalMachine, Index);
        if (listed.Count == 0)
            return null; // every PC has some, so this one keeps no such list
        var found = listed
            .Where(c => (c + "~~~~").StartsWith(name, StringComparison.OrdinalIgnoreCase))
            .Select(c => HasInstalled(registry, registry.ValueNames(RegistryRoot.LocalMachine, $@"{Index}\{c}")))
            .ToList();
        return found.Contains(null) || found.Count(on => on is true) > 1 ? null : found.Contains(true);
    }

    /// <summary>
    /// Whether one of a capability's packages is installed. Updates leave those they replace behind, superseded or staged. If only
    /// a language's package is installed, the records do not say what that means.
    /// </summary>
    static bool? HasInstalled(IRegistry registry, IReadOnlyList<string> packages)
    {
        var languageOnly = false;
        var installed = false;
        foreach (var package in packages)
        {
            switch (Number(registry, $@"{Servicing}\Packages\{package}", "CurrentState"))
            {
                case Installed when IsNeutral(package):
                    installed = true;
                    break;
                case Installed:
                    languageOnly = true;
                    break;
                case Staged or Superseded:
                    break;
                default:
                    return null;
            }
        }
        return installed ? true : languageOnly ? null : false;
    }

    /// <summary>A package's name is its name, publisher, architecture, language, and version, joined by "~". Most have no language.</summary>
    static bool IsNeutral(string package) => package.Split('~') is [_, _, _, "", _];

    static uint? Number(IRegistry registry, string key, string name) =>
        registry.Read(new(RegistryRoot.LocalMachine, key, name)) is DwordData { Value: var value } ? value : null;
}
