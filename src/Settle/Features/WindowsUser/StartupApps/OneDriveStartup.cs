using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>Whether OneDrive starts at sign-in. OneDrive's own switch adds and removes its startup entry.</summary>
internal sealed class OneDriveStartup : StartupEntry
{
    const string Entry = "OneDrive";

    public override FileType FileType => FileType.WindowsUser;
    public override string Key => "startupApps.oneDrive";

    protected override RegistryRoot Root => RegistryRoot.CurrentUser;

    protected override string? EntryName(SettingContext context) =>
        context.Registry.ValueNames(Root, RunKey).FirstOrDefault(n => n.Equals(Entry, StringComparison.OrdinalIgnoreCase));

    protected override IReadOnlyList<RegistryValueName> Policies => IgnoreAccountEntries;
}
