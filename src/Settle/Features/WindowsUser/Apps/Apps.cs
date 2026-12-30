using Settle.Files;
using Settle.Settings;

namespace Settle.Features.WindowsUser;

/// <summary>
/// The apps that come with Windows and that settle can uninstall. The list is fixed on purpose: settle is not a package manager,
/// so no key names an app that is not here, and settle never installs one.
/// </summary>
internal static class WindowsApps
{
    public static IReadOnlyList<Setting> Settings { get; } =
    [
        new WindowsApp("bing", "Microsoft.BingSearch_8wekyb3d8bbwe"),
        new WindowsApp("camera", "Microsoft.WindowsCamera_8wekyb3d8bbwe"),
        new WindowsApp("clipchamp", "Clipchamp.Clipchamp_yxz26nhyzhsrt"),
        new WindowsApp("clock", "Microsoft.WindowsAlarms_8wekyb3d8bbwe"),
        new WindowsApp("copilot", "Microsoft.MicrosoftOfficeHub_8wekyb3d8bbwe"),
        new WindowsApp("edgeForGameBar", "Microsoft.Edge.GameAssist_8wekyb3d8bbwe"),
        new WindowsApp("feedbackHub", "Microsoft.WindowsFeedbackHub_8wekyb3d8bbwe"),
        new WindowsApp("gameBar", "Microsoft.XboxGamingOverlay_8wekyb3d8bbwe"),
        new WindowsApp("getHelp", "Microsoft.GetHelp_8wekyb3d8bbwe"),
        new WindowsApp("mailAndCalendar", "microsoft.windowscommunicationsapps_8wekyb3d8bbwe"),
        new WindowsApp("maps", "Microsoft.WindowsMaps_8wekyb3d8bbwe"),
        new WindowsApp("mediaPlayer", "Microsoft.ZuneMusic_8wekyb3d8bbwe"),
        new WindowsApp("news", "Microsoft.BingNews_8wekyb3d8bbwe"),
        new WindowsApp("outlook", "Microsoft.OutlookForWindows_8wekyb3d8bbwe"),
        new WindowsApp("people", "Microsoft.People_8wekyb3d8bbwe"),
        new WindowsApp("phoneLink", "Microsoft.YourPhone_8wekyb3d8bbwe"),
        new WindowsApp("photos", "Microsoft.OneDrive.Photos_8wekyb3d8bbwe"),
        new WindowsApp("powerAutomate", "Microsoft.PowerAutomateDesktop_8wekyb3d8bbwe"),
        new WindowsApp("quickAssist", "MicrosoftCorporationII.QuickAssist_8wekyb3d8bbwe"),
        new WindowsApp("solitaireAndCasualGames", "Microsoft.MicrosoftSolitaireCollection_8wekyb3d8bbwe"),
        new WindowsApp("soundRecorder", "Microsoft.WindowsSoundRecorder_8wekyb3d8bbwe"),
        new WindowsApp("stickyNotes", "Microsoft.MicrosoftStickyNotes_8wekyb3d8bbwe"),
        new WindowsApp("teams", "MSTeams_8wekyb3d8bbwe"),
        new WindowsApp("toDo", "Microsoft.Todos_8wekyb3d8bbwe"),
        new WindowsApp("weather", "Microsoft.BingWeather_8wekyb3d8bbwe"),
        new WindowsApp("xbox", "Microsoft.GamingApp_8wekyb3d8bbwe"),
        new WindowsApp("xboxLive", "Microsoft.Xbox.TCUI_8wekyb3d8bbwe"),
    ];
}

/// <summary>Whether the account has an app. Uninstalling it takes its data too, and leaves it for the PC's other accounts.</summary>
/// <param name="family">The app's package family.</param>
internal sealed class WindowsApp(string id, string family) : Setting
{
    public override FileType FileType => FileType.WindowsUser;
    public override string Key => $"apps.{id}";
    public override SettingType Type => SettingType.Boolean;

    /// <summary>Every PC can have the app, so one without it is just false.</summary>
    public override bool IsPresent(SettingContext context) => true;

    public override Reading Read(SettingContext context)
    {
        var value = context.Env.PackageInstalled(family) ? BoolValue.True : BoolValue.False;
        return new Reading(value, value);
    }

    public override WritePath WritePathTo(SettingContext context, Value? stored) =>
        stored == BoolValue.False ? WritePath.Direct : WritePath.Manual;

    public override void Write(SettingContext context, Value? stored)
    {
        if (stored != BoolValue.False)
            throw new ArgumentException($"settle only uninstalls {family}; it cannot make {QualifiedKey} {stored?.ToJson() ?? "absent"}.", nameof(stored));
        context.Env.RemovePackage(family);
    }
}
