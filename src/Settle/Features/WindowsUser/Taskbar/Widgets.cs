using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>
/// Whether the taskbar shows Widgets. A driver lets only Windows' own programs write the value, so settle flips the toggle
/// in Settings. The driver does allow deleting it, so an original "absent" restores directly.
/// </summary>
internal sealed class Widgets : RegistryBoolSetting
{
    /// <summary>The Windows Web Experience Pack. Settings shows the toggle only where it is installed.</summary>
    const string Package = "MicrosoftWindows.Client.WebExperience_cw5n1h2txyewy";

    static readonly RegistryValueName Policy = new(
        RegistryRoot.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests");

    public override FileType FileType => FileType.WindowsUser;
    public override string Key => "taskbar.widgets";

    protected override RegistryValueName Location { get; } = new(
        RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarDa");

    protected override bool WhenMissing => true;

    public override bool IsPresent(SettingContext context) => context.Env.PackageInstalled(Package);

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override PolicyReading? ReadPolicy(SettingContext context) => context.Registry.Read(Policy) switch
    {
        null or DwordData { Value: 1 } => null,
        DwordData { Value: 0 } => new PolicyReading(BoolValue.False, [], $"{Policy} is 0"),
        var other => throw new SettingReadException($"{Policy} holds {other}; expected 0 or 1."),
    };

    public override WritePath WritePathTo(SettingContext context, Value? stored) => stored is null ? WritePath.Direct : WritePath.Uia;

    public override void Write(SettingContext context, Value? stored)
    {
        if (stored is not BoolValue { On: var on })
        {
            base.Write(context, stored);
            return;
        }
        var toggle = ManualSteps.For(this, stored);
        context.SettingsApp.Flip(toggle.Uri!, toggle.AutomationId!, on, () => Read(context).Stored == stored);
    }
}
