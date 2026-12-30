using Settle.Files;
using Settle.Settings;

namespace Settle.Features.WindowsUser;

/// <summary>Which apps are pinned to the taskbar, anywhere on it. settle never reads or sets a pin's position.</summary>
internal static class TaskbarPins
{
    public static IReadOnlyList<Setting> Settings { get; } =
    [
        new TaskbarPin("microsoftEdge", "MSEdge"),
        new TaskbarPin("outlook", "Microsoft.OutlookForWindows_8wekyb3d8bbwe!Microsoft.OutlookforWindows"),
        new TaskbarPin("microsoftStore", "Microsoft.WindowsStore_8wekyb3d8bbwe!App"),
        new TaskbarPin("copilot", "Microsoft.MicrosoftOfficeHub_8wekyb3d8bbwe!Microsoft.MicrosoftOfficeHub", "Microsoft.Copilot_8wekyb3d8bbwe!App"),
    ];
}

/// <summary>Whether an app is pinned to the taskbar. Any program may unpin it, but only Explorer offers to pin it.</summary>
/// <param name="apps">
/// The app's IDs in <c>shell:AppsFolder</c>. The app counts as pinned when any of them is, and true pins the first one installed.
/// </param>
internal sealed class TaskbarPin(string id, params string[] apps) : Setting
{
    public override FileType FileType => FileType.WindowsUser;
    public override string Key => $"taskbar.pins.{id}";
    public override SettingType Type => SettingType.Boolean;

    public override bool IsPresent(SettingContext context) => Installed(context).Any();

    public override IReadOnlyCollection<Value> AbsenceSatisfies => [BoolValue.False];

    public override Reading Read(SettingContext context)
    {
        var value = Installed(context).Any(a => a.Pinned) ? BoolValue.True : BoolValue.False;
        return new Reading(value, value);
    }

    public override WritePath WritePathTo(SettingContext context, Value? stored) =>
        stored == BoolValue.True ? WritePath.Uia : WritePath.Direct;

    public override void Write(SettingContext context, Value? stored)
    {
        if (stored == BoolValue.True)
        {
            context.Taskbar.PinInExplorer(Installed(context).Select(a => a.App).FirstOrDefault()
                ?? throw new SettingReadException($"none of {string.Join(", ", apps)} is installed."));
        }
        else if (stored == BoolValue.False)
        {
            foreach (var (app, _) in Installed(context).Where(a => a.Pinned).ToList())
                context.Taskbar.Unpin(app);
        }
        else
        {
            throw new ArgumentException($"{QualifiedKey} takes true or false, not {stored?.ToJson() ?? "absent"}.", nameof(stored));
        }
    }

    IEnumerable<(string App, bool Pinned)> Installed(SettingContext context) =>
        apps.Select(app => (app, pinned: context.Taskbar.IsPinned(app))).Where(a => a.pinned is not null).Select(a => (a.app, a.pinned!.Value));
}
