using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>Whether Windows recommends an app's actions, such as removing a picture's background, for what is on the screen.</summary>
internal sealed class AppActions : Setting
{
    const string Registration = @"SOFTWARE\Microsoft\SystemSettings\SettingId\SystemSettings_ActionFramework_AppActionsList";

    readonly string family;

    AppActions(string app, string family) => (Key, this.family) = ($"appActions.{app}", family);

    public static IReadOnlyList<Setting> Settings { get; } =
    [
        new AppActions("copilot", "Microsoft.MicrosoftOfficeHub_8wekyb3d8bbwe"),
        new AppActions("paint", "Microsoft.Paint_8wekyb3d8bbwe"),
        new AppActions("photoViewer", "Microsoft.Windows.Photos_8wekyb3d8bbwe"),
    ];

    public override FileType FileType => FileType.WindowsUser;
    public override string Key { get; }
    public override SettingType Type => SettingType.Boolean;

    public override bool IsPresent(SettingContext context) =>
        context.Env.PackageInstalled(family) && context.Registry.KeyExists(RegistryRoot.LocalMachine, Registration);

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    /// <summary>Windows lists only the apps that are off, so an app that it does not list is on, not unset.</summary>
    public override Reading Read(SettingContext context)
    {
        var value = context.Env.AppActions.IsOff(family) ? BoolValue.False : BoolValue.True;
        return new Reading(value, value);
    }

    public override void Write(SettingContext context, Value? stored)
    {
        if (stored is not BoolValue { On: var on })
            throw new ArgumentException($"{QualifiedKey} takes true or false, not {stored?.ToJson() ?? "absent"}.", nameof(stored));
        context.Env.AppActions.Set(family, off: !on);
    }
}
