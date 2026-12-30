using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>Whether Microsoft bases tips, ads, and recommendations on the PC's diagnostic data. Windows used to call these tailored experiences.</summary>
internal sealed class PersonalizedOffers : RegistrySetting
{
    public override FileType FileType => FileType.WindowsUser;
    public override string Key => "personalizedOffers";
    public override SettingType Type => SettingType.Boolean;

    public override bool IsPresent(SettingContext context) => true;

    protected override IReadOnlyList<RegistryValueName> Locations { get; } =
        [new(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled")];

    /// <summary>A new account stores 2, which Settings shows as off.</summary>
    protected override IReadOnlyList<Form> Forms { get; } = [.. Bool(on: 1, off: 0), new(BoolValue.False, new DwordData(2))];

    protected override Value WhenMissing => BoolValue.False;

    protected override IReadOnlyList<RegistryPolicy> Policies { get; } =
    [
        RegistryPolicy.When(
            new(RegistryRoot.CurrentUser, @"Software\Policies\Microsoft\Windows\CloudContent", "DisableTailoredExperiencesWithDiagnosticData"),
            1,
            BoolValue.False,
            otherwise: 0),
    ];
}
