using Settle.Chromium;
using Settle.Settings;

namespace Settle.Features.Chrome;

/// <summary>Whether and how much Chrome loads pages before you open them.</summary>
internal sealed class PreloadPages() : ProfileNumberSetting(ChromiumBrowser.Chrome)
{
    static readonly TextValue Standard = new("standard");
    static readonly TextValue Extended = new("extended");

    public override string Key => "profile.preloadPages";

    public override SettingType Type { get; } = SettingType.Choice("a preloading choice", orFalse: true, "standard", "extended");

    protected override Preference Preference { get; } = new("net.network_prediction_options");

    protected override Value Missing => Standard;

    /// <summary>1 once meant preloading on Wi-Fi only; Chrome now treats it as standard, and its page replaces it with 0.</summary>
    protected override IReadOnlyList<(int Stored, Value Value)> Numbers { get; } =
        [(0, Standard), (1, Standard), (2, BoolValue.False), (3, Extended)];

    public override bool Syncs => true;

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    /// <summary>The policy's 0 (always) and 1 (Wi-Fi only) both mean standard now.</summary>
    public override PolicyReading? ReadPolicy(SettingContext context) =>
        Browser.ReadNumberPolicy(context, "NetworkPredictionOptions", [(0, Standard), (1, Standard), (2, BoolValue.False)]);
}
