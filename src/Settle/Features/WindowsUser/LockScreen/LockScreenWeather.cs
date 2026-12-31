using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>
/// Whether the lock screen has the Weather widget. Windows' widget service remembers its widgets and undoes what other programs
/// change in their storage, so settle removes this one in Settings. Adding it takes a dialog of widgets, which is left to the user.
/// </summary>
internal sealed class LockScreenWeather : Setting
{
    const string App = "Microsoft.StartExperiencesApp_8wekyb3d8bbwe";

    /// <summary>One key for each widget on the lock screen, named with a GUID of the widget's own. The last part is the lock screen's.</summary>
    const string Widgets = @"Software\Microsoft\Windows\CurrentVersion\DSH\Widgets\Properties\3A44A231-7D1F-4DF3-A8C0-465BEBA4664A";

    /// <summary>One file for each Weather widget, named with the same GUID, also for those that are not on the lock screen.</summary>
    const string Sessions = $@"Packages\{LockScreenWidgets.Platform}\LocalState\WidgetSessions\{App}!MicrosoftStart!!MicrosoftStartWeatherWidgets";

    /// <summary>The widget's row in Settings. The steps end at a command in its menu, which has no ID.</summary>
    const string Row = "LockScreenWidgetSetting_Weather_EntityItem";

    public override FileType FileType => FileType.WindowsUser;
    public override string Key => "lockScreen.widgets.weather";
    public override SettingType Type => SettingType.Boolean;

    public override bool IsPresent(SettingContext context) =>
        LockScreenWidgets.HasSwitch(context) && context.Env.PackageInstalled(LockScreenWidgets.Platform) && context.Env.PackageInstalled(App);

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    /// <summary>Windows leaves the key of a widget that is gone, so only a key with its file is a widget.</summary>
    public override Reading Read(SettingContext context)
    {
        var folder = Path.Combine(context.Env.LocalAppDataFolder, Sessions);
        var shown = context.Registry.SubKeyNames(RegistryRoot.CurrentUser, Widgets).Any(id => context.Env.FileExists(Path.Combine(folder, $"{id}.dat")));
        var value = shown ? BoolValue.True : BoolValue.False;
        return new Reading(value, value);
    }

    public override PolicyReading? ReadPolicy(SettingContext context) => RegistryPolicy.Read(context, LockScreenWidgets.AgainstWidgets);

    public override WritePath WritePathTo(SettingContext context, Value? stored) => stored == BoolValue.False ? WritePath.Uia : WritePath.Manual;

    /// <summary>Settings lists the widgets only while the lock screen shows them, so where they are off, they come on for a moment.</summary>
    public override void Write(SettingContext context, Value? stored)
    {
        if (stored != BoolValue.False)
            throw new NotSupportedException($"settle cannot add the widget of {QualifiedKey}.");
        var steps = ManualSteps.For(this, BoolValue.False);
        var switchedOff = context.Registry.Read(LockScreenWidgets.Enabled) == LockScreenWidgets.Off;
        if (switchedOff)
            context.Registry.Write(LockScreenWidgets.Enabled, LockScreenWidgets.On);
        try
        {
            context.SettingsApp.Choose(steps.Uri!, Row, steps.Steps[^1], () => Read(context).Stored == stored);
        }
        finally
        {
            if (switchedOff)
                context.Registry.Write(LockScreenWidgets.Enabled, LockScreenWidgets.Off);
        }
    }
}
