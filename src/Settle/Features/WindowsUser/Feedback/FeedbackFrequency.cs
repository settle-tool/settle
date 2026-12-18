using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>
/// How often Windows asks for feedback: a number of requests in a period, which Windows calls nanoseconds but counts in
/// units of 100 nanoseconds. Settings deletes both values for "Automatically".
/// </summary>
internal sealed class FeedbackFrequency : RegistrySetting
{
    const string RulesKey = @"Software\Microsoft\Siuf\Rules";
    const ulong Day = 864_000_000_000;

    static readonly TextValue Automatically = new("automatically");
    static readonly TextValue Always = new("always");
    static readonly TextValue OnceADay = new("onceADay");
    static readonly TextValue OnceAWeek = new("onceAWeek");
    static readonly TextValue Never = new("never");

    public override FileType FileType => FileType.WindowsUser;
    public override string Key => "feedback.frequency";
    public override SettingType Type { get; } = SettingType.Choice("a feedback frequency", orFalse: false, "automatically", "always", "onceADay", "onceAWeek", "never");

    public override bool IsPresent(SettingContext context) => true;

    protected override IReadOnlyList<RegistryValueName> Locations { get; } =
    [
        new(RegistryRoot.CurrentUser, RulesKey, "NumberOfSIUFInPeriod"),
        new(RegistryRoot.CurrentUser, RulesKey, "PeriodInNanoSeconds"),
    ];

    protected override IReadOnlyList<Form> Forms { get; } =
    [
        new(Automatically, null, null),
        new(Always, null, new QwordData(100_000_000)),
        new(OnceADay, new DwordData(1), new QwordData(Day)),
        new(OnceAWeek, new DwordData(1), new QwordData(7 * Day)),
        new(Never, new DwordData(0), null),
    ];

    protected override Value WhenMissing => Automatically;

    /// <summary>The policy hides the setting, and Windows asks for no feedback.</summary>
    protected override IReadOnlyList<RegistryPolicy> Policies { get; } =
    [
        RegistryPolicy.When(
            new(RegistryRoot.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "DoNotShowFeedbackNotifications"), 1, Never, otherwise: 0),
    ];
}
