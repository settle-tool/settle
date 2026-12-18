using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>
/// Which devices apps may share with. Settings shows the first value and writes both; a new account stores only the
/// first, so the second may be absent.
/// </summary>
internal sealed class ShareAcrossDevices : RegistrySetting
{
    const string CdpKey = @"Software\Microsoft\Windows\CurrentVersion\CDP";

    static readonly TextValue MyDevicesOnly = new("myDevicesOnly");
    static readonly TextValue EveryoneNearby = new("everyoneNearby");

    public override FileType FileType => FileType.WindowsUser;
    public override string Key => "shareAcrossDevices";
    public override SettingType Type { get; } = SettingType.Choice("a choice of devices", orFalse: true, "myDevicesOnly", "everyoneNearby");

    public override bool IsPresent(SettingContext context) => true;

    protected override IReadOnlyList<RegistryValueName> Locations { get; } =
    [
        new(RegistryRoot.CurrentUser, CdpKey, "RomeSdkChannelUserAuthzPolicy"),
        new(RegistryRoot.CurrentUser, CdpKey, "CdpSessionUserAuthzPolicy"),
    ];

    protected override IReadOnlyList<Form> Forms { get; } =
    [
        new(BoolValue.False, new DwordData(0), new DwordData(0)),
        new(MyDevicesOnly, new DwordData(1), new DwordData(1)),
        new(EveryoneNearby, new DwordData(2), new DwordData(2)),
        new(BoolValue.False, new DwordData(0), null),
        new(MyDevicesOnly, new DwordData(1), null),
        new(EveryoneNearby, new DwordData(2), null),
    ];

    protected override Value WhenMissing => BoolValue.False;

    protected override IReadOnlyList<RegistryPolicy> Policies { get; } =
        [RegistryPolicy.When(new(RegistryRoot.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableCdp"), 0, BoolValue.False, otherwise: 1)];
}
