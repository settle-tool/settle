using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsMachine;

/// <summary>Whether Defender sends Microsoft samples of suspicious files without asking.</summary>
internal sealed class AutomaticSampleSubmission() : DefenderPreference("SubmitSamplesConsent", "SubmitSamplesConsent")
{
    public override string Key => "windowsSecurity.automaticSampleSubmission";

    /// <summary>1 sends safe samples automatically, and 0 always asks.</summary>
    protected override IReadOnlyList<Form> Forms { get; } = Bool(on: 1, off: 0);

    protected override Value WhenMissing => BoolValue.False;

    protected override RegistryPolicy Group { get; } = Submission(GroupPolicy);

    protected override RegistryPolicy Device { get; } = Submission(DevicePolicy);

    /// <summary>2 never sends samples, and 3 sends all of them, which only a policy or PowerShell can choose.</summary>
    static RegistryPolicy Submission(string key) => Policy(key, "SubmitSamplesConsent", (0, false), (1, true), (2, false), (3, true));
}
