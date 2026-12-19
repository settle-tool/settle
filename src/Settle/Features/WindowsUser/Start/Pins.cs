using Settle.Files;
using Settle.Settings;
using Settle.Windows;

namespace Settle.Features.WindowsUser;

/// <summary>Which apps are pinned to Start, anywhere in it. settle never reads or sets a pin's position.</summary>
internal static class StartPins
{
    public static IReadOnlyList<Setting> Settings { get; } =
    [
        new StartPin("microsoftEdge", "MSEdge"),
        new StartPin("outlook", "Microsoft.OutlookForWindows_8wekyb3d8bbwe!Microsoft.OutlookforWindows"),
        new StartPin("microsoftStore", "Microsoft.WindowsStore_8wekyb3d8bbwe!App"),
        new StartPin("photos", "Microsoft.OneDrive.Photos_8wekyb3d8bbwe!OneDrive.App", "Microsoft.Windows.Photos_8wekyb3d8bbwe!App"),
        new StartPin("xbox", "Microsoft.GamingApp_8wekyb3d8bbwe!Microsoft.Xbox.App"),
        new StartPin("solitaireAndCasualGames", "Microsoft.MicrosoftSolitaireCollection_8wekyb3d8bbwe!App"),
        new StartPin("paint", "Microsoft.Paint_8wekyb3d8bbwe!App"),
        new StartPin("calculator", "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App"),
        new StartPin("clock", "Microsoft.WindowsAlarms_8wekyb3d8bbwe!App"),
        new StartPin("snippingTool", "Microsoft.ScreenSketch_8wekyb3d8bbwe!App"),
    ];
}

/// <summary>
/// Whether an app is pinned to Start. Only Explorer may unpin it, so settle uses Explorer's context menu. A packaged app can
/// ask Start to pin it, which settle does for it; a desktop app such as Edge is pinned through Explorer too.
/// </summary>
/// <param name="apps">
/// The app's IDs in <c>shell:AppsFolder</c>, never its display name, which is localized and not unique. The app counts as
/// pinned when any of them is, and true pins the first one installed.
/// </param>
internal sealed class StartPin(string id, params string[] apps) : Setting
{
    /// <summary>Settings, which Start always offers to pin or unpin while it answers.</summary>
    const string SettingsApp = "windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel";

    public override FileType FileType => FileType.WindowsUser;
    public override string Key => $"start.pins.{id}";
    public override SettingType Type => SettingType.Boolean;

    public override bool IsPresent(SettingContext context) => Installed(context).Any();

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    /// <summary>
    /// Pinned when any ID's menu offers to unpin it. A menu that offers neither means Start will not pin the app from there, as
    /// for Edge once it is unpinned, or that Start is not answering, as while its host restarts; Settings tells the two apart.
    /// </summary>
    public override Reading Read(SettingContext context)
    {
        var offers = Installed(context).Select(app => app.Offer).ToList();
        var pinned = offers.Contains(PinOffer.Unpin);
        if (!pinned && offers.Contains(PinOffer.Neither) && context.StartMenu.Offer(SettingsApp) is not (PinOffer.Pin or PinOffer.Unpin))
            throw new SettingReadException("Start is not answering: not even Settings offers to pin or unpin it. Try again in a moment.");
        var value = pinned ? BoolValue.True : BoolValue.False;
        return new Reading(value, value);
    }

    public override WritePath WritePathTo(SettingContext context, Value? stored) =>
        stored == BoolValue.True && IsPackaged(ToPin(context)) ? WritePath.Direct : WritePath.Uia;

    public override void Write(SettingContext context, Value? stored)
    {
        var start = context.StartMenu;
        if (stored == BoolValue.True)
        {
            var app = ToPin(context);
            bool pinned() => start.Offer(app) == PinOffer.Unpin;
            if (IsPackaged(app))
                start.RequestPin(app, pinned);
            else
                start.ChangeInExplorer(app, pin: true, pinned);
        }
        else if (stored == BoolValue.False)
        {
            foreach (var (app, _) in Installed(context).Where(a => a.Offer == PinOffer.Unpin).ToList())
                start.ChangeInExplorer(app, pin: false, () => start.Offer(app) != PinOffer.Unpin);
        }
        else
        {
            throw new ArgumentException($"{QualifiedKey} takes true or false, not {stored?.ToJson() ?? "absent"}.", nameof(stored));
        }
    }

    IEnumerable<(string App, PinOffer Offer)> Installed(SettingContext context) =>
        apps.Select(app => (app, offer: context.StartMenu.Offer(app))).Where(a => a.offer is not null).Select(a => (a.app, a.offer!.Value));

    string ToPin(SettingContext context) =>
        Installed(context).Select(a => a.App).FirstOrDefault() ?? throw new SettingReadException($"none of {string.Join(", ", apps)} is installed.");

    /// <summary>A packaged app's ID is its package family and its app's ID in the package, joined by "!".</summary>
    static bool IsPackaged(string app) => app.Contains('!', StringComparison.Ordinal);
}
