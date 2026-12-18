using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>
/// Whether Edge starts at sign-in. Edge adds and removes its startup entry with its own startup boost switch, and names it
/// with a fixed prefix and a hash, so settle finds it by the prefix.
/// </summary>
internal sealed class EdgeStartup : StartupEntry
{
    const string Prefix = "MicrosoftEdgeAutoLaunch_";

    public override FileType FileType => FileType.WindowsUser;
    public override string Key => "startupApps.microsoftEdge";

    protected override RegistryRoot Root => RegistryRoot.CurrentUser;

    protected override string? EntryName(SettingContext context)
    {
        var names = context.Registry.ValueNames(Root, RunKey).Where(n => n.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)).ToList();
        return names.Count switch
        {
            0 => null,
            1 => names[0],
            _ => throw new SettingReadException(
                $@"HKCU\{RunKey} holds several startup entries for Edge ({string.Join(", ", names)}), and settle cannot tell which one Settings shows."),
        };
    }

    /// <summary>The policy that ignores the account's startup entries, in either root.</summary>
    protected override IReadOnlyList<RegistryValueName> Policies { get; } =
    [
        new(RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer", "DisableCurrentUserRun"),
        new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer", "DisableCurrentUserRun"),
    ];
}
