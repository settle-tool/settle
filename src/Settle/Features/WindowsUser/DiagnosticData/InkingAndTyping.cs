using Settle.Features.WindowsMachine;
using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>
/// Whether Windows sends Microsoft what the account writes and types. Windows does so only while the PC sends optional diagnostic
/// data, and Settings greys the switch out, off, while it does not, but keeps the account's choice.
/// </summary>
internal sealed class InkingAndTyping : CopiedSetting
{
    static readonly RegistryPolicy Policy = RegistryPolicy.When(
        new(RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\TextInput", "AllowLinguisticDataCollection"),
        0,
        BoolValue.False,
        otherwise: 1);

    public override FileType FileType => FileType.WindowsUser;
    public override string Key => "diagnosticData.inkingAndTyping";

    protected override RegistryValueName Location { get; } = new(RegistryRoot.CurrentUser, @"Software\Microsoft\Input\TIPC", "Enabled");
    protected override RegistryValueName Copy { get; } = new(
        RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\CPSS\Store\ImproveInkingAndTyping", "Value");

    /// <summary>Windows can store 2 while optional diagnostic data is off.</summary>
    protected override IReadOnlyDictionary<uint, bool> Meanings { get; } = new Dictionary<uint, bool> { [0] = false, [1] = true, [2] = false };

    public override PolicyReading? ReadPolicy(SettingContext context) => RegistryPolicy.Read(context, [Policy, .. OptionalDiagnosticData.Policies]);
}
