using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>Whether apps get an ID for the account that advertisers can follow across apps.</summary>
internal sealed class AdvertisingId : CopiedSetting
{
    const string Info = @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo";

    static readonly RegistryValueName Id = new(RegistryRoot.CurrentUser, Info, "Id");
    static readonly RegistryPolicy Policy = RegistryPolicy.When(
        new(RegistryRoot.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AdvertisingInfo", "DisabledByGroupPolicy"), 1, BoolValue.False, otherwise: 0);

    public override FileType FileType => FileType.WindowsUser;
    public override string Key => "advertisingId";

    protected override RegistryValueName Location { get; } = new(RegistryRoot.CurrentUser, Info, "Enabled");
    protected override RegistryValueName Copy { get; } = new(
        RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\CPSS\Store\AdvertisingInfo", "Value");

    public override PolicyReading? ReadPolicy(SettingContext context) => RegistryPolicy.Read(context, [Policy]);

    /// <summary>Turning it off also deletes the ID, as Settings does, so that turning it on again makes another.</summary>
    protected override void Write(SettingContext context, bool on)
    {
        base.Write(context, on);
        if (!on)
            context.Registry.Delete(Id);
    }
}
